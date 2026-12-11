using System;

namespace Taskly.Models
{
    /// <summary>任务优先级，数值序即排序序（高在前，无最后）。</summary>
    public enum TodoPriority
    {
        High = 0,
        Medium = 1,
        Low = 2,
        None = 3
    }

    public class TodoItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = string.Empty;
        public string? Notes { get; set; }
        public bool IsCompleted { get; set; }
        public DateTime? CompletedAt { get; set; }
        public TodoPriority Priority { get; set; } = TodoPriority.Medium;
        /// <summary>null 表示未分类。</summary>
        public Guid? CategoryId { get; set; }
        public DateTime? DueDate { get; set; }
        /// <summary>可选开始时间：填了即为时段事件（会议/培训），DueDate 语义变为结束时间。</summary>
        public DateTime? StartDate { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        /// <summary>到期提醒已发送标记，防止重启后重复提醒。</summary>
        public bool ReminderSent { get; set; }
        /// <summary>软删除时间：非 null 即在回收站；还原置 null。</summary>
        public DateTime? DeletedAt { get; set; }

        public TodoItem Clone() => (TodoItem)MemberwiseClone();

        /// <summary>提醒时刻：时段事件提前 15 分钟，纯截止任务即截止时刻。</summary>
        public DateTime? ReminderAt() => StartDate.HasValue ? StartDate.Value.AddMinutes(-15) : DueDate;

        public bool SpansMultipleDays()
            => StartDate.HasValue && DueDate.HasValue && StartDate.Value.Date != DueDate.Value.Date;

        /// <summary>是否出现在指定自然月（与日历格子同口径：跨天事件覆盖到的每个月都计；无截止日不出现）。</summary>
        public bool OccursInMonth(DateTime monthStart)
        {
            if (!DueDate.HasValue) return false;
            var monthEnd = monthStart.AddMonths(1);
            var from = (StartDate ?? DueDate).Value.Date;
            return from < monthEnd && DueDate.Value.Date >= monthStart;
        }
    }
}
