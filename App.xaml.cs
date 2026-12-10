using System.ComponentModel;
using System.Windows;
using Taskly.Services;
using Taskly.ViewModels;

namespace Taskly
{
    public partial class App : Application
    {
        public static new App Current => (App)Application.Current;

        /// <summary>托盘菜单「退出」置位；主窗口 Closing 据此放行。</summary>
        public bool IsExiting { get; private set; }

        private DataStore? _data;
        private TrayService? _tray;
        private ReminderService? _reminder;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            _data = new DataStore();
            _data.Load();
            ThemeService.Apply(_data.Settings.Theme);

            _tray = new TrayService(ShowMainWindow, RequestExit, OpenDataFolder);
            _tray.Initialize();

            var window = new MainWindow
            {
                DataContext = new MainViewModel(_data),
                Icon = _tray.CreateWindowIcon()
            };
            MainWindow = window;
            window.Show();

            _reminder = new ReminderService(_data, _tray);
            _reminder.Start();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _reminder?.Stop();
            _data?.Flush();
            _tray?.Dispose();
            base.OnExit(e);
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            _data?.Flush();
            base.OnSessionEnding(e);
        }

        public void ShowMainWindow()
        {
            var window = MainWindow;
            if (window == null) return;
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }

        public void RequestExit()
        {
            IsExiting = true;
            Shutdown();
        }

        /// <summary>托盘菜单：资源管理器打开数据目录，换机时拷走三个 JSON。</summary>
        public void OpenDataFolder()
        {
            if (_data == null) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _data.DataDirectory,
                UseShellExecute = true
            });
        }

        /// <summary>点关闭 → 隐藏到托盘（首次气泡提示一次）；真正退出时放行。</summary>
        public void HandleMainWindowClosing(CancelEventArgs e)
        {
            if (IsExiting) return;
            e.Cancel = true;
            MainWindow?.Hide();
            if (_data != null && !_data.Settings.TrayHintShown)
            {
                _data.Settings.TrayHintShown = true;
                _data.SaveSettings();
                _tray?.ShowBalloon("Taskly 仍在运行",
                    "已最小化到系统托盘，双击图标可恢复窗口；右键图标选择「退出」可完全关闭。");
            }
        }
    }
}
