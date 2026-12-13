using System;
using System.Linq;
using System.Windows.Threading;
using Taskly.Models;

namespace Taskly.Services
{
    /// <summary>到期提醒：首跳 5 秒（启动时过期任务尽快提示），之后每 30 秒轮询，聚合成一条气泡。</summary>
    public sealed class ReminderService
    {
        private readonly DataStore _data;
        private readonly TrayService _tray;
        private readonly DispatcherTimer _timer;
        private bool _firstTick = true;
        private DateTime _lastDay = DateTime.Today;

        /// <summary>跨午夜事件：今天口径/徽标等日期敏感统计需重算（轮询顺带检测，不另起定时器）。</summary>
        public event Action? DayChanged;

        public ReminderService(DataStore data, TrayService tray)
        {
            _data = data;
            _tray = tray;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _timer.Tick += OnTick;
        }

        public void Start() => _timer.Start();

        public void Stop() => _timer.Stop();

        private void OnTick(object? sender, EventArgs e)
        {
            if (_firstTick)
            {
                _firstTick = false;
                _timer.Interval = TimeSpan.FromSeconds(30);
            }

            var now = DateTime.Now;
            if (now.Date != _lastDay)
            {
                _lastDay = now.Date;
                DayChanged?.Invoke();
            }
            var due = _data.Tasks
                .Where(t => !t.IsCompleted && t.DeletedAt == null && t.ReminderAt().HasValue && t.ReminderAt()!.Value <= now && !t.ReminderSent)
                .ToList();
            if (due.Count == 0) return;

            foreach (var task in due) task.ReminderSent = true;
            _data.SaveTasks(); // 提醒低频，立即落盘，避免崩溃后重复提醒

            var text = due.Count == 1
                ? Describe(due[0], now)
                : $"「{due[0].Title}」等 {due.Count} 个任务到期/即将开始";
            _tray.ShowBalloon("Taskly 到期提醒", text);
        }

        private static string Describe(TodoItem task, DateTime now)
        {
            if (task.StartDate.HasValue)
            {
                var minutes = (int)Math.Ceiling((task.StartDate.Value - now).TotalMinutes);
                return minutes > 0 ? $"「{task.Title}」{minutes} 分钟后开始" : $"「{task.Title}」已开始";
            }
            return $"任务「{task.Title}」已到期";
        }
    }
}
