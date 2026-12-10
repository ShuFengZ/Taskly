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
