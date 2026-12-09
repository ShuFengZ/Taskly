using System.Windows.Media;

namespace Taskly.Services
{
    /// <summary>一级分类配色：侧栏色点与编辑对话框下拉共用。
    /// 按一级分类在排序后的序号取色，两处口径一致，避免漂移。</summary>
    public static class CategoryPalette
    {
        private static readonly Brush[] Palette =
        {
            Frozen("#2D7DFA"), Frozen("#8B5CF6"), Frozen("#14B8A6"),
            Frozen("#EC4899"), Frozen("#6366F1"), Frozen("#06B6D4")
        };

        /// <summary>未分类、以及挂在已不存在的分类上的历史任务用灰。</summary>
        public static readonly Brush UncategorizedBrush = Frozen("#9AA0A6");

        /// <summary>topIndex = 一级分类在排序后的序号；负数（找不到）回退灰色。</summary>
        public static Brush ForTopIndex(int topIndex)
            => topIndex >= 0 ? Palette[topIndex % Palette.Length] : UncategorizedBrush;

        private static Brush Frozen(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }
    }
}
