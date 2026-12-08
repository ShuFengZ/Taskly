using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Taskly.Models;
using Taskly.Services;

namespace Taskly.Views
{
    /// <summary>分类管理：两级树感列表 + 行内操作（＋子/↑/↓/改名/删除）+ 双击就地改名。
    /// 有子分类的一级 = 分组（不可直接挂任务）；无子分类者可挂任务。</summary>
    public partial class CategoryManageDialog : Window
    {
        private readonly DataStore _data;
        private readonly Action _onChanged;

        public CategoryManageDialog(DataStore data, Action onChanged)
        {
            InitializeComponent();
            _data = data;
            _onChanged = onChanged;
            RefreshList();
            Loaded += (s, e) => Services.ThemeService.ApplyTitleBar(this);
        }

        private sealed class Row : INotifyPropertyChanged
        {
            private bool _isEditing;
            private string _editName = string.Empty;

            public Category Cat { get; set; } = null!;
            public bool IsChild { get; set; }
            public bool HasChildren { get; set; }
            public int ChildCount { get; set; }
            public bool CanMoveUp { get; set; }
            public bool CanMoveDown { get; set; }
            public string Name => Cat.Name;
            public string Prefix => IsChild ? "└ " : string.Empty;

            public bool IsEditing
            {
                get => _isEditing;
                set { _isEditing = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsNotEditing)); }
            }

            public bool IsNotEditing => !_isEditing;

            public string EditName
            {
                get => _editName;
                set { _editName = value; OnPropertyChanged(); }
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            private void OnPropertyChanged([CallerMemberName] string? name = null)
                => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private void RefreshList()
        {
            var selectedId = (CategoryList.SelectedItem as Row)?.Cat.Id;
            var rows = new List<Row>();
            foreach (var top in _data.Categories.Where(c => c.ParentId == null).OrderBy(c => c.SortOrder))
            {
                var children = _data.Categories.Where(c => c.ParentId == top.Id).OrderBy(c => c.SortOrder).ToList();
                var topRow = new Row { Cat = top, HasChildren = children.Count > 0, ChildCount = children.Count };
                rows.Add(topRow);
                for (var i = 0; i < children.Count; i++)
                {
                    rows.Add(new Row
                    {
                        Cat = children[i],
                        IsChild = true,
                        CanMoveUp = i > 0,
                        CanMoveDown = i < children.Count - 1
                    });
                }
            }
            // 一级行的移动能力按一级兄弟算
            var tops = rows.Where(r => !r.IsChild).ToList();
            for (var i = 0; i < tops.Count; i++)
            {
                tops[i].CanMoveUp = i > 0;
                tops[i].CanMoveDown = i < tops.Count - 1;
            }
            CategoryList.ItemsSource = rows;
            if (selectedId.HasValue)
                CategoryList.SelectedItem = rows.FirstOrDefault(r => r.Cat.Id == selectedId.Value);
        }

        private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 选中态仅用于高亮与行内按钮浮现；操作均作用于按钮所在行
        }

        private static Row? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as Row;

        // ---------- 添加 ----------

        private void OnAddTopClick(object sender, RoutedEventArgs e)
        {
            var name = UniqueName("新分类", null);
            var maxOrder = _data.Categories.Where(c => c.ParentId == null).Select(c => (int?)c.SortOrder).Max() ?? -1;
            var category = new Category { Name = name, SortOrder = maxOrder + 1 };
            _data.Categories.Add(category);
            _data.SaveCategories();
            RefreshList();
            _onChanged();
            BeginEdit(category.Id);
        }

