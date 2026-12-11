using System;
using System.Globalization;
using System.Windows.Data;

namespace Taskly.Converters
{
    /// <summary>布尔取反（月份下拉菜单「全部月份」勾选态 = 月份筛选未开启）。</summary>
    public sealed class InverseBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b ? !b : value;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => value is bool b ? !b : value;
    }
}
