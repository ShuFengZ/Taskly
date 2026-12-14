using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Taskly.Models;

namespace Taskly.ViewModels
{
    /// <summary>四象限视图状态机：按优先级 高/中/低/无 四格分组。
    /// 格内复用 MainViewModel.Tasks 的同一批实例（勾选/编辑全视图免费同步），
    /// 可见集走 MainViewModel.MatchesFilters 同一口径，与侧栏筛选联动。</summary>
    public sealed class QuadrantViewModel : ViewModelBase
    {
        private readonly MainViewModel _owner;

        public ObservableCollection<TodoItemViewModel> HighTasks { get; } = new ObservableCollection<TodoItemViewModel>();
        public ObservableCollection<TodoItemViewModel> MediumTasks { get; } = new ObservableCollection<TodoItemViewModel>();
        public ObservableCollection<TodoItemViewModel> LowTasks { get; } = new ObservableCollection<TodoItemViewModel>();
        public ObservableCollection<TodoItemViewModel> NoneTasks { get; } = new ObservableCollection<TodoItemViewModel>();

        public int HighCount => HighTasks.Count;
        public int MediumCount => MediumTasks.Count;
        public int LowCount => LowTasks.Count;
        public int NoneCount => NoneTasks.Count;
        public bool IsEmptyTotal => HighTasks.Count + MediumTasks.Count + LowTasks.Count + NoneTasks.Count == 0;
        /// <summary>行空标志：两象限皆空 → 该行压成格头横条（空行自动压扁，回收半页浪费）。</summary>
        public bool Row0Empty => HighTasks.Count == 0 && MediumTasks.Count == 0;
        public bool Row1Empty => LowTasks.Count == 0 && NoneTasks.Count == 0;

        public ICommand NewTaskInQuadrantCommand { get; }

        public QuadrantViewModel(MainViewModel owner)
        {
            _owner = owner;
            NewTaskInQuadrantCommand = new RelayCommand(
                p => { if (p is TodoPriority priority) _owner.NewTaskInQuadrant(priority); },
                p => p is TodoPriority);
            Refresh();
        }

        /// <summary>唯一外部刷新入口：RefreshView 延后闭包 / 切视图调用。</summary>
        internal void Refresh()
        {
            var visible = _owner.Tasks.Where(t => _owner.MatchesFilters(t)).ToList();
            Replace(HighTasks, Sort(visible.Where(t => t.Priority == TodoPriority.High)));
            Replace(MediumTasks, Sort(visible.Where(t => t.Priority == TodoPriority.Medium)));
            Replace(LowTasks, Sort(visible.Where(t => t.Priority == TodoPriority.Low)));
            Replace(NoneTasks, Sort(visible.Where(t => t.Priority == TodoPriority.None)));
            OnPropertyChanged(nameof(HighCount));
            OnPropertyChanged(nameof(MediumCount));
            OnPropertyChanged(nameof(LowCount));
            OnPropertyChanged(nameof(NoneCount));
            OnPropertyChanged(nameof(IsEmptyTotal));
            OnPropertyChanged(nameof(Row0Empty));
            OnPropertyChanged(nameof(Row1Empty));
        }

        /// <summary>组内排序：完成沉底 → 截止升序（无截止最后）→ 创建时间降序（比列表少优先级维）。</summary>
        private static List<TodoItemViewModel> Sort(IEnumerable<TodoItemViewModel> source)
            => source.OrderBy(t => t.IsCompleted)
                .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
                .ThenByDescending(t => t.Model.CreatedAt)
                .ToList();

        /// <summary>序列相同则不动集合：纯勾选时格内容器不重建，焦点/滚动不丢。</summary>
        private static void Replace(ObservableCollection<TodoItemViewModel> target, List<TodoItemViewModel> source)
        {
            if (SameSequence(target, source)) return;
            target.Clear();
            foreach (var task in source) target.Add(task);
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
