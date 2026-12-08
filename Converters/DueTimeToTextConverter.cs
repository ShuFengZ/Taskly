using System;
using System.Globalization;
using System.Windows.Data;

namespace Taskly.Converters
{
    /// <summary>截止时间 → HH:mm；23:59 视为"当天截止"：格子里隐藏（空），面板里显示「当天」（ConverterParameter=AllDay）。</summary>
    public sealed class DueTimeToTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (!(value is DateTime due)) return string.Empty;
            if (due.Hour == 23 && due.Minute == 59)
                return (parameter as string) == "AllDay" ? "当天" : string.Empty;
            return due.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
