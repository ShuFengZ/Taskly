using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Taskly.Models;

namespace Taskly.Services
{
    /// <summary>一键导出上个自然月已完成的任务：Markdown，两级分组（## 一级 / ### 二级）。</summary>
    public static class MonthlyExportService
    {
        public static DateTime GetPreviousMonthStart(DateTime now)
            => new DateTime(now.Year, now.Month, 1).AddMonths(-1);

        /// <summary>归属指定自然月的已完成任务，按完成时间升序。
        /// 归月口径：有截止日期的按截止月，无截止日期的按完成月；每条任务只进一份月报。</summary>
        public static List<TodoItem> GetCompletedInMonth(IReadOnlyList<TodoItem> tasks, DateTime monthStart)
        {
            var monthEnd = monthStart.AddMonths(1);
            return tasks
                .Where(t => t.IsCompleted && t.DeletedAt == null && t.CompletedAt.HasValue
                    && BelongMonth(t) >= monthStart && BelongMonth(t) < monthEnd)
                .OrderBy(t => t.CompletedAt!.Value)
                .ToList();
        }

        private static DateTime BelongMonth(TodoItem task)
        {
            var basis = task.DueDate ?? task.CompletedAt!.Value;
            return new DateTime(basis.Year, basis.Month, 1);
        }

        public static string BuildMarkdown(IReadOnlyList<TodoItem> completed,
            IReadOnlyList<Category> categories, DateTime monthStart)
        {
            var sections = BuildSections(completed, categories);
            var sb = new StringBuilder();

            sb.AppendLine($"# {monthStart.ToString("yyyy年M月", CultureInfo.InvariantCulture)} 已完成任务");
            sb.AppendLine();

            var stats = string.Join(" / ", sections.Select(s => $"{s.Name} {s.Total}"));
            var highCount = completed.Count(t => t.Priority == TodoPriority.High);
            sb.AppendLine($"共 {completed.Count} 项（{stats}；高优先级 {highCount} 项）");
            sb.AppendLine();

            foreach (var section in sections)
            {
                sb.AppendLine($"## {section.Name}（{section.Total} 项）");
                sb.AppendLine();
                foreach (var task in section.Direct) AppendTask(sb, task);
                if (section.Children.Count > 0) sb.AppendLine();
                foreach (var child in section.Children)
                {
                    sb.AppendLine($"### {child.Name}（{child.Items.Count} 项）");
                    sb.AppendLine();
                    foreach (var task in child.Items) AppendTask(sb, task);
                    sb.AppendLine();
                }
            }

            return sb.ToString();
        }

        private static void AppendTask(StringBuilder sb, TodoItem task)
        {
            var date = task.CompletedAt!.Value.ToString("MM-dd", CultureInfo.InvariantCulture);
            var period = task.StartDate.HasValue && task.DueDate.HasValue
                ? $"，{task.StartDate.Value.ToString("M/d HH:mm", CultureInfo.InvariantCulture)}→{task.DueDate.Value.ToString("M/d HH:mm", CultureInfo.InvariantCulture)}"
                : string.Empty;
            sb.AppendLine($"- [{date}] {task.Title}（{PriorityText(task.Priority)}优先级{period}）");
            if (!string.IsNullOrWhiteSpace(task.Notes))
            {
                // 缩进两格作为列表项的续行，多行备注逐行附在条目下
                foreach (var line in task.Notes!.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    sb.AppendLine($"  {line.Trim()}");
            }
        }

        private static string PriorityText(TodoPriority priority)
        {
            switch (priority)
            {
                case TodoPriority.High: return "高";
                case TodoPriority.Low: return "低";
                default: return "中";
            }
        }

        private sealed class ChildGroup
        {
            public string Name { get; set; } = string.Empty;
            public List<TodoItem> Items { get; } = new List<TodoItem>();
        }

        private sealed class Section
        {
            public string Name { get; set; } = string.Empty;
            public List<TodoItem> Direct { get; } = new List<TodoItem>();
            public List<ChildGroup> Children { get; } = new List<ChildGroup>();
            public int Total => Direct.Count + Children.Sum(c => c.Items.Count);
        }

        private static List<Section> BuildSections(IReadOnlyList<TodoItem> items, IReadOnlyList<Category> categories)
        {
            var sections = new List<Section>();
            foreach (var top in categories.Where(c => c.ParentId == null).OrderBy(c => c.SortOrder))
            {
                var section = new Section { Name = top.Name };
                section.Direct.AddRange(items.Where(t => t.CategoryId == top.Id));
                foreach (var child in categories.Where(c => c.ParentId == top.Id).OrderBy(c => c.SortOrder))
                {
                    var childItems = items.Where(t => t.CategoryId == child.Id).ToList();
                    if (childItems.Count > 0)
                    {
                        var group = new ChildGroup { Name = child.Name };
                        group.Items.AddRange(childItems);
                        section.Children.Add(group);
                    }
                }
                if (section.Total > 0) sections.Add(section);
            }
            var uncategorized = items.Where(t => t.CategoryId == null).ToList();
            if (uncategorized.Count > 0)
            {
                var section = new Section { Name = "未分类" };
                section.Direct.AddRange(uncategorized);
                sections.Add(section);
            }
            return sections;
        }
    }
}
