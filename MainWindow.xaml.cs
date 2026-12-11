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
    }
}
