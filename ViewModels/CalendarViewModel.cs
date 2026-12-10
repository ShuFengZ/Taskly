using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;

namespace Taskly.ViewModels
{
    /// <summary>月历状态机：42 格（周一开头）、月导航、选中日、当日明细集合。
    /// 格子条与面板行复用 MainViewModel.Tasks 的同一批实例，勾选/编辑全视图免费同步。</summary>
    public sealed class CalendarViewModel : ViewModelBase
    {
        private readonly MainViewModel _owner;
        private readonly DispatcherTimer _midnightTimer;
        private DateTime _monthFirstDay;
        private DateTime _lastToday;
        private DayViewModel? _selectedDay;

        public ObservableCollection<DayViewModel> Days { get; } = new ObservableCollection<DayViewModel>();
        public IReadOnlyList<string> WeekdayHeaders { get; } = new[] { "一", "二", "三", "四", "五", "六", "日" };
        public ObservableCollection<TodoItemViewModel> SelectedDayTasks { get; } = new ObservableCollection<TodoItemViewModel>();

        public string MonthTitle => $"{_monthFirstDay.Year}年{_monthFirstDay.Month}月";
        /// <summary>当前显示月首日：主 VM 徽标统计范围用。</summary>
        public DateTime MonthFirstDay => _monthFirstDay;
        public DayViewModel? SelectedDay => _selectedDay;
        public DateTime? SelectedDate => _selectedDay?.Date;
        public bool HasSelectedDay => _selectedDay != null;

        public string SelectedDayTitle
        {
            get
            {
                if (_selectedDay == null) return string.Empty;
                var date = _selectedDay.Date;
                return $"{date.Month}月{date.Day}日 周{WeekdayHeaders[((int)date.DayOfWeek + 6) % 7]}";
            }
        }

        public bool SelectedDayIsEmpty => HasSelectedDay && SelectedDayTasks.Count == 0;

        public ICommand PreviousMonthCommand { get; }
        public ICommand NextMonthCommand { get; }
        public ICommand GoToTodayCommand { get; }
        public ICommand SelectDayCommand { get; }
        public ICommand NewTaskOnDateCommand { get; }

        public CalendarViewModel(MainViewModel owner)
        {
            _owner = owner;
            _monthFirstDay = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            _lastToday = DateTime.Today;

            PreviousMonthCommand = new RelayCommand(_ => ChangeMonth(-1));
            NextMonthCommand = new RelayCommand(_ => ChangeMonth(1));
            GoToTodayCommand = new RelayCommand(_ => GoToToday());
            SelectDayCommand = new RelayCommand(p => SelectDay(p as DayViewModel));
            NewTaskOnDateCommand = new RelayCommand(
                p =>
                {
                    if (p is DayViewModel day) _owner.NewTaskOnDate(day.Date);
                    else if (p is DateTime date) _owner.NewTaskOnDate(date);
                },
                p => p is DayViewModel || p is DateTime);

            BuildMonth();
            SelectDay(Days.FirstOrDefault(d => d.IsCurrentMonth && d.Date == DateTime.Today));
            Refresh();

            // 托盘常驻可能整夜开着：跨午夜刷新今日高亮
            _midnightTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            _midnightTimer.Tick += (s, e) =>
            {
                if (DateTime.Today == _lastToday) return;
                _lastToday = DateTime.Today;
                Refresh();
            };
            _midnightTimer.Start();
        }

        /// <summary>唯一外部刷新入口：RefreshView 延后闭包 / 切换视图 / 切月 / 点格调用。</summary>
        internal void Refresh()
        {
            var (capNoOverflow, capWithOverflow) = CellCapacities();
            foreach (var day in Days)
            {
                day.UpdateTasks(GetDayTasks(day.Date), capNoOverflow, capWithOverflow);
                day.RefreshToday();
            }
            RebuildSelectedDayTasks();
        }

        // 格内行高实测估值：日期行 17 / 任务行 16 / 溢出行 14（FontSize 12/11/10.5）
        private const double DateRowHeight = 17;
        private const double TaskRowHeight = 16;
        private const double OverflowRowHeight = 14;
        private double _gridHeight;
        private double _cellContentHeight;

        /// <summary>主窗口日格区 SizeChanged 喂入实测高度；未测量前退回 3 行旧行为。</summary>
        internal void SetGridHeight(double gridHeight)
        {
            _gridHeight = gridHeight;
            UpdateCellHeight();
        }

