using System;
using System.Windows.Media;

namespace Taskly.ViewModels
{
    /// <summary>侧栏分类行：全部任务 / 具体分类 / 未分类。Count 为切换预览联动计数（回收站视图 = 该分类回收站条数）。</summary>
    public sealed class CategoryViewModel : ViewModelBase
    {
        private int _count;

        public Guid? Id { get; }
        public string Name { get; }
        public bool IsAll { get; }
        public bool IsUncategorized { get; }
        /// <summary>有子分类的一级 = 分组（聚合计数/过滤，不可直接挂任务）。</summary>
        public bool IsParent { get; }
        public bool IsChild { get; }
        public bool IsCollapsed { get; }
        /// <summary>所属一级分类的色点画刷（与编辑对话框下拉同色）；null = 不显示色点。</summary>
        public Brush? GroupBrush { get; }

        public int Count
        {
            get => _count;
            set => SetProperty(ref _count, value);
        }

        public CategoryViewModel(Guid? id, string name, bool isAll = false, bool isUncategorized = false,
            bool isParent = false, bool isChild = false, bool isCollapsed = false, Brush? groupBrush = null)
        {
            Id = id;
            Name = name;
            IsAll = isAll;
            IsUncategorized = isUncategorized;
            IsParent = isParent;
            IsChild = isChild;
            IsCollapsed = isCollapsed;
            GroupBrush = groupBrush;
        }
    }
}
