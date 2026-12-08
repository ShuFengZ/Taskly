using System;

namespace Taskly.Models
{
    public class Category
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        /// <summary>父分类 Id；null = 一级。有子分类的一级视为分组（不可直接挂任务）。</summary>
        public Guid? ParentId { get; set; }
    }
}
