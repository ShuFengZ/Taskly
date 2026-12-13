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

    /// <summary>重复规则，数值序即编辑对话框下拉序（不重复在前）。</summary>
    public enum TodoRecurrence
    {
        None = 0,
        Daily = 1,
        Weekly = 2,
        Monthly = 3,
        Weekdays = 4
    }

    public class TodoItem
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Title { get; set; } = string.Empty;
        public string? Notes { get; set; }
        /// <summary>备注 RTF 格式载荷（便签同款双份存储）；null = 纯文本备注。
        /// Notes 恒为纯文本投影：卡片预览/搜索/月度导出共用，格式不影响它们。
        /// 仅带格式时落盘（HasFormatting 门控），纯文本备注新旧 exe 互操作干净。</summary>
        public string? NotesRtf { get; set; }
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
        /// <summary>重复规则：完成时自动生成下一次（NextOccurrence）；None=不重复。</summary>
        public TodoRecurrence Recurrence { get; set; } = TodoRecurrence.None;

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

        /// <summary>是否出现在指定自然日（日历格子同口径：跨天事件覆盖到的每天都计；无截止日不出现）。</summary>
        public bool OccursOnDay(DateTime day)
        {
            if (!DueDate.HasValue) return false;
            var from = (StartDate ?? DueDate).Value.Date;
            return from <= day && day <= DueDate.Value.Date;
        }

        /// <summary>完成时的下一次 occurrence：按规则平移截止/开始（保时刻与跨度）；不重复或无截止日返回 null。
        /// 每月用 AddMonths 内置夹紧（1/31→2/28）；工作日跳过周六日（周五→周一）。</summary>
        public TodoItem? NextOccurrence()
        {
            if (Recurrence == TodoRecurrence.None || !DueDate.HasValue) return null;
            var due = DueDate.Value;
            DateTime next;
            switch (Recurrence)
            {
                case TodoRecurrence.Daily: next = due.AddDays(1); break;
                case TodoRecurrence.Weekly: next = due.AddDays(7); break;
                case TodoRecurrence.Monthly: next = due.AddMonths(1); break;
                default:
                    next = due.AddDays(1);
                    while (next.DayOfWeek == DayOfWeek.Saturday || next.DayOfWeek == DayOfWeek.Sunday)
                        next = next.AddDays(1);
                    break;
            }
            var delta = next - due;
            var clone = Clone();
            clone.Id = Guid.NewGuid();
            clone.CreatedAt = DateTime.Now;
            clone.IsCompleted = false;
            clone.CompletedAt = null;
            clone.ReminderSent = false;
            clone.DeletedAt = null;
            clone.DueDate = next;
            clone.StartDate = StartDate?.Add(delta);
            return clone;
        }
    }
}
