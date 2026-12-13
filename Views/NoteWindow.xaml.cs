using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Taskly.Models;
using Taskly.Services;

namespace Taskly.Views
{
    /// <summary>便签窗：一签一窗、非模态；关闭 = 销毁窗口（便签数据留在 DataStore），再开重建。
    /// 自定义顶条（WindowStyle=None）：空白处拖动移动，工具条 置顶/转任务/新建/删除/关闭；
    /// 正文宿主共用 FormatEditor（无缝模式），逐段格式与五开关逻辑在控件内。</summary>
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
            // 身份沿用抽控件前的口径：回归按 NoteTextBox/便签内容 定位
            AutomationProperties.SetAutomationId(Editor.Box, "NoteTextBox");
            AutomationProperties.SetName(Editor.Box, "便签内容");
            Editor.Box.AcceptsTab = true;
            Editor.ContentChanged += OnEditorContentChanged;
            // 恢复期抑制 TextChanged/LocationChanged/SizeChanged 回写：防打开即脏
            _restoring = true;
            TitleBox.Text = note.Title ?? string.Empty;
            Editor.Load(note.Rtf, note.Text);
            TopmostToggle.IsChecked = note.Topmost;
            Topmost = note.Topmost;
            TitleText.Text = note.DisplayTitle();
            ApplySavedBounds();
            _restoring = false;
            Loaded += (s, e) =>
            {
                ThemeService.ApplyTitleBar(this);
                Editor.Box.Focus();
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

        /// <summary>双份保存：Text=纯文本投影（标题/转任务/托盘共用），Rtf=格式载荷。</summary>
        private void OnEditorContentChanged()
        {
            if (_restoring) return;
            _note.Text = Editor.PlainText;
            _note.Rtf = Editor.Rtf;
            _note.UpdatedAt = DateTime.Now;
            TitleText.Text = _note.DisplayTitle();
            _service.OnNoteTextChanged(_note);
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
