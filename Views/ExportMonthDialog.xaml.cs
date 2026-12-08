using System;
using System.Windows;
using Taskly.Services;

namespace Taskly.Views
{
    /// <summary>导出月份选择：‹›翻月 + 上月/本月快捷 + 实时归属计数预览；默认上月。</summary>
    public partial class ExportMonthDialog : Window
    {
        private readonly DataStore _data;
        private DateTime _monthStart;

        public DateTime SelectedMonth => _monthStart;

        public ExportMonthDialog(DataStore data)
        {
            InitializeComponent();
            _data = data;
            var now = DateTime.Now;
            _monthStart = new DateTime(now.Year, now.Month, 1).AddMonths(-1);
            Loaded += (s, e) => ThemeService.ApplyTitleBar(this);
            UpdatePreview();
        }

        private void OnPrevClick(object sender, RoutedEventArgs e)
        {
            _monthStart = _monthStart.AddMonths(-1);
            UpdatePreview();
        }

        private void OnNextClick(object sender, RoutedEventArgs e)
        {
            _monthStart = _monthStart.AddMonths(1);
            UpdatePreview();
        }

        private void OnPrevMonthClick(object sender, RoutedEventArgs e)
        {
            var now = DateTime.Now;
            _monthStart = new DateTime(now.Year, now.Month, 1).AddMonths(-1);
            UpdatePreview();
        }

        private void OnThisMonthClick(object sender, RoutedEventArgs e)
        {
            var now = DateTime.Now;
            _monthStart = new DateTime(now.Year, now.Month, 1);
            UpdatePreview();
        }

        private void OnExportClick(object sender, RoutedEventArgs e) => DialogResult = true;

        private void UpdatePreview()
        {
            MonthTitle.Text = $"{_monthStart.Year}年{_monthStart.Month}月";
            var count = MonthlyExportService.GetCompletedInMonth(_data.Tasks, _monthStart).Count;
            CountText.Text = $"该月归属已完成：{count} 项";
        }
    }
}
