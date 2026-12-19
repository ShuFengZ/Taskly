using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using Taskly.Models;
using Taskly.Services;
using Taskly.Views;

namespace Taskly.ViewModels
{
    public sealed class MainViewModel : ViewModelBase
    {
        private readonly DataStore _data;
        private readonly CollectionViewSource _viewSource;

        private string _quickAddText = string.Empty;
        private string _searchText = string.Empty;
        private int _selectedFilterIndex;
        private CategoryViewModel? _selectedCategory;

        public ObservableCollection<TodoItemViewModel> Tasks { get; }
        public ICollectionView TasksView => _viewSource.View;
        public ObservableCollection<CategoryViewModel> CategoryViews { get; } = new ObservableCollection<CategoryViewModel>();
        /// <summary>侧栏便签内联分组行：内容变更经 NoteService.NotesChanged 推送重建。</summary>
        public ObservableCollection<NoteRow> NoteRows { get; } = new ObservableCollection<NoteRow>();
        public bool NoteListEmpty => NoteRows.Count == 0;
        public int NoteCount => NoteRows.Count;
        public ICommand NewNoteCommand { get; }

        public string QuickAddText
        {
            get => _quickAddText;
            set
            {
                if (SetProperty(ref _quickAddText, value))
                {
                    // 实时预览：识别出日期/时间才显示，回车前可见防误剥
                    var preview = QuickAddInput.Parse(value, DateTime.Now).Preview;
                    if (preview != _quickAddPreview)
                    {
                        _quickAddPreview = preview;
                        OnPropertyChanged(nameof(QuickAddPreview));
                    }
                }
            }
        }

        private string _quickAddPreview = string.Empty;
        public string QuickAddPreview => _quickAddPreview;

        public string SearchText
        {
            get => _searchText;
            set
            {
                if (SetProperty(ref _searchText, value))
                {
                    // 命中高亮读行 VM 的 SearchKeyword：搜索变化逐行通知，与视图刷新同帧生效
                    foreach (var t in Tasks) t.RaiseSearchKeyword();
                    RefreshView();
                }
            }
        }

        /// <summary>0=全部 1=未完成 2=已完成 3=回收站</summary>
        public int SelectedFilterIndex
        {
            get => _selectedFilterIndex;
            set
            {
                if (SetProperty(ref _selectedFilterIndex, value))
                {
                    // 回收站只有列表形态
                    if (value == 3 && ViewMode != 0)
                    {
                        _viewMode = 0;
                        _data.Settings.ViewMode = 0;
                        _data.SaveSettings();
                        RaiseViewModeChanged();
                    }
                    RefreshView();
                }
            }
        }

        public CategoryViewModel? SelectedCategory
        {
            get => _selectedCategory;
            set { if (SetProperty(ref _selectedCategory, value)) RefreshView(); }
        }

        public int AllCount => CountStatus(0);
        public int ActiveCount => CountStatus(1);
        public int CompletedCount => CountStatus(2);
        /// <summary>回收站只有列表形态且忽略其余筛选，故始终全局。</summary>
        public int TrashCount => Tasks.Count(t => t.DeletedAt != null);

        /// <summary>徽标统计范围按当前视图：日历=显示月；列表/四象限=月份筛选（null=全部月份）。</summary>
        private DateTime? CountScopeMonth => IsCalendarView ? Calendar?.MonthFirstDay : ListMonthFilter;

        public string CountScopeText => _todayScope
            ? "统计范围：今天"
            : CountScopeMonth is DateTime m
                ? $"统计范围：{m.Year}年{m.Month}月"
                : "统计范围：全部月份";

        /// <summary>列表/四象限的月份筛选（null=全部月份），与日历显示月各自独立；默认当月，不持久化。</summary>
        private DateTime? _listMonth;
        private DateTime? ListMonthFilter => _listMonth;

        /// <summary>今天态：时间范围维度（月份菜单第三档），与状态/分类/搜索叠加、绕过月份筛选；不持久化。</summary>
        private bool _todayScope;
        public bool IsTodayScope => _todayScope;

        /// <summary>月份导航标题：筛选月为「XXXX年XX月」，全部月份态为字面掩码「XXXX年XX月」（任意月）。</summary>
        public string MonthNavTitleText => _listMonth is DateTime m
            ? $"{m.Year}年{m.Month}月"
            : "XXXX年XX月";

        /// <summary>月份范围按钮文案 = 当前态：今天的事 / 全部月份 / 当前月份 / 指定月份（‹ › 锁在非当前月）。</summary>
        public string MonthMenuButtonText => _todayScope ? "今天的事"
            : _listMonth == null ? "全部月份"
            : IsCurrentMonthSelected ? "当前月份" : "指定月份";

        /// <summary>是否处于按月筛选态（控制「全部」按钮显隐；「当前月份」恒留作重新锁月入口）。</summary>
        public bool IsMonthNavActive => _listMonth != null;

        public ICommand ListPrevMonthCommand { get; }
        public ICommand ListNextMonthCommand { get; }
        public ICommand ListCurrentMonthCommand { get; }
        public ICommand ClearMonthFilterCommand { get; }
        /// <summary>月份下拉菜单：参数 "month"=锁回当前月份，"clear"=全部月份，"today"=今天态。</summary>
        public ICommand MonthMenuCommand { get; }

