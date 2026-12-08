using System;
using System.Globalization;
using System.Windows.Data;

namespace Taskly.Converters
{
    /// <summary>截止日期 → 友好文本：今天 18:00 / 明天 / 12月10日 / 已过期 · 12月5日。23:59 视为"当天"隐藏时间。</summary>
    public sealed class DueDateToTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is DateTime due)) return string.Empty;

            var now = DateTime.Now;
            var time = due.Hour == 23 && due.Minute == 59
                ? string.Empty
                : " " + due.ToString("HH:mm", CultureInfo.InvariantCulture);

            if (due < now) return "已过期 · " + due.ToString("M月d日", CultureInfo.InvariantCulture);
            if (due.Date == now.Date) return "今天" + time;
            if (due.Date == now.Date.AddDays(1)) return "明天" + time;
            return due.ToString("M月d日", CultureInfo.InvariantCulture) + time;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
