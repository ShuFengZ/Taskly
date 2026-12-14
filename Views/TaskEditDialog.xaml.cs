using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Taskly.Models;
using Taskly.Services;

namespace Taskly.Views
{
    /// <summary>任务编辑对话框：克隆-回填模式，点保存才产出 Result，取消不改原数据。</summary>
    public partial class TaskEditDialog : Window
    {
        private readonly TodoItem _task;
        private readonly bool _offerDeleteNote;

        public TodoItem? Result { get; private set; }
        /// <summary>便签转任务路径：是否勾选「同时删除便签」；取消恒 false。</summary>
        public bool DeleteNoteRequested { get; private set; }

        public TaskEditDialog(TodoItem task, IReadOnlyList<Category> categories, bool isNew, bool offerDeleteNote = false)
        {
            InitializeComponent();
            _task = task;
            _offerDeleteNote = offerDeleteNote;
            if (offerDeleteNote) DeleteNoteCheck.Visibility = Visibility.Visible;
            Title = isNew ? "新建任务" : "编辑任务";

            TitleBox.Text = task.Title;
            // 身份供回归定位；RTF 优先加载，纯文本老备注按行建段落
            AutomationProperties.SetAutomationId(NotesEditor.Box, "TaskNotesBox");
            AutomationProperties.SetName(NotesEditor.Box, "任务备注");
            NotesEditor.Load(task.NotesRtf, task.Notes);

            PriorityBox.ItemsSource = new[] { "高", "中", "低", "无" };
            PriorityBox.SelectedIndex = (int)task.Priority;

            RecurrenceBox.ItemsSource = new[] { "不重复", "每天", "每周", "每月", "工作日" };
            RecurrenceBox.SelectedIndex = Math.Max(0, (int)task.Recurrence);

            // 完成时间只读徽章卡：取消勾选会清空 CompletedAt，下次开窗自然隐藏
            if (task.IsCompleted && task.CompletedAt.HasValue)
            {
                var at = task.CompletedAt.Value;
                CompletedAtTimeRun.Text = FriendlyCompletedTime(at);
                var days = (DateTime.Today - at.Date).Days;
                CompletedAtAgoRun.Text = days >= 2 ? $" · {days} 天前" : string.Empty;
                CompletedAtCard.ToolTip = "完成于 " + at.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                CompletedAtCard.Visibility = Visibility.Visible;
            }

            // 可挂分类 = 无子分类者 + 叶子；有子分类的一级插入不可选分组标题行；按一级配色防误选（与侧栏色点共用调色板）
            var options = new List<CategoryOption>
            {
                new CategoryOption { Id = null, Name = "未分类", GroupBrush = CategoryPalette.UncategorizedBrush }
            };
            var tops = categories.Where(c => c.ParentId == null).OrderBy(c => c.SortOrder).ToList();
            for (var i = 0; i < tops.Count; i++)
            {
                var top = tops[i];
                var brush = CategoryPalette.ForTopIndex(i);
                var children = categories.Where(c => c.ParentId == top.Id).OrderBy(c => c.SortOrder).ToList();
                if (children.Count == 0)
                {
                    options.Add(new CategoryOption { Id = top.Id, Name = top.Name, GroupBrush = brush });
                }
                else
                {
                    options.Add(new CategoryOption { Name = top.Name, IsHeader = true, GroupBrush = brush });
                    foreach (var child in children)
                        options.Add(new CategoryOption
                        {
                            Id = child.Id,
                            Name = $"{top.Name} · {child.Name}",
                            IsChild = true,
                            GroupBrush = brush
                        });
                }
            }
            // 历史任务挂在已变成分组的分类上时保留该选项，避免编辑时静默改分类
            if (task.CategoryId.HasValue && !options.Any(o => o.Id == task.CategoryId))
            {
                var current = categories.FirstOrDefault(c => c.Id == task.CategoryId);
                if (current != null)
                {
                    var parent = current.ParentId == null ? null : categories.FirstOrDefault(c => c.Id == current.ParentId);
                    var idx = parent == null ? -1 : tops.IndexOf(parent);
                    options.Add(new CategoryOption
                    {
                        Id = current.Id,
                        Name = parent == null ? current.Name : $"{parent.Name} · {current.Name}",
                        GroupBrush = idx >= 0 ? CategoryPalette.ForTopIndex(idx) : CategoryPalette.UncategorizedBrush
                    });
                }
            }
            CategoryBox.ItemsSource = options;
            CategoryBox.SelectedItem = options.FirstOrDefault(o => o.Id == task.CategoryId && !o.IsHeader) ?? options[0];

            if (task.DueDate.HasValue)
            {
                DueDatePicker.SelectedDate = task.DueDate.Value.Date;
                // 23:59 视为"当天截止"，不显示时间
                if (!(task.DueDate.Value.Hour == 23 && task.DueDate.Value.Minute == 59))
                    DueTimeBox.Text = task.DueDate.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
            }
            if (task.StartDate.HasValue)
            {
                StartDatePicker.SelectedDate = task.StartDate.Value.Date;
                // 00:00 视为"当天开始"，不显示时间
                if (!(task.StartDate.Value.Hour == 0 && task.StartDate.Value.Minute == 0))
                    StartTimeBox.Text = task.StartDate.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
            }

            TitleBox.Focus();
            Loaded += (s, e) =>
            {
                Services.ThemeService.ApplyTitleBar(this);
                StyleCalendar();
            };

            // Popup 内的控件拿不到模板里的 DynamicResource 样式，code-behind 按主题直接赋值最可靠
            if (Services.ThemeService.Current == AppTheme.Dark)
            {
                PriorityBox.ItemContainerStyle = (Style)FindResource("ComboBoxItemDarkStyle");
                CategoryBox.ItemContainerStyle = (Style)FindResource("ComboBoxItemDarkStyle");
                RecurrenceBox.ItemContainerStyle = (Style)FindResource("ComboBoxItemDarkStyle");
            }
            DueDatePicker.CalendarOpened += (s, e) => Dispatcher.BeginInvoke(new Action(() => StylePopupCalendar(DueDatePicker)));
            StartDatePicker.CalendarOpened += (s, e) => Dispatcher.BeginInvoke(new Action(() => StylePopupCalendar(StartDatePicker)));
        }

