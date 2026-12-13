using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
        }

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

        /// <summary>就地换 VM（演示模式切换）后窗口尺寸不变、SizeChanged 不重发：主动把日格区实测高度喂给新日历 VM。</summary>
        internal void RefeedCalendarHeight()
        {
            if (DayGrid.ActualHeight > 0 && DataContext is MainViewModel vm)
                vm.Calendar.SetGridHeight(DayGrid.ActualHeight);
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

        private void OnCaptionMinClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        /// <summary>关闭走 Closing → 隐藏到托盘（App.HandleMainWindowClosing）。</summary>
        private void OnCaptionCloseClick(object sender, RoutedEventArgs e) => Close();

        /// <summary>便签行 body 点击 = 开窗（删除按钮自身处理事件，不触发行点击；照任务卡选中同款判定）。</summary>
        private void OnNoteRowMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            var border = sender as Border;
            var source = e.OriginalSource as DependencyObject;
            while (source != null && source != border)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase) return;
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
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
            var source = e.OriginalSource as DependencyObject;
            while (source != null && source != sender)
            {
                if (source is System.Windows.Controls.Button) return;
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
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
            var source = e.OriginalSource as DependencyObject;
            while (source != null && source != card)
            {
                if (source is System.Windows.Controls.Primitives.ButtonBase) return;
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
            }
            if (DataContext is MainViewModel vm) vm.SelectCard(card.DataContext as TodoItemViewModel);
        }

        /// <summary>点空白（任何任务卡片之外）取消选中；卡片内的点击交给 OnTaskCardMouseDown 选中/转移。</summary>
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseLeftButtonDown(e);
            var source = e.OriginalSource as DependencyObject;
            while (source != null)
            {
                if (source is Border b && b.DataContext is TodoItemViewModel) return;
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
            }
            if (DataContext is MainViewModel vm) vm.SelectCard(null);
        }
    }
}
