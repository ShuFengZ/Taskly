using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Taskly.Views
{
    /// <summary>搜索关键词高亮：TextBlock 附加属性，Text + Keyword 拆成 Inlines，命中片段着强调色。
    /// 口径与 MainViewModel.MatchesWith 的搜索一致（OrdinalIgnoreCase 子串，忽略首尾空白）。
    /// 用附加属性而非 VM 造 Run：Run 属视图层；TextBlock 自身 Text 留空，
    /// 原本靠 Text=="" 折叠空行的触发器改绑 HighlightText.Text。</summary>
    public static class HighlightText
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
            "Text", typeof(string), typeof(HighlightText),
            new PropertyMetadata(string.Empty, OnChanged));

        public static string GetText(DependencyObject o) => (string)o.GetValue(TextProperty);
        public static void SetText(DependencyObject o, string? value) => o.SetValue(TextProperty, value);

        public static readonly DependencyProperty KeywordProperty = DependencyProperty.RegisterAttached(
            "Keyword", typeof(string), typeof(HighlightText),
            new PropertyMetadata(string.Empty, OnChanged));

        public static string GetKeyword(DependencyObject o) => (string)o.GetValue(KeywordProperty);
        public static void SetKeyword(DependencyObject o, string? value) => o.SetValue(KeywordProperty, value);

        private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
            => Rebuild(d as TextBlock);

        private static void Rebuild(TextBlock? block)
        {
            if (block == null) return;
            var text = GetText(block) ?? string.Empty;
            var keyword = (GetKeyword(block) ?? string.Empty).Trim();
            block.Inlines.Clear();
            if (text.Length == 0) return;

            if (keyword.Length == 0)
            {
                block.Inlines.Add(new Run(text));
                return;
            }

            // 逐段切分：未命中段普通 Run，命中段着色（资源引用而非固定画刷，切主题自动跟随）
            var index = 0;
            while (index <= text.Length)
            {
                var hit = text.IndexOf(keyword, index, StringComparison.OrdinalIgnoreCase);
                if (hit < 0)
                {
                    if (index < text.Length) block.Inlines.Add(new Run(text.Substring(index)));
                    break;
                }
                if (hit > index) block.Inlines.Add(new Run(text.Substring(index, hit - index)));
                var marked = new Run(text.Substring(hit, keyword.Length));
                marked.SetResourceReference(Run.ForegroundProperty, "AccentBrush");
                block.Inlines.Add(marked);
                index = hit + keyword.Length;
            }
        }
    }
}