        /// <summary>完成时间友好格式：今天/昨天 + HH:mm；其余 M/d HH:mm，跨年补年份（与列表日期友好文本同语言）。</summary>
        private static string FriendlyCompletedTime(DateTime t)
        {
            var today = DateTime.Today;
            var day = t.Date;
            string datePart;
            if (day == today) datePart = "今天";
            else if (day == today.AddDays(-1)) datePart = "昨天";
            else if (day.Year != today.Year) datePart = t.ToString("yyyy/M/d", CultureInfo.InvariantCulture);
            else datePart = t.ToString("M/d", CultureInfo.InvariantCulture);
            return datePart + " " + t.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        /// <summary>Popup 的子内容在独立视觉树（单独 HWND）中，视觉树遍历和 DynamicResource 都跨不过去，
        /// 只能通过 PART_Popup.Child 拿到 Calendar 实例直接赋样式。</summary>
        private void StylePopupCalendar(DatePicker picker)
        {
            var popup = picker.Template.FindName("PART_Popup", picker)
                as System.Windows.Controls.Primitives.Popup;
            var calendar = popup?.Child as System.Windows.Controls.Calendar;
            if (calendar == null) return;
            ApplyCalendarStyles(calendar);
        }

        /// <summary>深色用自定义模板；浅色交还系统默认样式。</summary>
        private void ApplyCalendarStyles(System.Windows.Controls.Calendar calendar)
        {
            if (Services.ThemeService.Current == AppTheme.Dark)
            {
                calendar.Style = (Style)FindResource("CalendarDarkStyle");
                calendar.CalendarItemStyle = (Style)FindResource("CalendarItemDarkStyle");
                calendar.CalendarDayButtonStyle = (Style)FindResource("CalendarDayButtonDarkStyle");
            }
            else
            {
                calendar.Style = null;
                calendar.CalendarItemStyle = null;
                calendar.CalendarDayButtonStyle = null;
            }
        }

        private void StyleCalendar()
        {
            foreach (var picker in new[] { DueDatePicker, StartDatePicker })
            {
                picker.ApplyTemplate();
                var calendar = picker.Template.FindName("PART_Calendar", picker)
                    as System.Windows.Controls.Calendar;
                if (calendar != null) ApplyCalendarStyles(calendar);
            }
        }

        private void OnClearStartClick(object sender, RoutedEventArgs e)
        {
            StartDatePicker.SelectedDate = null;
            StartTimeBox.Text = string.Empty;
        }

        private void OnClearDueClick(object sender, RoutedEventArgs e)
        {
            DueDatePicker.SelectedDate = null;
            DueTimeBox.Text = string.Empty;
        }

        private void OnSaveClick(object sender, RoutedEventArgs e)
        {
            var title = TitleBox.Text.Trim();
            if (title.Length == 0)
            {
                ShowError("请输入任务标题");
                return;
            }

            DateTime? due = null;
            if (DueDatePicker.SelectedDate.HasValue)
            {
                var time = new TimeSpan(23, 59, 0);
                var timeText = DueTimeBox.Text.Trim();
                if (timeText.Length > 0 && !Services.TimeInput.TryParse(timeText, out time))
                {
                    ShowError("时间无法识别，支持 09:30、9:30、9点30、0930 等写法");
                    return;
                }
                due = DueDatePicker.SelectedDate.Value.Date + time;
            }

            // 重复规则需要锚点日期才能推算下一次
            if (RecurrenceBox.SelectedIndex > 0 && !due.HasValue)
            {
                ShowError("重复任务需要设置截止日期");
                return;
            }

            DateTime? start = null;
            if (StartDatePicker.SelectedDate.HasValue)
            {
                var startTime = TimeSpan.Zero; // 留空 = 00:00 当天开始
                var startText = StartTimeBox.Text.Trim();
                if (startText.Length > 0 && !Services.TimeInput.TryParse(startText, out startTime))
                {
                    ShowError("开始时间无法识别，支持 09:30、9:30、9点30、0930 等写法");
                    return;
                }
                start = StartDatePicker.SelectedDate.Value.Date + startTime;
                if (!due.HasValue)
                {
                    ShowError("填了开始时间就需要填截止日期（结束时间）");
                    return;
                }
                if (start > due)
                {
                    ShowError("开始时间不能晚于截止时间");
                    return;
                }
            }

            _task.Title = title;
            var notes = NotesEditor.PlainText;
            _task.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
            // 仅带格式才落 RTF：纯文本备注 NotesRtf 保持 null，新旧 exe 互操作干净
            _task.NotesRtf = _task.Notes != null && NotesEditor.HasFormatting ? NotesEditor.Rtf : null;
            _task.Priority = (TodoPriority)PriorityBox.SelectedIndex;
            _task.CategoryId = (CategoryBox.SelectedItem as CategoryOption)?.Id;
            _task.DueDate = due;
            _task.StartDate = start;
            _task.Recurrence = (TodoRecurrence)Math.Max(0, RecurrenceBox.SelectedIndex);

            Result = _task;
            DeleteNoteRequested = _offerDeleteNote && DeleteNoteCheck.IsChecked == true;
            DialogResult = true;
        }

        private void ShowError(string message)
        {
            ErrorText.Text = message;
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