        /// <summary>切月改变行数（5/6）但日格区高度不变，SizeChanged 不触发，需主动重算。</summary>
        private void UpdateCellHeight()
        {
            var rows = Days.Count / 7;
            if (rows == 0 || _gridHeight <= 0) return;
            // 格外 margin 4 + 边框 2 + 内 padding 6
            var h = _gridHeight / rows - 12;
            if (Math.Abs(h - _cellContentHeight) < 0.5) return;
            _cellContentHeight = h;
            Refresh();
        }

        /// <summary>容量自适应：全放得下就全显示；否则预留一行「+N 更多」。</summary>
        private (int capNoOverflow, int capWithOverflow) CellCapacities()
        {
            if (_cellContentHeight <= 0) return (3, 3);
            var noOverflow = Math.Max(1, (int)((_cellContentHeight - DateRowHeight) / TaskRowHeight));
            var withOverflow = Math.Max(1, (int)((_cellContentHeight - DateRowHeight - OverflowRowHeight) / TaskRowHeight));
            return (noOverflow, withOverflow);
        }

        private void BuildMonth()
        {
            var offset = ((int)_monthFirstDay.DayOfWeek + 6) % 7; // 周一开头，Sunday=0 → 偏移 6
            var start = _monthFirstDay.AddDays(-offset);
            // 按需行数：覆盖本月所需的最少整周（5 或 6 行），不浪费整行下月日期
            var needed = offset + DateTime.DaysInMonth(_monthFirstDay.Year, _monthFirstDay.Month);
            var cellCount = ((needed + 6) / 7) * 7;
            Days.Clear();
            for (var i = 0; i < cellCount; i++)
            {
                var date = start.AddDays(i);
                Days.Add(new DayViewModel(date,
                    date.Year == _monthFirstDay.Year && date.Month == _monthFirstDay.Month));
            }
        }

        private void ChangeMonth(int delta)
        {
            _monthFirstDay = _monthFirstDay.AddMonths(delta);
            OnPropertyChanged(nameof(MonthTitle));
            var keep = SelectedDate;
            BuildMonth();
            UpdateCellHeight();
            var target = keep.HasValue
                ? Days.FirstOrDefault(d => d.IsCurrentMonth && d.Date == keep.Value)
                : null;
            SelectDay(target ?? Days.First(d => d.IsCurrentMonth && d.Date.Day == 1));
            Refresh();
            _owner.OnCalendarMonthChanged();
        }

        private void GoToToday()
        {
            var today = DateTime.Today;
            _monthFirstDay = new DateTime(today.Year, today.Month, 1);
            OnPropertyChanged(nameof(MonthTitle));
            BuildMonth();
            UpdateCellHeight();
            SelectDay(Days.First(d => d.Date == today));
            Refresh();
            _owner.OnCalendarMonthChanged();
        }

        private void SelectDay(DayViewModel? day)
        {
            var old = _selectedDay;
            _selectedDay = day;
            if (old != null) old.IsSelected = false;
            if (day != null) day.IsSelected = true;
            OnPropertyChanged(nameof(SelectedDay));
            OnPropertyChanged(nameof(SelectedDate));
            OnPropertyChanged(nameof(HasSelectedDay));
            OnPropertyChanged(nameof(SelectedDayTitle));
            RebuildSelectedDayTasks();
        }

        /// <summary>日历要时间升序（23:59 天然最后），不绑 TasksView（其排序是完成沉底→优先级）。
        /// 跨天事件出现在区间内每一格。</summary>
        private List<TodoItemViewModel> GetDayTasks(DateTime date)
            => _owner.Tasks
                .Where(t => OccursOn(t, date) && _owner.MatchesFilters(t))
                .OrderBy(t => (t.StartDate ?? t.DueDate)!.Value)
                .ThenBy(t => t.Priority)
                .ThenByDescending(t => t.Model.CreatedAt)
                .ToList();

        private static bool OccursOn(TodoItemViewModel task, DateTime date)
        {
            var due = task.DueDate;
            if (!due.HasValue) return false;
            var start = task.StartDate;
            if (!start.HasValue) return due.Value.Date == date;
            return date >= start.Value.Date && date <= due.Value.Date;
        }

        private void RebuildSelectedDayTasks()
        {
            var target = _selectedDay == null
                ? new List<TodoItemViewModel>()
                : GetDayTasks(_selectedDay.Date);
            // 序列相同则不动集合：纯勾选时面板行容器不重建，焦点/滚动不丢
            if (!SameSequence(SelectedDayTasks, target))
            {
                SelectedDayTasks.Clear();
                foreach (var task in target) SelectedDayTasks.Add(task);
            }
            OnPropertyChanged(nameof(SelectedDayIsEmpty));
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
