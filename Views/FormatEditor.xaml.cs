using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Taskly.Views
{
    /// <summary>共用格式编辑器：RichTextBox + Win10 同款五开关工具条（加粗/倾斜/下划线/删除线/项目符号）。
    /// 便签窗与任务编辑对话框共用；双份存储口径：Rtf=格式载荷、PlainText=纯文本投影。
    /// 项目符号以文本前缀「• 」实现（WPF List 缩进过深/标记度量不可控/负边距致崩溃），投影即所见。</summary>
    public partial class FormatEditor : UserControl
    {
        private bool _loading;

        /// <summary>行距倍数：相对字号（1.3 倍字高，备注多行时不再像默认那样疏成两倍）。</summary>
        private const double LineHeightFactor = 1.3;

        public FormatEditor()
        {
            InitializeComponent();
            ApplyLineSpacing();
            UpdateWatermark();
        }

        /// <summary>文档级行距：FlowDocument 的 LineHeight/LineStackingStrategy 会被所有段落继承（含回车新建的）；
        /// BlockLineHeight 让行高精确等于设定值（MaxHeight 只能放大不能缩小）。取整像素避免行位模糊。</summary>
        private void ApplyLineSpacing()
        {
            var doc = EditorBox.Document;
            doc.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            doc.LineHeight = Math.Round(EditorBox.FontSize * LineHeightFactor);
        }

        /// <summary>内层编辑框：宿主自设 AutomationId/Name/AcceptsTab（便签与对话框各用各的身份，回归按身份定位）。</summary>
        public RichTextBox Box => EditorBox;

        /// <summary>内容变更（恢复期不触发）：宿主在此落双份载荷。</summary>
        public event Action? ContentChanged;

        public static readonly DependencyProperty WatermarkProperty = DependencyProperty.Register(
            nameof(Watermark), typeof(string), typeof(FormatEditor),
            new PropertyMetadata(null, (s, e) => ((FormatEditor)s).UpdateWatermark()));

        /// <summary>空态水印（可选）：便签窗不设，对话框设「可选，写点细节…」。</summary>
        public string? Watermark
        {
            get => (string?)GetValue(WatermarkProperty);
            set => SetValue(WatermarkProperty, value);
        }

        public static readonly DependencyProperty ShowChromeProperty = DependencyProperty.Register(
            nameof(ShowChrome), typeof(bool), typeof(FormatEditor),
            new PropertyMetadata(false, (s, e) => ((FormatEditor)s).ApplyChrome()));

        /// <summary>true=输入框模式（对话框）：圆角边框+输入底色+焦点强调边；false=无缝（便签卡面）。</summary>
        public bool ShowChrome
        {
            get => (bool)GetValue(ShowChromeProperty);
            set => SetValue(ShowChromeProperty, value);
        }

        private void ApplyChrome()
        {
            if (ShowChrome)
            {
                Chrome.BorderThickness = new Thickness(1);
                Chrome.SetResourceReference(Border.BackgroundProperty, "InputBackgroundBrush");
            }
            else
            {
                Chrome.BorderThickness = new Thickness(0);
                Chrome.Background = Brushes.Transparent;
            }
        }

        /// <summary>RTF 优先；纯文本老数据按行建 Paragraph 保留换行结构。恢复期抑制 ContentChanged/回显刷新。</summary>
        public void Load(string? rtf, string? plainText)
        {
            _loading = true;
            var doc = EditorBox.Document;
            doc.Blocks.Clear();
            if (!string.IsNullOrEmpty(rtf))
            {
                using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(rtf)))
                    new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.Rtf);
            }
            else
            {
                foreach (var line in (plainText ?? string.Empty).Split('\n'))
                    doc.Blocks.Add(new Paragraph(new Run(line)));
            }
            // 两条路径共用后处理：压平列表、清嵌入字色、段落间距归零（RTF 可能带显式 \sa/\sb，会压过隐式样式的 Margin=0）
            FlattenLists(doc);
            StripEmbeddedForeground(doc);
            foreach (var block in doc.Blocks.ToList())
                block.Margin = new Thickness(0);
            UpdateFormatState();
            UpdateWatermark();
            _loading = false;
        }

        /// <summary>RTF 的 \cf/colortbl 会落成 run 级本地 Foreground（\cf0 实测读成黑字），压过控件主题前景色：
        /// 跨主题打开=黑字黑底。v1 无字色功能，嵌入色恒为痕迹：加载后清掉各级本地值，文字随当前主题继承。</summary>
        private static void StripEmbeddedForeground(FlowDocument doc)
        {
            doc.ClearValue(TextElement.ForegroundProperty);
            foreach (var block in doc.Blocks.ToList())
            {
                block.ClearValue(TextElement.ForegroundProperty);
                if (block is Paragraph p) StripInlineForeground(p.Inlines);
            }
        }

        private static void StripInlineForeground(InlineCollection inlines)
        {
            foreach (var inline in inlines.ToList())
            {
                inline.ClearValue(TextElement.ForegroundProperty);
                if (inline is Span span) StripInlineForeground(span.Inlines);
            }
        }

        /// <summary>纯文本投影：标题回退/转任务预填/托盘/卡片预览/搜索/月度导出共用，格式不影响它们。</summary>
        public string PlainText
        {
            get
            {
                var tr = new TextRange(EditorBox.Document.ContentStart, EditorBox.Document.ContentEnd);
                return tr.Text.Replace("\r\n", "\n").TrimEnd('\n');
            }
        }

        /// <summary>RTF 格式载荷（ASCII + \u 转义，JSON 安全）。</summary>
        public string Rtf
        {
            get
            {
                var tr = new TextRange(EditorBox.Document.ContentStart, EditorBox.Document.ContentEnd);
                using (var ms = new MemoryStream())
                {
                    tr.Save(ms, DataFormats.Rtf);
                    return Encoding.ASCII.GetString(ms.ToArray());
                }
            }
        }

        /// <summary>是否带格式（加粗/倾斜/下划线/删除线控制字或项目符号前缀）：
        /// 任务侧仅 true 才落 NotesRtf，纯文本备注保持 null，新旧 exe 互操作干净。</summary>
        public bool HasFormatting
        {
            get
            {
                if (Regex.IsMatch(Rtf, @"\\(b|i|ul|strike)(?![a-zA-Z])")) return true;
                return PlainText.Split('\n').Any(l => l.StartsWith(BulletPrefix));
            }
        }

        /// <summary>便签转任务（无标题路径）：RTF 剥掉前导空行+首个非空行（该行已作任务标题），其余格式保留。
        /// 与纯文本按行切分同口径；剥完无内容返回 null。</summary>
        public static string? RtfAfterFirstLine(string? rtf)
        {
            if (string.IsNullOrEmpty(rtf)) return null;
            var doc = new FlowDocument();
            using (var ms = new MemoryStream(Encoding.ASCII.GetBytes(rtf)))
                new TextRange(doc.ContentStart, doc.ContentEnd).Load(ms, DataFormats.Rtf);
            FlattenLists(doc);
            var kept = new List<Block>();
            var dropped = false;
            foreach (var b in doc.Blocks.ToList())
            {
                if (!dropped && b is Paragraph p)
                {
                    var t = new TextRange(p.ContentStart, p.ContentEnd).Text.Trim();
                    if (t.Length == 0) continue; // 前导空行
                    dropped = true;            // 首个非空行 → 标题
                    continue;
                }
                kept.Add(b);
            }
            if (!dropped) return null;
            doc.Blocks.Clear();
            foreach (var b in kept) doc.Blocks.Add(b);
            var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
            if (tr.Text.Trim().Length == 0) return null;
            using (var ms = new MemoryStream())
            {
                tr.Save(ms, DataFormats.Rtf);
                return Encoding.ASCII.GetString(ms.ToArray());
            }
        }

        private void OnTextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateWatermark();
            if (!_loading) ContentChanged?.Invoke();
        }

        private void OnSelectionChanged(object sender, RoutedEventArgs e)
        {
            if (!_loading) UpdateFormatState();
        }

        private void UpdateWatermark()
        {
            WatermarkText.Text = Watermark;
            WatermarkText.Visibility = string.IsNullOrEmpty(Watermark) || PlainText.Length > 0
                ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>开关回显选区状态；混合选区 GetPropertyValue 返回 UnsetValue → 视为未开启。</summary>
        private void UpdateFormatState()
        {
            var sel = EditorBox.Selection;
            var fw = sel.GetPropertyValue(Run.FontWeightProperty);
            FmtBold.IsChecked = fw is FontWeight w && w == FontWeights.Bold;
            var fs = sel.GetPropertyValue(Run.FontStyleProperty);
            FmtItalic.IsChecked = fs is FontStyle st && st == FontStyles.Italic;
            var dec = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            FmtUnderline.IsChecked = dec != null && dec.Any(d => d.Location == TextDecorationLocation.Underline);
            FmtStrike.IsChecked = dec != null && dec.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            var paras = EditorBox.Document.Blocks.OfType<Paragraph>().ToList();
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
            EditingCommands.ToggleBold.Execute(null, EditorBox);
            AfterFormat();
        }

        private void OnFmtItalicClick(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleItalic.Execute(null, EditorBox);
            AfterFormat();
        }

        private void OnFmtUnderlineClick(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleUnderline.Execute(null, EditorBox);
            AfterFormat();
        }

        private void OnFmtBulletsClick(object sender, RoutedEventArgs e)
        {
            var doc = EditorBox.Document;
            var startP = ParaAt(EditorBox.Selection.Start, true);
            var endP = ParaAt(EditorBox.Selection.End, false);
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
        private static Paragraph? ParaAt(TextPointer p, bool forward)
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
            var kept = new List<Block>();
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
            var sel = EditorBox.Selection;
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
            EditorBox.Focus();
        }
    }
}
