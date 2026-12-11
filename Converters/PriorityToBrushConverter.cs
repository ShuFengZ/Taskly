using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Taskly.Models;

namespace Taskly.Converters
{
    /// <summary>优先级 → 色条画刷（两主题下恒定色）。公开画刷供侧栏分段控件色点直接引用。</summary>
    public sealed class PriorityToBrushConverter : IValueConverter
    {
        public static readonly Brush HighBrush = CreateFrozen("#E5484D");
        public static readonly Brush MediumBrush = CreateFrozen("#F5A623");
        public static readonly Brush LowBrush = CreateFrozen("#46A758");
        public static readonly Brush NoneBrush = CreateFrozen("#8D8D93");

        private static Brush CreateFrozen(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is TodoPriority priority)
            {
                switch (priority)
                {
                    case TodoPriority.High: return HighBrush;
                    case TodoPriority.Low: return LowBrush;
                    case TodoPriority.None: return NoneBrush;
                    default: return MediumBrush;
                }
            }
            return MediumBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