        /// <summary>下拉菜单里「当前月份」项是否为当前选中（月份筛选锁在当月时打点；今天态不打点）。</summary>
        public bool IsCurrentMonthSelected
        {
            get
            {
                if (_todayScope || _listMonth == null) return false;
                var today = DateTime.Today;
                return _listMonth.Value.Year == today.Year && _listMonth.Value.Month == today.Month;
            }
        }

        /// <summary>下拉菜单里「全部月份」项是否为当前选中（非今天态且未锁月）。</summary>
        public bool IsAllMonthsScope => !_todayScope && _listMonth == null;

        // ---------- 今日进度卡（仅今天态显示；今日账本口径，与列表完全镜像） ----------
        /// <summary>分段条上限：超过转连续条，避免格数过多碎成渣。</summary>
        private const int TodaySegmentCap = 20;
        private int _todayDone;
        private int _todayTotal;
        private int _todayOverdue;
        private IReadOnlyList<bool> _todaySegments = Array.Empty<bool>();

        public int TodayProgressDone => _todayDone;
        public int TodayProgressTotal => _todayTotal;
        public string TodayRemainingText => $"剩余 {_todayTotal - _todayDone} 项";
        public string TodayOverdueText => $"逾期 {_todayOverdue} 项";
        public bool TodayHasOverdue => _todayOverdue > 0;
        public bool TodayHasTasks => _todayTotal > 0;
        public bool TodayUseContinuousBar => _todayTotal > TodaySegmentCap;
        /// <summary>分段条数据（完成在前）：一任务一格；连续条态为空集。</summary>
        public IReadOnlyList<bool> TodaySegments => _todaySegments;

        /// <summary>今日进度 = 今日账本的完成进度（与列表 IsTodayRelevant 同口径：今天到期/跨天今天/过期未完成/过期但今天完成）；
        /// 跟随优先级/分类/搜索（复用 MatchesWith，状态传 0 不叠加），不跟状态与月份。仅今天态计算。
        /// 分母=列表行数、分子=列表勾选数（全部状态态）；今天完成过期任务留在账里沉底，分数照涨，次日自动出账。</summary>
        private void RefreshTodayProgress()
        {
            if (!_todayScope) return;
            var now = DateTime.Now;
            int total = 0, done = 0, overdue = 0;
            foreach (var t in Tasks)
            {
                var m = t.Model;
                // HasValue 守卫供编译器推断（IsTodayRelevant 内含同检查，语义不重复）
                if (!m.DueDate.HasValue || !IsTodayRelevant(m)) continue;
                if (!MatchesWith(t, 0, SelectedCategory, null, false)) continue;
                total++;
                if (m.IsCompleted) done++;
                else if (m.DueDate.Value < now) overdue++;
            }
            _todayDone = done;
            _todayTotal = total;
            _todayOverdue = overdue;
            _todaySegments = total <= TodaySegmentCap
                ? Enumerable.Repeat(true, done).Concat(Enumerable.Repeat(false, total - done)).ToList()
                : Array.Empty<bool>();
            OnPropertyChanged(nameof(TodayProgressDone));
            OnPropertyChanged(nameof(TodayProgressTotal));
            OnPropertyChanged(nameof(TodayRemainingText));
            OnPropertyChanged(nameof(TodayOverdueText));
            OnPropertyChanged(nameof(TodayHasOverdue));
            OnPropertyChanged(nameof(TodayHasTasks));
            OnPropertyChanged(nameof(TodayUseContinuousBar));
            OnPropertyChanged(nameof(TodaySegments));
        }

        /// <summary>跨午夜：今天口径/徽标随日期失效，整视图重算（ReminderService 跨天事件驱动）。</summary>
        internal void OnDayChanged() => RefreshView();

        private void ShiftListMonth(int delta)
        {
            // 全部月份态下翻月：以当前月为锚（‹=上个月 / ›=下个月），点即重新锁月
            var today = DateTime.Today;
            var baseMonth = _listMonth ?? new DateTime(today.Year, today.Month, 1);
            _listMonth = baseMonth.AddMonths(delta);
            RaiseMonthFilterChanged();
        }

        private void RaiseMonthFilterChanged()
        {
            OnPropertyChanged(nameof(MonthNavTitleText));
            OnPropertyChanged(nameof(IsMonthNavActive));
            OnPropertyChanged(nameof(IsCurrentMonthSelected));
            OnPropertyChanged(nameof(MonthMenuButtonText));
            OnPropertyChanged(nameof(IsTodayScope));
            OnPropertyChanged(nameof(IsAllMonthsScope));
            RefreshView();
        }

        /// <summary>退出今天态回当前月份（进日历视图 / 新任务不属今天时）。</summary>
        private void ExitTodayToCurrentMonth()
        {
            _todayScope = false;
            var today = DateTime.Today;
            _listMonth = new DateTime(today.Year, today.Month, 1);
            RaiseMonthFilterChanged();
        }

