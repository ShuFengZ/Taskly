using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Loaded += (s, e) => ThemeService.ApplyTitleBar(this);
            // 演示切换换 VM：订阅随 DataContext 迁移，行高立即按新数据重算
            DataContextChanged += (s, e) =>
            {
                if (e.OldValue is MainViewModel old) old.Quadrant.PropertyChanged -= OnQuadrantRowEmptyChanged;
                if (e.NewValue is MainViewModel cur) cur.Quadrant.PropertyChanged += OnQuadrantRowEmptyChanged;
                ApplyQuadrantRowHeights();
            };
        }

        /// <summary>象限分割：空行压成格头横条（Auto），非空行按持久化比例分 Star；列宽恒按比例。</summary>
        private void ApplyQuadrantRowHeights()
        {
            if (DataContext is not MainViewModel vm) return;
            var r = vm.QuadrantRowRatio;
            QuadRow0.Height = vm.Quadrant.Row0Empty ? GridLength.Auto : new GridLength(r, GridUnitType.Star);
            QuadRow1.Height = vm.Quadrant.Row1Empty ? GridLength.Auto : new GridLength(1 - r, GridUnitType.Star);
            var c = vm.QuadrantColRatio;
            QuadCol0.Width = new GridLength(c, GridUnitType.Star);
            QuadCol1.Width = new GridLength(1 - c, GridUnitType.Star);
        }

        private void OnQuadrantRowEmptyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(QuadrantViewModel.Row0Empty) || e.PropertyName == nameof(QuadrantViewModel.Row1Empty))
                ApplyQuadrantRowHeights();
        }

        // ---------- 象限分割手动拖拽：按下捕获→移动实时改 Star 比例→松手夹紧落盘 ----------
        private bool _quadSplitDragging;
        private bool _quadSplitVertical;
        private Point _quadSplitStart;
        private double _quadSplitStartRatio;

        private void OnQuadSplitDown(object sender, MouseButtonEventArgs e)
        {
            if (DataContext is not MainViewModel vm) return;
            if (e.ClickCount == 2)
            {
                vm.QuadrantRowRatio = 0.5;
                vm.QuadrantColRatio = 0.5;
                ApplyQuadrantRowHeights();
                e.Handled = true;
                return;
            }
            _quadSplitVertical = ReferenceEquals(sender, QuadVSplit);
            _quadSplitStart = e.GetPosition(QuadGrid);
            _quadSplitStartRatio = _quadSplitVertical ? vm.QuadrantColRatio : vm.QuadrantRowRatio;
            _quadSplitDragging = true;
            ((Border)sender).CaptureMouse();
            e.Handled = true;
        }

        private void OnQuadSplitMove(object sender, MouseEventArgs e)
        {
            if (!_quadSplitDragging || DataContext is not MainViewModel vm) return;
            var p = e.GetPosition(QuadGrid);
            var extent = _quadSplitVertical ? QuadGrid.ActualWidth : QuadGrid.ActualHeight;
            if (extent <= 0) return;
            var delta = (_quadSplitVertical ? p.X - _quadSplitStart.X : p.Y - _quadSplitStart.Y) / extent;
            var r = ClampRatio(_quadSplitStartRatio + delta);
            if (_quadSplitVertical)
            {
                QuadCol0.Width = new GridLength(r, GridUnitType.Star);
                QuadCol1.Width = new GridLength(1 - r, GridUnitType.Star);
            }
            else
            {
                if (!vm.Quadrant.Row0Empty) QuadRow0.Height = new GridLength(r, GridUnitType.Star);
                if (!vm.Quadrant.Row1Empty) QuadRow1.Height = new GridLength(1 - r, GridUnitType.Star);
            }
        }

        private void OnQuadSplitUp(object sender, MouseButtonEventArgs e)
        {
            if (!_quadSplitDragging) return;
            _quadSplitDragging = false;
            ((Border)sender).ReleaseMouseCapture();
            if (DataContext is not MainViewModel vm) return;
            var a = _quadSplitVertical ? QuadCol0.Width : QuadRow0.Height;
            var b = _quadSplitVertical ? QuadCol1.Width : QuadRow1.Height;
            if (a.IsStar && b.IsStar && a.Value + b.Value > 0)
            {
                var r = ClampRatio(a.Value / (a.Value + b.Value));
                if (_quadSplitVertical) vm.QuadrantColRatio = r;
                else vm.QuadrantRowRatio = r;
            }
            e.Handled = true;
        }

        /// <summary>分割比例夹紧：防拖到贴边把某象限压没。</summary>
        private static double ClampRatio(double r) => Math.Max(0.15, Math.Min(0.85, r));

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            App.Current.HandleMainWindowClosing(e);
        }

        /// <summary>日格区实测高度喂给日历：每格任务容量随格高自适应（高格多放、矮格留溢出行）。</summary>
        private void OnDayGridSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (DataContext is MainViewModel vm) vm.Calendar.SetGridHeight(e.NewSize.Height);
        }

        /// <summary>统计页热力区可用宽度 → 格距自适应（扣除左侧星期标签列约 22px）。</summary>
        private void OnStatsHeatSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (DataContext is MainViewModel vm) vm.Stats.SetAvailableWidth(e.NewSize.Width - 22);
        }

        /// <summary>统计页柱状图绘图区高度 → 柱高按该高度归一（柱在 * 行内，柱高变化不反哺绘图区尺寸，无循环）。</summary>
        private void OnStatsPlotSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (DataContext is MainViewModel vm) vm.Stats.SetPlotHeight(e.NewSize.Height);
        }

        /// <summary>就地换 VM（演示模式切换）后窗口尺寸不变、SizeChanged 不重发：
        /// 主动把日格区高度与统计页热力区宽度 / 绘图区高度的实测值喂给新 VM。</summary>
        internal void RefeedViewMetrics()
        {
            if (DataContext is not MainViewModel vm) return;
            if (DayGrid.ActualHeight > 0) vm.Calendar.SetGridHeight(DayGrid.ActualHeight);
            if (StatsHeatColumn.ActualWidth > 0) vm.Stats.SetAvailableWidth(StatsHeatColumn.ActualWidth - 22);
            if (StatsPlot.ActualHeight > 0) vm.Stats.SetPlotHeight(StatsPlot.ActualHeight);
        }

        /// <summary>月份范围下拉：ToggleButton 点击开关 Popup（不用 IsChecked 绑定 IsOpen，
        /// ToggleButton 点击后会因 StaysOpen=False 的Popup抢占鼠标而立刻回弹）。</summary>
        private void OnMonthMenuToggleClick(object sender, RoutedEventArgs e)
        {
            MonthMenuPopup.IsOpen = true;
            // Popup 子树 DataContext 断链（独立视觉树）：菜单面板手动接根 VM
            MonthMenuPanel.DataContext = DataContext;
        }

        /// <summary>菜单项点击后收起（RadioButton 命令执行完由 Closed 前调用；挂 MenuItem Click 亦可，这里统一在 Popup.Closed 复位）。</summary>
        private void OnMonthMenuItemClick(object sender, RoutedEventArgs e)
        {
            MonthMenuPopup.IsOpen = false;
        }

        /// <summary>标题栏便签按钮：重建行后开下拉弹层（普通 Button+Click，绕开 ToggleButton 回弹坑）。</summary>
        private void OnNotesMenuClick(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel vm) vm.RefreshNoteRows();
            NotesPanel.DataContext = DataContext; // Popup 子树断链，手动接根 VM
            NotesPopup.IsOpen = true;
        }

        /// <summary>弹层行项点击后收起（Click 先于 Command：先收弹层再开窗/确认框）。</summary>
        private void OnNotesMenuItemClick(object sender, RoutedEventArgs e) => NotesPopup.IsOpen = false;

        /// <summary>标题栏最大化/还原切换（图标 glyph 由 WindowState 触发器换）。</summary>
        private void OnCaptionMaxClick(object sender, RoutedEventArgs e)
            => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        }

        /// <summary>WM_GETMINMAXINFO：WindowStyle=None 最大化默认按整屏（盖任务栏），夹到所在显示器工作区；
        /// 最小追踪尺寸按 DIP×DPI 换算物理像素（多显示器异缩放正确）。</summary>
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmGetMinMaxInfo)
            {
                var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
                var mi = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref mi))
                {
                    mmi.ptMaxPosition.X = mi.rcWork.Left - mi.rcMonitor.Left;
                    mmi.ptMaxPosition.Y = mi.rcWork.Top - mi.rcMonitor.Top;
                    mmi.ptMaxSize.X = mi.rcWork.Right - mi.rcWork.Left;
                    mmi.ptMaxSize.Y = mi.rcWork.Bottom - mi.rcWork.Top;
                }
                var dpi = VisualTreeHelper.GetDpi(this);
                mmi.ptMinTrackSize.X = (int)(MinWidth * dpi.DpiScaleX);
                mmi.ptMinTrackSize.Y = (int)(MinHeight * dpi.DpiScaleY);
                Marshal.StructureToPtr(mmi, lParam, true);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private const int WmGetMinMaxInfo = 0x0024;
        private const int MonitorDefaultToNearest = 2;
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);
        [StructLayout(LayoutKind.Sequential)] private struct WinPoint { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)] private struct WinRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int cbSize; public WinRect rcMonitor; public WinRect rcWork; public int dwFlags; }
        [StructLayout(LayoutKind.Sequential)] private struct MinMaxInfo { public WinPoint ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize; }

        private void OnCaptionMinClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        /// <summary>关闭走 Closing → 隐藏到托盘（App.HandleMainWindowClosing）。</summary>
        private void OnCaptionCloseClick(object sender, RoutedEventArgs e) => Close();

        /// <summary>自 click 源向上枚举祖先（含自身）。TextBlock 走 Inlines 后，点在文字上的 OriginalSource 是 Run
        /// （ContentElement，非 Visual），VisualTreeHelper.GetParent 会抛 InvalidOperationException：
        /// 非 Visual 先经逻辑父级回到宿主 TextBlock（搜索高亮后点卡片文字闪退的根因）。</summary>
        private static IEnumerable<DependencyObject> AncestorsOf(DependencyObject? start)
        {
            var current = start;
            while (current != null)
            {
                yield return current;
                current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
        }

        /// <summary>便签行 body 点击 = 开窗（删除按钮自身处理事件，不触发行点击；照任务卡选中同款判定）。</summary>
        private void OnNoteRowMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            var border = sender as Border;
            foreach (var source in AncestorsOf(e.OriginalSource as DependencyObject))
            {
                if (ReferenceEquals(source, border)) break;
                if (source is System.Windows.Controls.Primitives.ButtonBase) return;
            }
            if (border?.DataContext is NoteRow row)
            {
                row.OpenCommand.Execute(null);
                NotesPopup.IsOpen = false; // 开窗即收弹层，与删除按钮行为一致
            }
        }

        /// <summary>双击一级分类行 = 展开/折叠（与箭头按钮等效）；其余行无副作用。
        /// 用 Preview 隧道事件：ListBoxItem 内部会把 MouseLeftButtonDown 标记 Handled。</summary>
        private void OnCategoryItemMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            // 双击箭头按钮时由其自身命令处理，避免双重切换
            foreach (var source in AncestorsOf(e.OriginalSource as DependencyObject))
            {
                if (ReferenceEquals(source, sender)) break;
                if (source is System.Windows.Controls.Button) return;
            }
            if ((sender as ListBoxItem)?.DataContext is CategoryViewModel category && category.IsParent)
            {
                ((MainViewModel)DataContext).ToggleCollapseCommand.Execute(category);
                e.Handled = true;
            }
        }

        /// <summary>单击任务卡片 body = 选中（高亮常驻，松开不恢复）；点另一张转移、点空白取消（见 OnPreviewMouseLeftButtonDown）。
        /// 点在勾选框/编辑/删除等交互子控件上不改变选中（它们自己有反馈）；双击的第二下跳过（第一下已选中）。</summary>
        private void OnTaskCardMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 1 || sender is not Border card) return;
            foreach (var source in AncestorsOf(e.OriginalSource as DependencyObject))
            {
                if (ReferenceEquals(source, card)) break;
                if (source is System.Windows.Controls.Primitives.ButtonBase) return;
            }
            if (DataContext is MainViewModel vm) vm.SelectCard(card.DataContext as TodoItemViewModel);
        }

        /// <summary>点空白（任何任务卡片之外）取消选中；卡片内的点击交给 OnTaskCardMouseDown 选中/转移。</summary>
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            foreach (var source in AncestorsOf(e.OriginalSource as DependencyObject))
                if (source is Border b && b.DataContext is TodoItemViewModel) return;
            if (DataContext is MainViewModel vm) vm.SelectCard(null);
        }
    }
}
