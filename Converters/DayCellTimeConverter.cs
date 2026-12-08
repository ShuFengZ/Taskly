using System;
using System.Globalization;
using System.Windows.Data;
using Taskly.ViewModels;

namespace Taskly.Converters
{
    /// <summary>日历格子时间标签：values[0]=任务行 VM，values[1]=格子日期。
    /// 跨天事件首日=开始时间、末日=结束时间、中间日=「续」；同日事件/纯截止=对应时间；00:00/23:59 隐藏。</summary>
    public sealed class DayCellTimeConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 2 || !(values[0] is TodoItemViewModel task) || !(values[1] is DateTime day))
                return string.Empty;
            var due = task.DueDate;
            if (!due.HasValue) return string.Empty;
            var start = task.StartDate;
            if (!start.HasValue) return Hide(due.Value, true);

            var multiDay = start.Value.Date != due.Value.Date;
            if (!multiDay) return Hide(start.Value, false);
            if (day == start.Value.Date) return Hide(start.Value, false);
            if (day == due.Value.Date) return Hide(due.Value, true);
            return "续";
        }

        private static string Hide(DateTime t, bool endOfDay)
        {
            if (endOfDay && t.Hour == 23 && t.Minute == 59) return string.Empty;
            if (!endOfDay && t.Hour == 0 && t.Minute == 0) return string.Empty;
            return t.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
