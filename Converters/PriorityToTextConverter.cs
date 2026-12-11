using System;
using System.Globalization;
using System.Windows.Data;
using Taskly.Models;

namespace Taskly.Converters
{
    public sealed class PriorityToTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is TodoPriority priority)
            {
                switch (priority)
                {
                    case TodoPriority.High: return "高";
                    case TodoPriority.Low: return "低";
                    case TodoPriority.None: return "无";
                    default: return "中";
                }
            }
            return string.Empty;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