        private void OnRowAddChild(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender);
            if (row == null || row.IsChild) return;
            var name = UniqueName("新子类", row.Cat.Id);
            var maxOrder = _data.Categories.Where(c => c.ParentId == row.Cat.Id).Select(c => (int?)c.SortOrder).Max() ?? -1;
            var child = new Category { Name = name, ParentId = row.Cat.Id, SortOrder = maxOrder + 1 };
            _data.Categories.Add(child);
            _data.SaveCategories();
            RefreshList();
            _onChanged();
            BeginEdit(child.Id);
        }

        private string UniqueName(string baseName, Guid? parentId)
        {
            var siblings = _data.Categories.Where(c => c.ParentId == parentId).Select(c => c.Name).ToList();
            if (!siblings.Contains(baseName)) return baseName;
            for (var i = 2; ; i++)
            {
                var candidate = $"{baseName} {i}";
                if (!siblings.Contains(candidate)) return candidate;
            }
        }

        // ---------- 就地改名 ----------

        private void BeginEdit(Guid categoryId)
        {
            var row = (CategoryList.ItemsSource as IEnumerable<Row>)?.FirstOrDefault(r => r.Cat.Id == categoryId);
            if (row == null) return;
            row.EditName = row.Cat.Name;
            row.IsEditing = true;
        }

        private void OnNameDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            var row = RowOf(sender);
            if (row == null) return;
            row.EditName = row.Cat.Name;
            row.IsEditing = true;
        }

        private void OnRowRename(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender);
            if (row == null) return;
            row.EditName = row.Cat.Name;
            row.IsEditing = true;
        }

        private void OnEditBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (e.NewValue is bool visible && visible && sender is TextBox box)
            {
                box.Focus();
                box.SelectAll();
            }
        }

        private void OnEditKeyDown(object sender, KeyEventArgs e)
        {
            var row = RowOf(sender);
            if (row == null) return;
            if (e.Key == Key.Enter) { CommitEdit(row); e.Handled = true; }
            else if (e.Key == Key.Escape) { row.IsEditing = false; e.Handled = true; }
        }

        private void OnEditLostFocus(object sender, RoutedEventArgs e)
        {
            var row = RowOf(sender);
            if (row != null && row.IsEditing) CommitEdit(row);
        }

        private void CommitEdit(Row row)
        {
            var name = row.EditName.Trim();
            row.IsEditing = false;
            if (!ValidateName(name, row.Cat.Id, row.Cat.ParentId)) return;
            if (name == row.Cat.Name) return;
            row.Cat.Name = name;
            _data.SaveCategories();
            _onChanged();
            // 延后重建，避免吞掉正在进行的鼠标点击
            Dispatcher.BeginInvoke(new Action(RefreshList));
        }

        // ---------- 移动 / 删除 ----------

        private void OnRowMoveUp(object sender, RoutedEventArgs e) => MoveRow(RowOf(sender), -1);

        private void OnRowMoveDown(object sender, RoutedEventArgs e) => MoveRow(RowOf(sender), 1);

        private void MoveRow(Row? row, int delta)
        {
            var selected = row?.Cat;
            if (selected == null) return;
            var siblings = _data.Categories.Where(c => c.ParentId == selected.ParentId).OrderBy(c => c.SortOrder).ToList();
            var i = siblings.IndexOf(selected);
            var j = i + delta;
            if (i < 0 || j < 0 || j >= siblings.Count) return;
            siblings.RemoveAt(i);
            siblings.Insert(j, selected);
            for (var k = 0; k < siblings.Count; k++) siblings[k].SortOrder = k;
            _data.SaveCategories();
            RefreshList();
            _onChanged();
        }

        private void OnRowDelete(object sender, RoutedEventArgs e)
        {
            var category = RowOf(sender)?.Cat;
            if (category == null) return;

            var children = _data.Categories.Where(c => c.ParentId == category.Id).ToList();
            var ids = children.Select(c => c.Id).Concat(new[] { category.Id }).ToList();
            var affected = _data.Tasks.Count(t => t.CategoryId.HasValue && ids.Contains(t.CategoryId.Value));
            var message = children.Count > 0
                ? $"「{category.Name}」下有 {children.Count} 个子类，将一并删除；{affected} 个任务变为未分类。确定吗？"
                : affected > 0
                    ? $"该分类下有 {affected} 个任务，删除后变为未分类。确定删除「{category.Name}」吗？"
                    : $"确定删除分类「{category.Name}」吗？";
            if (MessageBox.Show(this, message, "删除分类",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            foreach (var task in _data.Tasks.Where(t => t.CategoryId.HasValue && ids.Contains(t.CategoryId.Value)).ToList())
                task.CategoryId = null;
            foreach (var child in children) _data.Categories.Remove(child);
            _data.Categories.Remove(category);
            _data.SaveCategories();
            _data.SaveTasks();
            RefreshList();
            _onChanged();
        }

        private bool ValidateName(string name, Guid? excludeId, Guid? parentId)
        {
            if (name.Length == 0) { Warn("分类名称不能为空"); return false; }
            if (_data.Categories.Any(c => c.ParentId == parentId && c.Id != excludeId && c.Name == name))
            {
                Warn("同级下已存在同名分类");
                return false;
            }
            return true;
        }

        private void Warn(string message)
            => MessageBox.Show(this, message, "管理分类", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
