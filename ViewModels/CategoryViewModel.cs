using System;

namespace Taskly.ViewModels
{
    /// <summary>侧栏分类行：全部任务 / 具体分类 / 未分类。Count 为未完成数。</summary>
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

        public int Count
        {
            get => _count;
            set => SetProperty(ref _count, value);
        }

        public CategoryViewModel(Guid? id, string name, bool isAll = false, bool isUncategorized = false,
            bool isParent = false, bool isChild = false, bool isCollapsed = false)
        {
            Id = id;
            Name = name;
            IsAll = isAll;
            IsUncategorized = isUncategorized;
            IsParent = isParent;
            IsChild = isChild;
            IsCollapsed = isCollapsed;
        }
    }
}