        /// <summary>状态行徽标 = 切换预览：状态换成该行，分类/优先级/搜索/月份保持。</summary>
        private int CountStatus(int statusIndex)
            => Tasks.Count(t => MatchesWith(t, statusIndex, SelectedCategory, CountScopeMonth, _todayScope));
        public bool IsEmptyView => !TasksView.Cast<object>().Any();
        public bool IsDarkTheme => ThemeService.Current == AppTheme.Dark;

        public CalendarViewModel Calendar { get; }
        public QuadrantViewModel Quadrant { get; }
        /// <summary>统计视图（完成热力图 + 周/月柱状图）：按完成日期分桶，与 Tasks 同一批实例即时联动。</summary>
        public StatsViewModel Stats { get; }

        /// <summary>当前选中的任务卡片（单击卡片 body）：高亮常驻、点另一张转移、点空白取消；不持久化。</summary>
        private TodoItemViewModel? _selectedCard;
        internal TodoItemViewModel? SelectedCard => _selectedCard;

        internal void SelectCard(TodoItemViewModel? card)
        {
            if (ReferenceEquals(_selectedCard, card)) return;
            var old = _selectedCard;
            _selectedCard = card;
            old?.RaiseIsSelectedCard();
            card?.RaiseIsSelectedCard();
        }

        /// <summary>主视图：0=列表 1=日历 2=四象限 3=统计。持久化；旧 IsCalendarView=true 迁移为 1。</summary>
        private int _viewMode;
        public int ViewMode
        {
            get => _viewMode;
            set
            {
                if (SetProperty(ref _viewMode, value))
                {
                    RaiseViewModeChanged();
                    // 徽标范围随视图切换：日历=显示月 / 列表·四象限·统计=全时段
                    _data.Settings.ViewMode = value;
                    _data.SaveSettings();
                    RefreshView();
                }
            }
        }

        public bool IsCalendarView => ViewMode == 1;
        public bool IsQuadrantView => ViewMode == 2;
        public bool IsStatsView => ViewMode == 3;

        /// <summary>象限手动分割比例（settings 读写，拖拽结束即落盘）。</summary>
        internal double QuadrantRowRatio
        {
            get => _data.Settings.QuadrantRowRatio;
            set { _data.Settings.QuadrantRowRatio = value; _data.SaveSettings(); }
        }
        internal double QuadrantColRatio
        {
            get => _data.Settings.QuadrantColRatio;
            set { _data.Settings.QuadrantColRatio = value; _data.SaveSettings(); }
        }

        private void RaiseViewModeChanged()
        {
            OnPropertyChanged(nameof(ViewMode));
            OnPropertyChanged(nameof(IsCalendarView));
            OnPropertyChanged(nameof(IsQuadrantView));
            OnPropertyChanged(nameof(IsStatsView));
        }

        private bool _isDayPanelCollapsed;
        /// <summary>当日明细面板收起：日历独享主区（格宽约翻倍），状态持久化。</summary>
        public bool IsDayPanelCollapsed
        {
            get => _isDayPanelCollapsed;
            set
            {
                if (SetProperty(ref _isDayPanelCollapsed, value))
                {
                    _data.Settings.PanelCollapsed = value;
                    _data.SaveSettings();
                    OnPropertyChanged(nameof(PanelToggleText));
                }
            }
        }

        public string PanelToggleText => IsDayPanelCollapsed ? "展开面板" : "收起面板";

        // ---------- 活跃筛选可视化（chips 条 + 组标题点亮） ----------
        public bool IsStatusFiltered => SelectedFilterIndex == 1 || SelectedFilterIndex == 2;
        public bool IsPriorityFiltered => PriorityFilter > 0;
        public bool IsCategoryFiltered => SelectedCategory != null && !SelectedCategory.IsAll;
        public bool HasActiveFilters => IsStatusFiltered || IsPriorityFiltered || IsCategoryFiltered;

        public string StatusGroupLabel => SelectedFilterIndex switch
        {
            1 => "状态 · 未完成",
            2 => "状态 · 已完成",
            3 => "回收站",
            _ => "状态"
        };

        public string PriorityGroupLabel => PriorityFilter switch
        {
            1 => "优先级 · 高",
            2 => "优先级 · 中",
            3 => "优先级 · 低",
            4 => "优先级 · 无",
            _ => "优先级"
        };

        public string CategoryGroupLabel => IsCategoryFiltered ? "分类 · " + SelectedCategory!.Name : "分类";
        public string StatusChipText => SelectedFilterIndex switch
        {
            1 => "状态: 未完成",
            2 => "状态: 已完成",
            _ => "状态"
        };
        public string PriorityChipText => PriorityFilter switch { 1 => "优先级: 高", 2 => "优先级: 中", 3 => "优先级: 低", _ => "优先级: 无" };
        public string CategoryChipText => "分类: " + (SelectedCategory?.Name ?? string.Empty);

        public ICommand ClearStatusFilterCommand { get; }
        public ICommand ClearPriorityFilterCommand { get; }
        public ICommand ClearCategoryFilterCommand { get; }
        public ICommand ClearAllFiltersCommand { get; }

