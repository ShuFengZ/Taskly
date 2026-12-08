using System;
using System.Windows.Media;

namespace Taskly.Views
{
    /// <summary>分类下拉选项（含"未分类"，Id=null）。
    /// 必须为 public：WPF DisplayMemberPath 对非公开类型反射失败会退化成 ToString() 显示类型名。</summary>
    public sealed class CategoryOption
    {
        public Guid? Id { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>分组色点/标题色；null 时无点。</summary>
        public Brush? GroupBrush { get; set; }
        /// <summary>不可选的分组标题行。</summary>
        public bool IsHeader { get; set; }
        public bool IsNotHeader => !IsHeader;
        /// <summary>子类行：缩进显示。</summary>
        public bool IsChild { get; set; }

        public override string ToString() => Name;
    }
}
