using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Taskly.Models;
using Taskly.Services;

namespace Taskly.Views
{
    /// <summary>便签窗：一签一窗、非模态；关闭 = 销毁窗口（便签数据留在 DataStore），再开重建。
    /// 自定义顶条（WindowStyle=None）：空白处拖动移动，工具条 置顶/转任务/新建/删除/关闭；
    /// 正文 RichTextBox 承载逐段格式，底部 Win10 同款五开关格式工具条。</summary>
    public partial class NoteWindow : Window
    {
        private readonly Note _note;
        private readonly NoteService _service;
        private bool _restoring;

        public NoteWindow(Note note, NoteService service)
        {
            InitializeComponent();
            _note = note;
            _service = service;
            // 恢复期抑制 TextChanged/SelectionChanged/LocationChanged/SizeChanged 回写：防打开即脏
            _restoring = true;
            TitleBox.Text = note.Title ?? string.Empty;
            LoadContent(note);
            TopmostToggle.IsChecked = note.Topmost;
            Topmost = note.Topmost;
            TitleText.Text = note.DisplayTitle();
            ApplySavedBounds();
            UpdateFormatState();
            _restoring = false;
            Loaded += (s, e) =>
            {
                ThemeService.ApplyTitleBar(this);
                NoteBox.Focus();
            };
            LocationChanged += (s, e) => { if (!_restoring) CaptureBounds(); };
            SizeChanged += (s, e) => { if (!_restoring) CaptureBounds(); };
        }

        /// <summary>关闭不取消不确认：便签数据在 DataStore，关窗只销毁窗口。</summary>
        protected override void OnClosing(CancelEventArgs e)
        {
            CaptureBounds();
            _note.Topmost = Topmost;
            base.OnClosing(e);
        }