        private int _priorityFilter;
        /// <summary>0=全部 1=高 2=中 3=低，与状态/分类/搜索叠加。</summary>
        public int PriorityFilter
        {
            get => _priorityFilter;
            set
            {
                if (SetProperty(ref _priorityFilter, value))
                {
                    _data.Settings.PriorityFilter = value;
                    _data.SaveSettings();
                    RefreshView();
                }
            }
        }

        public ICommand QuickAddCommand { get; }
        public ICommand NewTaskCommand { get; }
        public ICommand EditTaskCommand { get; }
        public ICommand DeleteTaskCommand { get; }
        public ICommand SetThemeCommand { get; }
        public ICommand ManageCategoriesCommand { get; }
        public ICommand ExportMonthCommand { get; }
        public ICommand SetViewCommand { get; }
        public ICommand ToggleDayPanelCommand { get; }
        public ICommand RestoreTaskCommand { get; }
        public ICommand PurgeTaskCommand { get; }
        public ICommand EmptyTrashCommand { get; }
        public ICommand ToggleCollapseCommand { get; }
        public ICommand SetPriorityFilterCommand { get; }

        public MainViewModel(DataStore data)
        {
            _data = data;
            Tasks = new ObservableCollection<TodoItemViewModel>(
                data.Tasks.Select(t => new TodoItemViewModel(t, this)));
            _viewSource = new CollectionViewSource { Source = Tasks };
            _viewSource.Filter += OnFilter;
            ((ListCollectionView)_viewSource.View).CustomSort = new TodoComparer();

            QuickAddCommand = new RelayCommand(_ => QuickAdd(), _ => !string.IsNullOrWhiteSpace(QuickAddText));
            NewTaskCommand = new RelayCommand(_ => NewTask());
            EditTaskCommand = new RelayCommand(p => EditTask(p as TodoItemViewModel));
            DeleteTaskCommand = new RelayCommand(p => DeleteTask(p as TodoItemViewModel));
            SetThemeCommand = new RelayCommand(p => SetTheme(p as string == "1" ? AppTheme.Dark : AppTheme.Light));
            ManageCategoriesCommand = new RelayCommand(_ => ManageCategories());
            ExportMonthCommand = new RelayCommand(_ => ExportMonth());
            NewNoteCommand = new RelayCommand(_ => App.Current.Notes?.CreateNote());
            SetViewCommand = new RelayCommand(p => SetView(p as string == "1" ? 1 : p as string == "2" ? 2 : p as string == "3" ? 3 : 0));
            ToggleDayPanelCommand = new RelayCommand(_ => IsDayPanelCollapsed = !IsDayPanelCollapsed);
            RestoreTaskCommand = new RelayCommand(p => RestoreTask(p as TodoItemViewModel));
            PurgeTaskCommand = new RelayCommand(p => PurgeTask(p as TodoItemViewModel));
            EmptyTrashCommand = new RelayCommand(_ => EmptyTrash(), _ => TrashCount > 0);
            ToggleCollapseCommand = new RelayCommand(p => ToggleCollapse(p as CategoryViewModel));
            SetPriorityFilterCommand = new RelayCommand(p =>
            {
                if (int.TryParse(p as string, out var v) && v >= 0 && v <= 4) PriorityFilter = v;
            });
            ListPrevMonthCommand = new RelayCommand(_ => ShiftListMonth(-1));
            ListNextMonthCommand = new RelayCommand(_ => ShiftListMonth(1));
            ListCurrentMonthCommand = new RelayCommand(_ =>
            {
                _todayScope = false;
                var today = DateTime.Today;
                _listMonth = new DateTime(today.Year, today.Month, 1);
                RaiseMonthFilterChanged();
            });
            ClearMonthFilterCommand = new RelayCommand(_ =>
            {
                _todayScope = false;
                _listMonth = null;
                RaiseMonthFilterChanged();
            });
            MonthMenuCommand = new RelayCommand(p =>
            {
                if (p as string == "today")
                {
                    _todayScope = true;
                    RaiseMonthFilterChanged();
                }
                else if (p as string == "month") ListCurrentMonthCommand.Execute(null);
                else ClearMonthFilterCommand.Execute(null);
            });
            ClearStatusFilterCommand = new RelayCommand(_ => SelectedFilterIndex = 0);
            ClearPriorityFilterCommand = new RelayCommand(_ => PriorityFilter = 0);
            ClearCategoryFilterCommand = new RelayCommand(_ =>
                SelectedCategory = CategoryViews.FirstOrDefault(c => c.IsAll));
            ClearAllFiltersCommand = new RelayCommand(_ =>
            {
                SelectedFilterIndex = 0;
                PriorityFilter = 0;
                SelectedCategory = CategoryViews.FirstOrDefault(c => c.IsAll);
            });

            RebuildCategoryViews();
            Calendar = new CalendarViewModel(this);
            Quadrant = new QuadrantViewModel(this);
            Stats = new StatsViewModel(this);
            // 旧 settings.json 只存 IsCalendarView：停在日历的迁移为 ViewMode=1
            _viewMode = data.Settings.ViewMode == 0 && data.Settings.IsCalendarView ? 1 : Math.Max(0, Math.Min(3, data.Settings.ViewMode));
            _isDayPanelCollapsed = data.Settings.PanelCollapsed;
            _priorityFilter = data.Settings.PriorityFilter;
            var today = DateTime.Today;
            _listMonth = new DateTime(today.Year, today.Month, 1); // 月份筛选默认当月
            RefreshNoteRows();
            // 演示切换时 VM 与服务成对重建：新 VM 订阅新服务，旧服务随旧 VM 一起被回收
            if (App.Current.Notes != null) App.Current.Notes.NotesChanged += OnNotesChanged;
        }

