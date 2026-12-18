using System;
using System.Globalization;
using System.Linq;
using Taskly.Models;

namespace Taskly.ViewModels
{
    /// <summary>任务列表行：包装 POCO 模型，变更写穿并通知主 VM 保存/刷新。</summary>
    public sealed class TodoItemViewModel : ViewModelBase
    {
        private readonly MainViewModel _owner;

        public TodoItem Model { get; }

        public TodoItemViewModel(TodoItem model, MainViewModel owner)
        {
            Model = model;
            _owner = owner;
        }

        public string Title => Model.Title;
        public string? Notes => Model.Notes;
        public TodoPriority Priority => Model.Priority;
        public DateTime? DueDate => Model.DueDate;
        public DateTime? StartDate => Model.StartDate;
        public DateTime? DeletedAt => Model.DeletedAt;
        public string DeletedText => Model.DeletedAt.HasValue
            ? "删除于 " + Model.DeletedAt.Value.ToString("M/d HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;
        public bool IsOverdue => Model.DueDate.HasValue && Model.DueDate.Value < DateTime.Now && !Model.IsCompleted;
        public string CategoryName => _owner.GetCategoryName(Model.CategoryId);
        public string CategoryDisplay => _owner.GetCategoryDisplay(Model.CategoryId);
        public string MetaText => $"{CategoryDisplay} · {PriorityText}优先级" + (IsRecurring ? " · " + RecurrenceText : "");

        public bool IsRecurring => Model.Recurrence != TodoRecurrence.None;
        public string RecurrenceText => Model.Recurrence switch
        {
            TodoRecurrence.Daily => "每天",
            TodoRecurrence.Weekly => "每周",
            TodoRecurrence.Monthly => "每月",
            TodoRecurrence.Weekdays => "工作日",
            _ => string.Empty
        };

        /// <summary>面板时间列：纯截止 → HH:mm/当天；时段事件 → 起止区间（跨天带日期）。</summary>
        public string TimeText => WithDays(RangeText);

        /// <summary>列表截止列：友好文本（今天/明天/日期）；时段事件显示区间；追加剩余/过期天数。</summary>
        public string DueDisplayText
        {
            get
            {
                var due = Model.DueDate;
                if (!due.HasValue) return string.Empty;
                var now = DateTime.Now;
                var start = Model.StartDate;
                if (start.HasValue) return WithDays(RangeText);
                var time = due.Value.Hour == 23 && due.Value.Minute == 59
                    ? string.Empty
                    : " " + due.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
                string baseText;
                if (due.Value < now) baseText = due.Value.ToString("M月d日", CultureInfo.InvariantCulture);
                else if (due.Value.Date == now.Date) baseText = "今天" + time;
                else if (due.Value.Date == now.Date.AddDays(1)) baseText = "明天" + time;
                else baseText = due.Value.ToString("M月d日", CultureInfo.InvariantCulture) + time;
                return WithDays(baseText);
            }
        }

        private string RangeText
        {
            get
            {
                var due = Model.DueDate;
                if (!due.HasValue) return string.Empty;
                var start = Model.StartDate;
                if (!start.HasValue) return EndText(due.Value);
                if (start.Value.Date == due.Value.Date)
                    return $"{RelDay(start.Value, DateTime.Now)} {start.Value.ToString("HH:mm", CultureInfo.InvariantCulture)}-{EndText(due.Value)}";
                return $"{start.Value.ToString("M/d HH:mm", CultureInfo.InvariantCulture)}→{EndFull(due.Value)}";
            }
        }

        /// <summary>剩余自然日：负=已过期；已完成/已删除/无截止为 null。</summary>
        public int? DaysLeft
        {
            get
            {
                if (Model.IsCompleted || Model.DeletedAt != null || !Model.DueDate.HasValue) return null;
                return (int)(Model.DueDate.Value.Date - DateTime.Today).TotalDays;
            }
        }

        public bool IsDueSoon => DaysLeft.HasValue && DaysLeft.Value >= 0 && DaysLeft.Value <= 1;

        public string DaysText
        {
            get
            {
                var d = DaysLeft;
                if (!d.HasValue) return string.Empty;
                if (d.Value < 0) return $"已过期{-d.Value}天";
                if (d.Value == 0) return "今天";
                if (d.Value == 1) return "明天";
                return $"还有{d.Value}天";
            }
        }

        /// <summary>追加剩余/过期天数；今明两天且非跨天区间时基础文本已含今天/明天，不重复。</summary>
        private string WithDays(string baseText)
        {
            var d = DaysLeft;
            if (!d.HasValue || baseText.Length == 0) return baseText;
            var start = Model.StartDate;
            var due = Model.DueDate!.Value;
            var multiDay = start.HasValue && start.Value.Date != due.Date;
            if (d.Value < 0 || d.Value > 1 || multiDay)
                return $"{baseText} · {DaysText}";
            return baseText;
        }

        private static string EndText(DateTime d)
            => d.Hour == 23 && d.Minute == 59 ? "当天" : d.ToString("HH:mm", CultureInfo.InvariantCulture);

        private static string EndFull(DateTime d)
            => d.Hour == 23 && d.Minute == 59
                ? d.ToString("M/d", CultureInfo.InvariantCulture) + " 当天"
                : d.ToString("M/d HH:mm", CultureInfo.InvariantCulture);

        private static string RelDay(DateTime d, DateTime now)
        {
            if (d.Date == now.Date) return "今天";
            if (d.Date == now.Date.AddDays(1)) return "明天";
            return d.ToString("M/d", CultureInfo.InvariantCulture);
        }

        private string PriorityText
        {
            get
            {
                switch (Model.Priority)
                {
                    case TodoPriority.High: return "高";
                    case TodoPriority.Low: return "低";
                    case TodoPriority.None: return "无";
                    default: return "中";
                }
            }
        }

        public string NotesPreview
        {
            get
            {
                var notes = Model.Notes;
                if (string.IsNullOrWhiteSpace(notes)) return string.Empty;
                var firstLine = notes!.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                     .FirstOrDefault()?.Trim() ?? string.Empty;
                return firstLine.Length > 60 ? firstLine.Substring(0, 60) + "…" : firstLine;
            }
        }

        public bool IsCompleted
        {
            get => Model.IsCompleted;
            set
            {
                if (Model.IsCompleted == value) return;
                Model.IsCompleted = value;
                Model.CompletedAt = value ? DateTime.Now : (DateTime?)null;
                // 重新打开的任务允许再提醒一次
                if (!value) Model.ReminderSent = false;
                // 重复任务完成时生成下一次（主 VM 延后到 dispatcher，避免绑定回调内重入）
                if (value) _owner.OnTaskCompleted(this);
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsOverdue));
                _owner.OnTaskMutated();
            }
        }

        /// <summary>编辑对话框回填模型后刷新整行绑定。</summary>
        public void RefreshFromModel() => RaiseAllPropertiesChanged();

        /// <summary>是否当前选中的卡片（单击卡片 body 的常驻高亮，选中态由主 VM 持有）。</summary>
        public bool IsSelectedCard => ReferenceEquals(_owner.SelectedCard, this);

        internal void RaiseIsSelectedCard() => OnPropertyChanged(nameof(IsSelectedCard));

        /// <summary>当前搜索关键词（主 VM SearchText 去空白）：标题/备注预览命中高亮用，搜索变化时主 VM 逐行通知。</summary>
        public string SearchKeyword => _owner.SearchText.Trim();

        internal void RaiseSearchKeyword() => OnPropertyChanged(nameof(SearchKeyword));
    }
}
