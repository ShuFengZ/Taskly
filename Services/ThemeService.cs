using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Taskly.Models;

namespace Taskly.Services
{
    /// <summary>主题切换：整槽替换 App.Resources.MergedDictionaries[0]，视图全部用 DynamicResource 引用。</summary>
    public static class ThemeService
    {
        public static AppTheme Current { get; private set; } = AppTheme.Light;

        public static void Apply(AppTheme theme)
        {
            var dictionaries = Application.Current.Resources.MergedDictionaries;
            var dictionary = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/Themes/{theme}.xaml", UriKind.Absolute)
            };
            if (dictionaries.Count > 0) dictionaries[0] = dictionary;
            else dictionaries.Insert(0, dictionary);
            Current = theme;

            // 已打开窗口的标题栏同步换色
            foreach (Window window in Application.Current.Windows)
                ApplyTitleBar(window);
        }

        /// <summary>DWM 沉浸式深色标题栏（Win10 1809+，属性 20）。句柄未就绪时静默跳过。</summary>
        public static void ApplyTitleBar(Window window)
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var value = Current == AppTheme.Dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
            // 强制非客户区重绘，确保标题栏立即换色（部分 Win10 上仅 FRAMECHANGED 不重绘）
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                SwpNoMove | SwpNoSize | SwpNoZOrder | SwpFrameChanged);
            InvalidateRect(hwnd, IntPtr.Zero, true);
            UpdateWindow(hwnd);
            // 强制 DWM 完整重组标题栏：否则残留旧配色的文字底块/按钮（Win10 实测）
            SendMessage(hwnd, WmNcActivate, IntPtr.Zero, IntPtr.Zero);
            SendMessage(hwnd, WmNcActivate, (IntPtr)1, IntPtr.Zero);
        }

        private const uint WmNcActivate = 0x0086;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        private const int DwmwaUseImmersiveDarkMode = 20;
        private const uint SwpNoMove = 0x0002;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpFrameChanged = 0x0020;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hwnd, IntPtr rect, bool erase);

        [DllImport("user32.dll")]
        private static extern bool UpdateWindow(IntPtr hwnd);
    }
}