        internal string GetCategoryName(Guid? categoryId)
        {
            if (categoryId == null) return "未分类";
            return _data.Categories.FirstOrDefault(c => c.Id == categoryId)?.Name ?? "未分类";
        }

        /// <summary>显示路径：子类 = 父 · 子；其余 = 自身名。</summary>
        internal string GetCategoryDisplay(Guid? categoryId)
        {
            if (categoryId == null) return "未分类";
            var category = _data.Categories.FirstOrDefault(c => c.Id == categoryId);
            if (category == null) return "未分类";
            if (category.ParentId == null) return category.Name;
            var parent = _data.Categories.FirstOrDefault(c => c.Id == category.ParentId);
            return parent == null ? category.Name : $"{parent.Name} · {category.Name}";
        }

        /// <summary>任务变更统一入口：防抖保存 + 刷新视图/计数。</summary>
        internal void OnTaskMutated()
        {
            _data.RequestSaveTasks();
            RefreshView();
        }

        /// <summary>重复任务完成：延后生成下一次（勾选 setter 运行在绑定回调内，同步碰 Tasks 会重入，仿 RefreshView）。
        /// 闭包内复查完成态与成员资格（同帧取消勾选/彻底删除则不生成）；不跳月。</summary>
        internal void OnTaskCompleted(TodoItemViewModel vm)
        {
            Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!vm.Model.IsCompleted || !Tasks.Contains(vm)) return;
                var next = vm.Model.NextOccurrence();
                if (next != null) AddTask(next, jumpMonth: false);
            }));
        }

        /// <summary>日历翻月/回今天：统计范围变化 → 重算徽标与范围提示。</summary>
        internal void OnCalendarMonthChanged() => RefreshView();

        // ---------- 命令 ----------

        private void QuickAdd()
        {
            var title = QuickAddText.Trim();
            if (title.Length == 0) return;
            // 回车时重新解析（防跨午夜缓存过期）；剥空标题回退原文
            var parsed = QuickAddInput.Parse(QuickAddText, DateTime.Now);
            var item = new TodoItem
            {
                Title = parsed.Title.Length > 0 ? parsed.Title : title,
                DueDate = parsed.DueDate,
                StartDate = parsed.StartDate,
                CategoryId = CurrentCategoryFilterId()
            };
            AddTask(item);
            QuickAddText = string.Empty;
            // 当前在"已完成/回收站"筛选时跳回全部，否则新任务不可见；今天态下新任务不属今天则回当前月份
            if (SelectedFilterIndex == 2 || SelectedFilterIndex == 3) SelectedFilterIndex = 0;
            if (_todayScope && !IsTodayRelevant(item)) ExitTodayToCurrentMonth();
        }

        private void NewTask() => NewTaskCore(null);

        /// <summary>日历双击格子/面板新增：预填当天 23:59（"当天截止"语义）。</summary>
        internal void NewTaskOnDate(DateTime date) => NewTaskCore(date.Date + new TimeSpan(23, 59, 0));

        /// <summary>四象限格头新增：预填该象限优先级。</summary>
        internal void NewTaskInQuadrant(TodoPriority priority) => NewTaskCore(null, priority);

        private void NewTaskCore(DateTime? dueDate, TodoPriority? priority = null)
        {
            var item = new TodoItem { CategoryId = CurrentCategoryFilterId(), DueDate = dueDate };
            if (priority.HasValue) item.Priority = priority.Value;
            var dialog = new TaskEditDialog(item, _data.Categories, isNew: true)
            {
                Owner = Application.Current.MainWindow
            };
            if (dialog.ShowDialog() == true && dialog.Result != null)
            {
                var added = dialog.Result;
                AddTask(added);
                if (SelectedFilterIndex == 2 || SelectedFilterIndex == 3) SelectedFilterIndex = 0;
                if (_todayScope && !IsTodayRelevant(added)) ExitTodayToCurrentMonth();
            }
        }

        /// <summary>分段直选：点当前项无操作；回收站视图点日历/四象限先退出回收站；今天态进日历回当前月份。</summary>
        private void SetView(int mode)
        {
            if (mode != 0 && SelectedFilterIndex == 3) SelectedFilterIndex = 0;
            if (mode == 1 && _todayScope) ExitTodayToCurrentMonth();
            if (ViewMode == mode) return;
            ViewMode = mode;
            Calendar.Refresh();
            Quadrant.Refresh();
        }

        private void EditTask(TodoItemViewModel? vm)
        {
            if (vm == null) return;
            var dialog = new TaskEditDialog(vm.Model.Clone(), _data.Categories, isNew: false)
            {
                Owner = Application.Current.MainWindow
            };
            if (dialog.ShowDialog() != true || dialog.Result == null) return;

            var result = dialog.Result;
            var dueChanged = vm.Model.DueDate != result.DueDate;
            var startChanged = vm.Model.StartDate != result.StartDate;
            vm.Model.Title = result.Title;
            vm.Model.Notes = result.Notes;
            vm.Model.NotesRtf = result.NotesRtf;
            vm.Model.Priority = result.Priority;
            vm.Model.CategoryId = result.CategoryId;
            vm.Model.DueDate = result.DueDate;
            vm.Model.StartDate = result.StartDate;
            vm.Model.Recurrence = result.Recurrence;
            // 截止/开始变化后允许重新提醒
            if (dueChanged || startChanged) vm.Model.ReminderSent = false;
            vm.RefreshFromModel();
            OnTaskMutated();
        }

        private void DeleteTask(TodoItemViewModel? vm)
        {
            if (vm == null) return;
            var result = MessageBox.Show(Application.Current.MainWindow,
                $"确定把任务「{vm.Title}」移入回收站吗？", "删除任务",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
            vm.Model.DeletedAt = DateTime.Now;
            vm.RefreshFromModel();
            OnTaskMutated();
        }

        private void RestoreTask(TodoItemViewModel? vm)
        {
            if (vm == null) return;
            vm.Model.DeletedAt = null;
            vm.RefreshFromModel();
            OnTaskMutated();
        }

        private void PurgeTask(TodoItemViewModel? vm)
        {
            if (vm == null) return;
            var result = MessageBox.Show(Application.Current.MainWindow,
                $"彻底删除任务「{vm.Title}」？无法恢复。", "彻底删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;
            _data.Tasks.Remove(vm.Model);
            Tasks.Remove(vm);
            OnTaskMutated();
        }

        private void EmptyTrash()
        {
            var count = TrashCount;
            if (count == 0) return;
            var result = MessageBox.Show(Application.Current.MainWindow,
                $"清空回收站？{count} 个任务将被彻底删除，无法恢复。", "清空回收站",
                MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes) return;
            var deleted = Tasks.Where(t => t.DeletedAt != null).ToList();
            foreach (var vm in deleted)
            {
                _data.Tasks.Remove(vm.Model);
                Tasks.Remove(vm);
            }
            OnTaskMutated();
        }

        private void SetTheme(AppTheme theme)
        {
            if (ThemeService.Current == theme) return;
            ThemeService.Apply(theme);
            _data.Settings.Theme = theme;
            _data.SaveSettings();
            OnPropertyChanged(nameof(IsDarkTheme));
        }

        private void ManageCategories()
        {
            var dialog = new CategoryManageDialog(_data, OnCategoriesChanged)
            {
                Owner = Application.Current.MainWindow
            };
            dialog.ShowDialog();
        }

        private void OnCategoriesChanged()
        {
            RebuildCategoryViews();
            foreach (var task in Tasks) task.RefreshFromModel();
            OnTaskMutated();
        }

        /// <summary>月份选择 dialog → 导出该月归属的已完成任务为 Markdown；已存在时确认覆盖。</summary>
        private void ExportMonth()
        {
            var dialog = new Views.ExportMonthDialog(_data) { Owner = Application.Current.MainWindow };
            if (dialog.ShowDialog() != true) return;
            var monthStart = dialog.SelectedMonth;
            var completed = MonthlyExportService.GetCompletedInMonth(_data.Tasks, monthStart);
            if (completed.Count == 0)
            {
                MessageBox.Show(Application.Current.MainWindow,
                    $"{monthStart.ToString("yyyy年M月")}没有已完成的任务，无需导出。",
                    "导出月度完成", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var markdown = MonthlyExportService.BuildMarkdown(completed, _data.Categories, monthStart);
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Taskly");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"Taskly-{monthStart.ToString("yyyy-MM")}-月度完成.md");
            if (File.Exists(path))
            {
                var overwrite = MessageBox.Show(Application.Current.MainWindow,
                    $"文件已存在：\n{path}\n覆盖吗？", "导出月度完成",
                    MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (overwrite != MessageBoxResult.Yes) return;
            }
            try
            {
                File.WriteAllText(path, markdown, new UTF8Encoding(true));
            }
            catch (IOException)
            {
                // 目标文件可能被编辑器等独占占用：报错而非崩溃
                MessageBox.Show(Application.Current.MainWindow,
                    $"写入失败：\n{path}\n文件可能正被其他程序占用，关闭后重试。",
                    "导出月度完成", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 导出成功直达文件：资源管理器打开所在文件夹并选中新 md（替代原成功弹窗）
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true
            });
        }

        // ---------- 视图 ----------

        private void AddTask(TodoItem item, bool jumpMonth = true)
        {
            _data.Tasks.Add(item);
            Tasks.Add(new TodoItemViewModel(item, this));
            // 按月筛选时新建任务归属在筛选月之外：跳到该月，避免任务“凭空消失”（全部月份态无需跳）；
            // 自动生成的下一次不跳月（jumpMonth=false），完成勾选不拽视图
            if (jumpMonth && _listMonth.HasValue && item.DueDate.HasValue && !item.OccursInMonth(_listMonth.Value))
            {
                _listMonth = new DateTime(item.DueDate.Value.Year, item.DueDate.Value.Month, 1);
                RaiseMonthFilterChanged();
            }
            OnTaskMutated();
        }

        /// <summary>重建便签行（内联分组常显，靠服务事件推送保持新鲜）。</summary>
        internal void RefreshNoteRows()
        {
            NoteRows.Clear();
            var service = App.Current.Notes;
            if (service != null)
                foreach (var note in service.Notes) NoteRows.Add(new NoteRow(note, service));
            OnPropertyChanged(nameof(NoteListEmpty));
            OnPropertyChanged(nameof(NoteCount));
        }

        private void OnNotesChanged() => RefreshNoteRows();

        /// <summary>便签转任务落列表：与 NewTaskCore 相同的筛选回跳规则。</summary>
        internal void AddTaskFromNote(TodoItem item)
        {
            AddTask(item);
            if (SelectedFilterIndex == 2 || SelectedFilterIndex == 3) SelectedFilterIndex = 0;
            if (_todayScope && !IsTodayRelevant(item)) ExitTodayToCurrentMonth();
        }

        private Guid? CurrentCategoryFilterId()
        {
            var category = SelectedCategory;
            if (category == null || category.IsAll || category.IsUncategorized || category.IsParent) return null;
            return category.Id;
        }

        private void OnFilter(object sender, FilterEventArgs e)
            => e.Accepted = MatchesFilters((TodoItemViewModel)e.Item);

        /// <summary>列表与日历共享的可见集过滤。索引 3 = 回收站（仅已删除，忽略其余筛选）。</summary>
        internal bool MatchesFilters(TodoItemViewModel item)
        {
            if (SelectedFilterIndex == 3) return item.DeletedAt != null;
            return MatchesWith(item, SelectedFilterIndex, SelectedCategory, CountScopeMonth, _todayScope);
        }

        /// <summary>统计视图口径：只跟优先级/分类/搜索（状态取「全部」、月份与今天态不参与），统计有自己的时间范围。</summary>
        internal bool MatchesStatsScope(TodoItemViewModel item)
            => MatchesWith(item, 0, SelectedCategory, null, false);

        /// <summary>联动计数核心：状态/分类可替换为「该行」（切换预览），优先级/搜索取当前值，月份为统计范围。
        /// 与可见集同源，保证选中行徽标 = 可见数量。todayOnly=今天态：叠加今天口径、绕过月份。</summary>
        internal bool MatchesWith(TodoItemViewModel t, int statusIndex, CategoryViewModel? category, DateTime? month, bool todayOnly)
        {
            if (t.DeletedAt != null) return false;
            if (statusIndex == 1 && t.IsCompleted) return false;
            if (statusIndex == 2 && !t.IsCompleted) return false;
            if (todayOnly && !IsTodayRelevant(t.Model)) return false;
            if (PriorityFilter > 0 && (int)t.Priority != PriorityFilter - 1) return false;
            if (!InCategoryScope(t, category)) return false;

            var search = SearchText.Trim();
            if (search.Length > 0)
            {
                var match = t.Title.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
                    || (t.Notes != null && t.Notes.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!match) return false;
            }

            // 今天口径绕过月份筛选（可见集与徽标同豁免）
            if (month != null && !todayOnly && !MonthMatches(t, month.Value)) return false;
            return true;
        }

        /// <summary>今天口径（今日账本）：今天到期 / 跨天覆盖今天 / 过期未完成 / 过期但今天完成；
        /// 历史迟完成不入账（与今天无关），无截止日不入。进度卡与列表共用此口径，完全镜像。</summary>
        private static bool IsTodayRelevant(TodoItem t)
            => t.DueDate.HasValue
                && (t.OccursOnDay(DateTime.Today)
                    || (t.DueDate.Value < DateTime.Now
                        && (!t.IsCompleted || (t.CompletedAt.HasValue && t.CompletedAt.Value.Date == DateTime.Today))));

        /// <summary>月份归属：有截止日按日历同口径（跨天事件覆盖月都计）；
        /// 无截止任务不归月——列表/四象限恒显示（待办池），日历格子本就不显示故排除。</summary>
        private bool MonthMatches(TodoItemViewModel t, DateTime month)
        {
            if (!t.Model.DueDate.HasValue) return !IsCalendarView;
            return t.Model.OccursInMonth(month);
        }

        private bool InCategoryScope(TodoItemViewModel t, CategoryViewModel? row)
        {
            if (row == null || row.IsAll) return true;
            if (row.IsUncategorized) return t.Model.CategoryId == null;
            if (row.IsParent)
            {
                // 父 = 自身直挂 + 全部子类
                var id = t.Model.CategoryId;
                return id == row.Id || (id.HasValue && ChildIds(row.Id!.Value).Contains(id.Value));
            }
            return t.Model.CategoryId == row.Id;
        }

        /// <summary>延后刷新，避免在绑定回调/勾选 setter 中同步 Refresh 造成重入。</summary>
        private void RefreshView()
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;
            dispatcher.BeginInvoke(new Action(() =>
            {
                TasksView.Refresh();
                Calendar?.Refresh();
                Quadrant?.Refresh();
                Stats?.Refresh();
                UpdateCategoryCounts();
                RefreshTodayProgress();
                OnPropertyChanged(nameof(AllCount));
                OnPropertyChanged(nameof(ActiveCount));
                OnPropertyChanged(nameof(CompletedCount));
                OnPropertyChanged(nameof(TrashCount));
                OnPropertyChanged(nameof(CountScopeText));
                OnPropertyChanged(nameof(IsEmptyView));
                OnPropertyChanged(nameof(IsStatusFiltered));
                OnPropertyChanged(nameof(IsPriorityFiltered));
                OnPropertyChanged(nameof(IsCategoryFiltered));
                OnPropertyChanged(nameof(HasActiveFilters));
                OnPropertyChanged(nameof(StatusGroupLabel));
                OnPropertyChanged(nameof(PriorityGroupLabel));
                OnPropertyChanged(nameof(CategoryGroupLabel));
                OnPropertyChanged(nameof(StatusChipText));
                OnPropertyChanged(nameof(PriorityChipText));
                OnPropertyChanged(nameof(CategoryChipText));
            }));
        }

        private void RebuildCategoryViews()
        {
            var previous = SelectedCategory;
            CategoryViews.Clear();
            CategoryViews.Add(new CategoryViewModel(null, "全部任务", isAll: true));
            var tops = _data.Categories.Where(c => c.ParentId == null).OrderBy(c => c.SortOrder).ToList();
            for (var i = 0; i < tops.Count; i++)
            {
                var parent = tops[i];
                var brush = CategoryPalette.ForTopIndex(i);
                var children = _data.Categories.Where(c => c.ParentId == parent.Id).OrderBy(c => c.SortOrder).ToList();
                var collapsed = _data.Settings.CollapsedCategoryIds.Contains(parent.Id);
                CategoryViews.Add(new CategoryViewModel(parent.Id, parent.Name,
                    isParent: children.Count > 0, isCollapsed: collapsed, groupBrush: brush));
                if (!collapsed)
                    foreach (var child in children)
                        CategoryViews.Add(new CategoryViewModel(child.Id, child.Name, isChild: true, groupBrush: brush));
            }
            CategoryViews.Add(new CategoryViewModel(null, "未分类", isUncategorized: true,
                groupBrush: CategoryPalette.UncategorizedBrush));

            CategoryViewModel? target = null;
            if (previous == null || previous.IsAll) target = CategoryViews[0];
            else if (previous.IsUncategorized) target = CategoryViews[CategoryViews.Count - 1];
            else
            {
                target = CategoryViews.FirstOrDefault(c => c.Id == previous.Id);
                // 选中的子类被折叠隐藏时，退选其父行
                if (target == null && previous.Id.HasValue)
                {
                    var parentId = _data.Categories.FirstOrDefault(c => c.Id == previous.Id)?.ParentId;
                    if (parentId.HasValue) target = CategoryViews.FirstOrDefault(c => c.Id == parentId);
                }
                target ??= CategoryViews[0];
            }
            SelectedCategory = target;
            UpdateCategoryCounts();
        }

        private List<Guid> ChildIds(Guid parentId)
            => _data.Categories.Where(c => c.ParentId == parentId).Select(c => c.Id).ToList();

        private void ToggleCollapse(CategoryViewModel? vm)
        {
            if (vm == null || !vm.IsParent || !vm.Id.HasValue) return;
            var list = _data.Settings.CollapsedCategoryIds;
            if (list.Contains(vm.Id.Value)) list.Remove(vm.Id.Value);
            else list.Add(vm.Id.Value);
            _data.SaveSettings();
            RebuildCategoryViews();
        }

        /// <summary>分类徽标 = 切换预览：分类换成该行，状态/优先级/搜索/月份保持。
        /// 回收站视图例外：回收站列表忽略筛选，分类徽标显示该分类的回收站条数作参考。</summary>
        private void UpdateCategoryCounts()
        {
            var month = CountScopeMonth;
            var trashView = SelectedFilterIndex == 3;
            foreach (var view in CategoryViews)
            {
                view.Count = trashView
                    ? Tasks.Count(t => t.DeletedAt != null && InCategoryScope(t, view))
                    : Tasks.Count(t => MatchesWith(t, SelectedFilterIndex, view, month, _todayScope));
            }
        }

        /// <summary>完成沉底 → 优先级（高在前）→ 截止日期升序（无截止排最后）→ 创建时间降序。</summary>
        private sealed class TodoComparer : IComparer
        {
            public int Compare(object? x, object? y)
            {
                var a = (TodoItemViewModel)x!;
                var b = (TodoItemViewModel)y!;

                // 回收站内按删除时间倒序
                if (a.DeletedAt != null && b.DeletedAt != null)
                    return b.DeletedAt.Value.CompareTo(a.DeletedAt.Value);

                var result = a.IsCompleted.CompareTo(b.IsCompleted);
                if (result != 0) return result;

                result = a.Priority.CompareTo(b.Priority);
                if (result != 0) return result;

                result = (a.DueDate ?? DateTime.MaxValue).CompareTo(b.DueDate ?? DateTime.MaxValue);
                if (result != 0) return result;

                return b.Model.CreatedAt.CompareTo(a.Model.CreatedAt);
            }
        }
    }
}
