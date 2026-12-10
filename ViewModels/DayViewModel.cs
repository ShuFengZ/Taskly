using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace Taskly.ViewModels
{
    /// <summary>月历单格：日期元数据 + 可见任务条（容量按格高自适应，与主列表共享实例）+ 溢出计数。</summary>
    public sealed class DayViewModel : ViewModelBase
    {
        private bool _isToday;
        private bool _isSelected;
        private int _overflowCount;

        public DateTime Date { get; }
        public int DayNumber => Date.Day;
        public bool IsCurrentMonth { get; }
        public bool IsToday => _isToday;

        public bool IsSelected
        {
            get => _isSelected;
            internal set => SetProperty(ref _isSelected, value);
        }

        public ObservableCollection<TodoItemViewModel> Tasks { get; } = new ObservableCollection<TodoItemViewModel>();

        public int OverflowCount
        {
            get => _overflowCount;
            internal set
            {
                if (SetProperty(ref _overflowCount, value)) OnPropertyChanged(nameof(HasOverflow));
            }
        }

        public bool HasOverflow => _overflowCount > 0;

        /// <summary>UIAutomation 定位用。</summary>
        public string AutomationName => Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        public DayViewModel(DateTime date, bool isCurrentMonth)
        {
            Date = date;
            IsCurrentMonth = isCurrentMonth;
            _isToday = date == DateTime.Today;
        }

        internal void RefreshToday()
        {
            var today = Date == DateTime.Today;
            SetProperty(ref _isToday, today);
        }

        internal void UpdateTasks(IReadOnlyList<TodoItemViewModel> all, int capNoOverflow, int capWithOverflow)
        {
            // 全放得下就不留溢出行；放不下才按「预留溢出行」的容量截断
            var visibleCount = all.Count <= capNoOverflow ? all.Count : capWithOverflow;
            var visible = all.Count <= visibleCount ? all : all.Take(visibleCount).ToList();
            // 序列相同则不动集合：纯勾选时格子容器不重建
            if (!SameSequence(Tasks, visible))
            {
                Tasks.Clear();
                foreach (var task in visible) Tasks.Add(task);
            }
            OverflowCount = Math.Max(0, all.Count - visibleCount);
        }

        private static bool SameSequence(ObservableCollection<TodoItemViewModel> a, IReadOnlyList<TodoItemViewModel> b)
        {
            if (a.Count != b.Count) return false;
            for (var i = 0; i < a.Count; i++)
                if (!ReferenceEquals(a[i], b[i])) return false;
            return true;
        }
    }
}