        private void OnTopBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        /// <summary>RTF 优先；纯文本老数据按行建 Paragraph 保留换行结构。</summary>
        private void LoadContent(Note note)
        {
            var doc = NoteBox.Document;
            doc.Blocks.Clear();
            if (!string.IsNullOrEmpty(note.Rtf))
            {
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(note.Rtf)))
                {
                    var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
                    tr.Load(ms, DataFormats.Rtf);
                }
                FlattenLists(doc);
                return;
            }
            foreach (var line in (note.Text ?? string.Empty).Split('\n'))
                doc.Blocks.Add(new Paragraph(new Run(line)));
        }

        /// <summary>双份保存：Text=纯文本投影（标题/转任务/托盘共用），Rtf=格式载荷。
        /// 项目符号以文本前缀实现（WPF List 缩进过深/标记度量不可控/负边距致崩溃），投影即所见。</summary>
        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            if (_restoring) return;
            var tr = new TextRange(NoteBox.Document.ContentStart, NoteBox.Document.ContentEnd);
            _note.Text = tr.Text.Replace("\r\n", "\n").TrimEnd('\n');
            using (var ms = new MemoryStream())
            {
                tr.Save(ms, DataFormats.Rtf);
                _note.Rtf = Encoding.ASCII.GetString(ms.ToArray());
            }
            _note.UpdatedAt = DateTime.Now;
            TitleText.Text = _note.DisplayTitle();
            _service.OnNoteTextChanged(_note);
        }

        private void OnSelectionChanged(object sender, RoutedEventArgs e)
        {
            if (!_restoring) UpdateFormatState();
        }

        /// <summary>开关回显选区状态；混合选区 GetPropertyValue 返回 UnsetValue → 视为未开启。</summary>
        private void UpdateFormatState()
        {
            var sel = NoteBox.Selection;
            var fw = sel.GetPropertyValue(Run.FontWeightProperty);
            FmtBold.IsChecked = fw is FontWeight w && w == FontWeights.Bold;
            var fs = sel.GetPropertyValue(Run.FontStyleProperty);
            FmtItalic.IsChecked = fs is FontStyle st && st == FontStyles.Italic;
            var dec = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            FmtUnderline.IsChecked = dec != null && dec.Any(d => d.Location == TextDecorationLocation.Underline);
            FmtStrike.IsChecked = dec != null && dec.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            var paras = NoteBox.Document.Blocks.OfType<Paragraph>().ToList();
            var sp = ParaAt(sel.Start, true);
            var ep = ParaAt(sel.End, false);
            var j0 = sp == null ? -1 : paras.IndexOf(sp);
            var j1 = ep == null ? -1 : paras.IndexOf(ep);
            FmtBullets.IsChecked = j0 >= 0 && j1 >= 0
                && paras.Skip(Math.Min(j0, j1)).Take(Math.Abs(j1 - j0) + 1)
                    .All(p => FirstRunText(p).StartsWith(BulletPrefix));
        }

        private void OnFmtBoldClick(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleBold.Execute(null, NoteBox);
            AfterFormat();
        }

        private void OnFmtItalicClick(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleItalic.Execute(null, NoteBox);
            AfterFormat();
        }

        private void OnFmtUnderlineClick(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleUnderline.Execute(null, NoteBox);
            AfterFormat();
        }

        private void OnFmtBulletsClick(object sender, RoutedEventArgs e)
        {
            var doc = NoteBox.Document;
            var startP = ParaAt(NoteBox.Selection.Start, true);
            var endP = ParaAt(NoteBox.Selection.End, false);
            var paras = doc.Blocks.OfType<Paragraph>().ToList();
            var i0 = startP == null ? -1 : paras.IndexOf(startP);
            var i1 = endP == null ? -1 : paras.IndexOf(endP);
            if (i0 >= 0 && i1 >= 0)
            {
                if (i0 > i1) (i0, i1) = (i1, i0);
                var range = paras.Skip(i0).Take(i1 - i0 + 1).ToList();
                var allOn = range.All(p => FirstRunText(p).StartsWith(BulletPrefix));
                foreach (var p in range)
                {
                    if (allOn) RemovePrefix(p);
                    else AddPrefix(p);
                }
            }
            AfterFormat();
        }

        private const string BulletPrefix = "• ";

        /// <summary>文档首尾的 TextPointer 落在块间（Paragraph 为 null）：向邻接方向取段落兜底。</summary>
        private static Paragraph ParaAt(TextPointer p, bool forward)
        {
            if (p == null) return null;
            return p.Paragraph
                ?? p.GetAdjacentElement(forward ? LogicalDirection.Forward : LogicalDirection.Backward) as Paragraph;
        }

        private static string FirstRunText(Paragraph p)
            => p.Inlines.FirstInline is Run r ? r.Text : string.Empty;

        private static void AddPrefix(Paragraph p)
        {
            if (FirstRunText(p).StartsWith(BulletPrefix)) return;
            var run = new Run(BulletPrefix);
            // 前缀继承段首格式：否则加粗选区插入裸前缀后变混合，开关回显误灭
            if (p.Inlines.FirstInline is Inline src)
            {
                run.FontWeight = (FontWeight)src.GetValue(Run.FontWeightProperty);
                run.FontStyle = (FontStyle)src.GetValue(Run.FontStyleProperty);
                var dec = src.GetValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
                if (dec != null) run.TextDecorations = dec;
            }
            if (p.Inlines.FirstInline != null) p.Inlines.InsertBefore(p.Inlines.FirstInline, run);
            else p.Inlines.Add(run);
        }

        private static void RemovePrefix(Paragraph p)
        {
            if (p.Inlines.FirstInline is Run r && r.Text.StartsWith(BulletPrefix))
            {
                if (r.Text == BulletPrefix) p.Inlines.Remove(r);
                else r.Text = r.Text.Substring(BulletPrefix.Length);
            }
        }

        /// <summary>老数据 RTF 里的 WPF List 压平为前缀段落：表示统一、缩进贴左（Win10 口径）。
        /// 全部先快照再操作：移动 Inlines 会触发 WPF 内部规范化改写 li.Blocks，活集合枚举必炸。</summary>
        private static void FlattenLists(FlowDocument doc)
        {
            var kept = new System.Collections.Generic.List<Block>();
            foreach (var block in doc.Blocks.ToList())
            {
                if (block is List list)
                {
                    foreach (ListItem li in list.ListItems.ToList())
                        foreach (var b in li.Blocks.ToList())
                        {
                            if (b is Paragraph p) kept.Add(PrefixParagraph(p));
                            else if (b is List nested)
                                foreach (ListItem li2 in nested.ListItems.ToList())
                                    foreach (var b2 in li2.Blocks.ToList())
                                        if (b2 is Paragraph p2) kept.Add(PrefixParagraph(p2));
                        }
                }
                else kept.Add(block);
            }
            doc.Blocks.Clear();
            foreach (var b in kept) doc.Blocks.Add(b);
        }

        private static Paragraph PrefixParagraph(Paragraph p)
        {
            var np = new Paragraph();
            np.Inlines.Add(new Run(BulletPrefix));
            var inlines = p.Inlines.ToList();
            foreach (var i in inlines)
            {
                p.Inlines.Remove(i);
                np.Inlines.Add(i);
            }
            return np;
        }

        /// <summary>EditingCommands 无删除线命令：手动增删 TextDecorations（保留下划线等其他装饰）。</summary>
        private void OnFmtStrikeClick(object sender, RoutedEventArgs e)
        {
            var sel = NoteBox.Selection;
            var dec = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            var has = dec != null && dec.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            var next = new TextDecorationCollection();
            if (dec != null)
                foreach (var d in dec)
                    if (d.Location != TextDecorationLocation.Strikethrough) next.Add(d);
            if (!has) next.Add(new TextDecoration { Location = TextDecorationLocation.Strikethrough });
            sel.ApplyPropertyValue(Inline.TextDecorationsProperty, next.Count > 0 ? next : null);
            AfterFormat();
        }

        private void AfterFormat()
        {
            UpdateFormatState();
            NoteBox.Focus();
        }

        private void OnTitleChanged(object sender, TextChangedEventArgs e)
        {
            if (_restoring) return;
            _note.Title = string.IsNullOrWhiteSpace(TitleBox.Text) ? null : TitleBox.Text;
            _note.UpdatedAt = DateTime.Now;
            TitleText.Text = _note.DisplayTitle();
            _service.OnNoteTextChanged(_note);
        }

        private void OnTopmostClick(object sender, RoutedEventArgs e)
        {
            _note.Topmost = TopmostToggle.IsChecked == true;
            Topmost = _note.Topmost;
            _service.OnNoteTopmostChanged(_note);
        }

        private void OnConvertClick(object sender, RoutedEventArgs e) => _service.ConvertToTask(_note.Id);
        private void OnNewClick(object sender, RoutedEventArgs e) => _service.CreateNote();
        private void OnDeleteClick(object sender, RoutedEventArgs e) => _service.DeleteNoteWithConfirm(_note.Id, this);
        private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

        /// <summary>定格几何（防抖落盘）；不更新 UpdatedAt（只有文本算内容变更）。</summary>
        private void CaptureBounds()
        {
            _note.Window = new NoteRect
            {
                X = Left,
                Y = Top,
                Width = ActualWidth,
                Height = ActualHeight
            };
            _service.OnNoteGeometryChanged(_note);
        }

        /// <summary>恢复saved几何：与虚拟屏幕有交集原样恢复（尊重故意半出屏）；
        /// 从未定位/完全越界（换显示器）/数值损坏 → 级联默认位；最后统一夹紧进虚拟屏幕。</summary>
        private void ApplySavedBounds()
        {
            var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var saved = _note.Window;
            Rect r;
            if (saved != null && IsFinite(saved.X) && IsFinite(saved.Y)
                && IsFinite(saved.Width) && IsFinite(saved.Height)
                && new Rect(saved.X, saved.Y, saved.Width, saved.Height).IntersectsWith(vs))
            {
                r = new Rect(saved.X, saved.Y, Math.Max(MinWidth, saved.Width), Math.Max(MinHeight, saved.Height));
            }
            else
            {
                // 主屏工作区右上角锚定，多窗依次错开
                var wa = SystemParameters.WorkArea;
                var i = _service.OpenCount % 8;
                r = new Rect(wa.Right - 280 - 20 - 26 * i, wa.Top + 20 + 26 * i, 280, 280);
            }
            r.Width = Math.Min(r.Width, vs.Width);
            r.Height = Math.Min(r.Height, vs.Height);
            r.X = Math.Max(vs.Left, Math.Min(r.X, vs.Right - r.Width));
            r.Y = Math.Max(vs.Top, Math.Min(r.Y, vs.Bottom - r.Height));
            Left = r.X;
            Top = r.Y;
            Width = r.Width;
            Height = r.Height;
        }

        private static bool IsFinite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}
