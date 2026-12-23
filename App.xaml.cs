using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Taskly.Models;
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
        private NoteService? _notes;
        private bool _isDemo;
        private string _baseTitle = string.Empty;

        /// <summary>单实例互斥体与唤醒事件：必须由字段持有到进程结束——局部变量会被 GC 回收，
        /// 句柄一关命名对象即销毁，防双开静默失效。互斥体只建不 WaitOne，故无 AbandonedMutexException；
        /// 退出时不 Dispose：等待线程阻塞在 WaitOne，释放会抛 ObjectDisposedException，交给系统回收。</summary>
        private Mutex? _instanceMutex;
        private EventWaitHandle? _activateEvent;

        /// <summary>便签服务（VM/弹层行命令访问点）；演示切换时随 DataStore 重建。</summary>
        public NoteService? Notes => _notes;

        /// <summary>演示模式标记：放真实目录，启动时先读它再定数据目录（跨重启保持上次模式）。</summary>
        private static string DemoModeMarker => Path.Combine(DataStore.RealDirectory, ".demo-mode");

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (!TryAcquireSingleInstance()) return;
            _isDemo = File.Exists(DemoModeMarker);
            _data = new DataStore(_isDemo ? DataStore.DemoDirectory : null);
            _data.Load();
            if (_isDemo) DemoDataSeed.SeedIfEmpty(_data);
            ThemeService.Apply(_data.Settings.Theme);
            // 先于主窗/VM 创建：VM 构造时订阅 NotesChanged 推送刷新侧栏内联分组
            _notes = new NoteService(_data);

            _tray = new TrayService(ShowMainWindow, RequestExit, OpenDataFolder, ToggleDemo, ResetDemo);
            _tray.Initialize();
            _tray.SetDemoMode(_isDemo);

            var window = new MainWindow
            {
                DataContext = new MainViewModel(_data),
                Icon = _tray.CreateWindowIcon()
            };
            MainWindow = window;
            _baseTitle = window.Title;
            UpdateWindowTitle();
            window.Show();

            _reminder = new ReminderService(_data, _tray);
            _reminder.DayChanged += OnDayChanged;
            _reminder.Start();

            // provider 读字段而非捕获实例：演示切换后子菜单自动指向新数据源
            _tray.SetNoteMenu(
                () => _notes?.Notes ?? Array.Empty<Note>(),
                id => _notes?.OpenNote(id),
                () => _notes?.CreateNote());
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _reminder?.Stop();
            _notes?.CloseAll(); // OnClosing 回写几何 → 随后 Flush 落盘
            _data?.Flush();
            _tray?.Dispose();
            base.OnExit(e);
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            _notes?.CloseAll();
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

        /// <summary>托盘菜单：资源管理器打开数据目录（演示态即演示目录），换机时拷走四个 JSON。</summary>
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

        // ---------- 单实例（防两份内存任务列表互相覆盖 tasks.json） ----------

        /// <summary>互斥体按真实数据目录命名：生产环境每用户恒定（= 严格单实例）；演示切换改的是实例目录，身份不变；
        /// 测试副本经 TASKLY_DATA_DIR 重定向 RealDirectory，与真实实例互不阻塞。
        /// 内核对象名禁反斜杠，分隔符与盘符冒号一并归一；Local\ 作用域：快速用户切换下另一账户各跑各的（数据目录本就不同）。</summary>
        private static string InstanceName => @"Local\Taskly.SingleInstance." + DataStore.RealDirectory
            .Replace('\\', '_').Replace('/', '_').Replace(':', '_').ToUpperInvariant();

        /// <summary>取单实例锁；已有实例在跑则唤醒它并退出。先建事件再建互斥体：后来者看到互斥体已存在时，
        /// 事件必定已存在，无需 OpenExisting 与重试。</summary>
        private bool TryAcquireSingleInstance()
        {
            try
            {
                var activate = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Activate");
                _instanceMutex = new Mutex(true, InstanceName, out var createdNew);
                if (!createdNew)
                {
                    // 前台权限授予已运行实例：否则它从后台线程 Activate() 只会让任务栏闪烁
                    AllowSetForegroundWindow(-1);
                    activate.Set();
                    Shutdown(); // 不建 DataStore/托盘/窗口；OnExit 现有 ?. 守空
                    return false;
                }
                _activateEvent = activate;
                // 后台线程：它永远阻塞在 WaitOne，前台线程会让「退出」后进程不结束
                new Thread(() => { while (activate.WaitOne()) Dispatcher.BeginInvoke(new Action(ShowMainWindow)); })
                { IsBackground = true }.Start();
            }
            catch
            {
                // 内核对象创建失败不该让应用起不来：退化为无防双开
            }
            return true;
        }

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int dwProcessId);

        // ---------- 演示模式（沙盒目录隔离，真实数据零风险） ----------

        /// <summary>托盘「加载演示数据 / 返回我的数据」：按当前模式切换。</summary>
        public void ToggleDemo()
        {
            if (_isDemo) ExitDemo();
            else EnterDemo();
        }

        public void EnterDemo()
        {
            if (_isDemo || ModalOpen) return;
            Directory.CreateDirectory(DataStore.RealDirectory);
            File.WriteAllText(DemoModeMarker, string.Empty);
            SwitchDataDirectory(DataStore.DemoDirectory, seedIfEmpty: true);
        }

        public void ExitDemo()
        {
            if (!_isDemo || ModalOpen) return;
            try { File.Delete(DemoModeMarker); }
            catch (IOException) { } // 标记删不掉最多下次仍进演示，提示条/标题可辨
            SwitchDataDirectory(null, seedIfEmpty: false);
        }

        /// <summary>重置演示数据：重新注入初始教学态并就地重载；仅演示态可用。</summary>
        public void ResetDemo()
        {
            if (!_isDemo || ModalOpen || _data == null) return;
            DemoDataSeed.Seed(_data);
            SwitchDataDirectory(DataStore.DemoDirectory, seedIfEmpty: false);
        }

        /// <summary>就地换数据目录：旧数据落盘 → 新目录加载 → 重建 VM/主题/提醒，窗口不重启。
        /// 主窗口 code-behind 均在事件时读 DataContext，换 VM 无需改 XAML。</summary>
        private void SwitchDataDirectory(string? directory, bool seedIfEmpty)
        {
            if (_data == null || MainWindow == null) return;
            _reminder?.Stop();
            _notes?.CloseAll(); // 旧窗先关：几何写回旧 note 对象
            _data.Flush();
            var next = new DataStore(directory);
            next.Load();
            if (seedIfEmpty) DemoDataSeed.SeedIfEmpty(next);
            _data = next;
            _notes = new NoteService(next);
            _isDemo = directory != null;
            ThemeService.Apply(_data.Settings.Theme);
            MainWindow.DataContext = new MainViewModel(_data);
            if (MainWindow is MainWindow mw) mw.RefeedViewMetrics();
            UpdateWindowTitle();
            _tray?.SetDemoMode(_isDemo);
            _reminder = new ReminderService(_data, _tray!);
            _reminder.DayChanged += OnDayChanged;
            _reminder.Start();
        }

        /// <summary>跨午夜转发当前 VM（演示切换后 DataContext 已换新实例，读字段不捕获）。</summary>
        private void OnDayChanged() => (MainWindow?.DataContext as MainViewModel)?.OnDayChanged();

        /// <summary>模态对话框打开时禁止切换：否则对话框确定会写回旧数据源。</summary>
        private bool ModalOpen => MainWindow != null && !MainWindow.IsEnabled;

        /// <summary>演示态标题加后缀作标识，防把演示当真实数据记任务。</summary>
        private void UpdateWindowTitle()
        {
            if (MainWindow == null) return;
            MainWindow.Title = _isDemo ? _baseTitle + "（演示数据）" : _baseTitle;
        }
    }
}