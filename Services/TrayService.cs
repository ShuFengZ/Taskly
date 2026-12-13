using System;
using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;
using Taskly.Models;

namespace Taskly.Services
{
    /// <summary>系统托盘：NotifyIcon + 右键菜单 + 气泡通知。图标运行时用 GDI+ 绘制，不引入二进制资产。</summary>
    public sealed class TrayService : IDisposable
    {
        private readonly Action _showMainWindow;
        private readonly Action _exitRequested;
        private readonly Action _openDataFolder;
        private readonly Action _toggleDemo;
        private readonly Action _resetDemo;
        private WinForms.NotifyIcon? _notifyIcon;
        private Drawing.Icon? _icon;
        private IntPtr _hIcon;
        private WinForms.ToolStripMenuItem? _openItem;
        private WinForms.ToolStripMenuItem? _folderItem;
        private WinForms.ToolStripMenuItem? _exitItem;
        private WinForms.ToolStripMenuItem? _demoItem;
        private WinForms.ToolStripMenuItem? _resetItem;
        private WinForms.ToolStripMenuItem? _notesItem;
        private Func<IReadOnlyList<Note>>? _notesProvider;
        private Action<Guid>? _openNote;
        private Action? _newNote;
        private bool _demoMode;

        public TrayService(Action showMainWindow, Action exitRequested, Action openDataFolder,
            Action toggleDemo, Action resetDemo)
        {
            _showMainWindow = showMainWindow;
            _exitRequested = exitRequested;
            _openDataFolder = openDataFolder;
            _toggleDemo = toggleDemo;
            _resetDemo = resetDemo;
        }

        public void Initialize()
        {
            _icon = CreateAppIcon(out _hIcon);

            var menu = new WinForms.ContextMenuStrip();
            _openItem = new WinForms.ToolStripMenuItem("打开 Taskly", null, (s, e) => _showMainWindow());
            _folderItem = new WinForms.ToolStripMenuItem("打开数据文件夹", null, (s, e) => _openDataFolder());
            _demoItem = new WinForms.ToolStripMenuItem("加载演示数据", null, (s, e) => _toggleDemo());
            _resetItem = new WinForms.ToolStripMenuItem("重置演示数据", null, (s, e) => _resetDemo());
            _exitItem = new WinForms.ToolStripMenuItem("退出", null, (s, e) => _exitRequested());
            menu.Items.Add(_openItem);
            menu.Items.Add(_folderItem);
            _notesItem = new WinForms.ToolStripMenuItem("便签");
            menu.Items.Add(_notesItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(_demoItem);
            menu.Items.Add(_resetItem);
            menu.Items.Add(new WinForms.ToolStripSeparator());
            menu.Items.Add(_exitItem);
            menu.Renderer = new ThemeMenuRenderer();
            menu.Opening += (s, e) =>
            {
                menu.ForeColor = ThemeService.Current == AppTheme.Dark
                    ? Drawing.Color.FromArgb(232, 232, 234)
                    : Drawing.Color.FromArgb(31, 35, 40);
                RefreshMenuImages();
                RebuildNotesMenu();
                // 子菜单 DropDown 不继承主菜单 ForeColor（默认系统黑）：深色下子项黑字黑底，显式同步
                if (_notesItem != null)
                {
                    _notesItem.DropDown.ForeColor = menu.ForeColor;
                    _notesItem.DropDown.Renderer = new ThemeMenuRenderer();
                    foreach (WinForms.ToolStripItem sub in _notesItem.DropDownItems)
                        sub.ForeColor = menu.ForeColor;
                }
            };

            _notifyIcon = new WinForms.NotifyIcon
            {
                Icon = _icon,
                Text = "Taskly - 个人待办",
                ContextMenuStrip = menu,
                Visible = true
            };
            RefreshMenuImages();
            _notifyIcon.DoubleClick += (s, e) => _showMainWindow();
            _notifyIcon.MouseClick += (s, e) =>
            {
                if (e.Button == WinForms.MouseButtons.Left) _showMainWindow();
            };
            _notifyIcon.BalloonTipClicked += (s, e) => _showMainWindow();
        }

        public ImageSource CreateWindowIcon()
            => Imaging.CreateBitmapSourceFromHIcon(_icon!.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

        public void ShowBalloon(string title, string text)
        {
            if (_notifyIcon == null) return;
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.BalloonTipIcon = WinForms.ToolTipIcon.Info;
            _notifyIcon.ShowBalloonTip(5000);
        }

        public void Dispose()
        {
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false; // 先隐藏，防止托盘残留幽灵图标
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            if (_menuImages != null)
            {
                foreach (var bmp in _menuImages) bmp.Dispose();
                _menuImages = null;
            }
            _icon?.Dispose();
            _icon = null;
            if (_hIcon != IntPtr.Zero)
            {
                DestroyIcon(_hIcon);
                _hIcon = IntPtr.Zero;
            }
        }

        // ---------- 菜单图标：16×16 GDI+ 运行时绘制，线色随主题 ----------

        private Drawing.Bitmap[]? _menuImages;
        private AppTheme _menuImagesTheme = (AppTheme)(-1);

        private void RefreshMenuImages()
        {
            var theme = ThemeService.Current;
            if (_menuImages != null && _menuImagesTheme == theme) return;
            var old = _menuImages;
            _menuImages = new[]
            {
                CreateOpenImage(), CreateFolderImage(theme), CreateExitImage(theme),
                CreateDemoImage(theme), CreateReturnImage(theme), CreateResetImage(theme),
                CreateNoteImage(theme)
            };
            _menuImagesTheme = theme;
            if (_openItem != null) _openItem.Image = _menuImages[0];
            if (_folderItem != null) _folderItem.Image = _menuImages[1];
            if (_exitItem != null) _exitItem.Image = _menuImages[2];
            if (_resetItem != null) _resetItem.Image = _menuImages[5];
            if (_notesItem != null) _notesItem.Image = _menuImages[6];
            ApplyDemoItemImage();
            if (old != null) foreach (var bmp in old) bmp.Dispose();
        }

        /// <summary>演示态菜单形态：项文案换 加载/返回，重置仅演示态可见，托盘 tooltip 同步。</summary>
        public void SetDemoMode(bool demo)
        {
            _demoMode = demo;
            if (_demoItem != null) _demoItem.Text = demo ? "返回我的数据" : "加载演示数据";
            if (_resetItem != null) _resetItem.Visible = demo;
            if (_notifyIcon != null) _notifyIcon.Text = demo ? "Taskly - 演示数据" : "Taskly - 个人待办";
            ApplyDemoItemImage();
        }

        private void ApplyDemoItemImage()
        {
            if (_demoItem == null || _menuImages == null) return;
            _demoItem.Image = _demoMode ? _menuImages[4] : _menuImages[3];
        }

        /// <summary>App 启动时注入一次；provider 闭包读 App 字段，演示切换后自动指向新数据源。</summary>
        public void SetNoteMenu(Func<IReadOnlyList<Note>> notesProvider, Action<Guid> openNote, Action newNote)
        {
            _notesProvider = notesProvider;
            _openNote = openNote;
            _newNote = newNote;
        }

        /// <summary>每次 Opening 重建便签子菜单（拉模型：增删/改标题/切换模式全自动覆盖，无需推送同步）。</summary>
        private void RebuildNotesMenu()
        {
            if (_notesItem == null || _notesProvider == null) return;
            for (var i = _notesItem.DropDownItems.Count - 1; i >= 0; i--)
            {
                var old = _notesItem.DropDownItems[i];
                _notesItem.DropDownItems.RemoveAt(i);
                old.Dispose();
            }
            var notes = _notesProvider();
            if (notes.Count == 0)
            {
                _notesItem.DropDownItems.Add(new WinForms.ToolStripMenuItem("(无便签)") { Enabled = false });
            }
            else
            {
                foreach (var note in notes)
                {
                    var id = note.Id; // 闭包捕获局部，防 foreach 变量复用
                    var item = new WinForms.ToolStripMenuItem(note.DisplayTitle(), null, (s, e) => _openNote?.Invoke(id))
                    {
                        ToolTipText = note.DisplayTitle(60)
                    };
                    _notesItem.DropDownItems.Add(item);
                }
            }
            _notesItem.DropDownItems.Add(new WinForms.ToolStripSeparator());
            _notesItem.DropDownItems.Add(new WinForms.ToolStripMenuItem("新建便签", null, (s, e) => _newNote?.Invoke()));
        }

        private static Drawing.Color MenuStroke(AppTheme theme)
            => theme == AppTheme.Dark ? Drawing.Color.FromArgb(232, 232, 234) : Drawing.Color.FromArgb(31, 35, 40);

        private static Drawing.Pen MenuPen(AppTheme theme)
            => new Drawing.Pen(MenuStroke(theme), 1.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

        /// <summary>打开 Taskly：蓝底圆角 + 白勾，与托盘/窗口图标同语言。</summary>
        private static Drawing.Bitmap CreateOpenImage()
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var bg = new Drawing.SolidBrush(Drawing.Color.FromArgb(45, 125, 250)))
                using (var shape = RoundedRect(new Drawing.Rectangle(0, 0, 15, 15), 4))
                    g.FillPath(bg, shape);
                using (var pen = new Drawing.Pen(Drawing.Color.White, 1.8f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                })
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(4.5f, 8.2f),
                        new Drawing.PointF(7f, 10.7f),
                        new Drawing.PointF(11.5f, 5.2f)
                    });
            }
            return bmp;
        }

        /// <summary>打开数据文件夹：线框文件夹。</summary>
        private static Drawing.Bitmap CreateFolderImage(AppTheme theme)
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = MenuPen(theme))
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(2f, 4.5f),
                        new Drawing.PointF(6f, 4.5f),
                        new Drawing.PointF(7.5f, 6f),
                        new Drawing.PointF(14f, 6f),
                        new Drawing.PointF(14f, 12.5f),
                        new Drawing.PointF(2f, 12.5f),
                        new Drawing.PointF(2f, 4.5f)
                    });
            }
            return bmp;
        }

        /// <summary>退出：门框 + 向外箭头。</summary>
        private static Drawing.Bitmap CreateExitImage(AppTheme theme)
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = MenuPen(theme))
                {
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(9f, 3f),
                        new Drawing.PointF(3.5f, 3f),
                        new Drawing.PointF(3.5f, 13f),
                        new Drawing.PointF(9f, 13f)
                    });
                    g.DrawLines(pen, new[] { new Drawing.PointF(7f, 8f), new Drawing.PointF(13.5f, 8f) });
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(11f, 5.5f),
                        new Drawing.PointF(13.5f, 8f),
                        new Drawing.PointF(11f, 10.5f)
                    });
                }
            }
            return bmp;
        }

        /// <summary>加载演示数据：播放三角（演示 = 播放一遍）。</summary>
        private static Drawing.Bitmap CreateDemoImage(AppTheme theme)
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = MenuPen(theme))
                    g.DrawPolygon(pen, new[]
                    {
                        new Drawing.PointF(5f, 3.5f),
                        new Drawing.PointF(12.5f, 8f),
                        new Drawing.PointF(5f, 12.5f)
                    });
            }
            return bmp;
        }

        /// <summary>返回我的数据：退出的镜像（门框在右 + 向左箭头）。</summary>
        private static Drawing.Bitmap CreateReturnImage(AppTheme theme)
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = MenuPen(theme))
                {
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(7f, 3f),
                        new Drawing.PointF(12.5f, 3f),
                        new Drawing.PointF(12.5f, 13f),
                        new Drawing.PointF(7f, 13f)
                    });
                    g.DrawLines(pen, new[] { new Drawing.PointF(9f, 8f), new Drawing.PointF(2.5f, 8f) });
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(5f, 5.5f),
                        new Drawing.PointF(2.5f, 8f),
                        new Drawing.PointF(5f, 10.5f)
                    });
                }
            }
            return bmp;
        }

        /// <summary>重置演示数据：圆弧 + 箭头（循环重注入）。</summary>
        private static Drawing.Bitmap CreateResetImage(AppTheme theme)
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = MenuPen(theme))
                {
                    g.DrawArc(pen, 3f, 3f, 10f, 10f, -90f, 300f);
                    // 弧终点约 (3.7,5.5)，箭头两翼沿切线反方向张开
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(1.6f, 7f),
                        new Drawing.PointF(3.7f, 5.5f),
                        new Drawing.PointF(3.5f, 8.1f)
                    });
                }
            }
            return bmp;
        }

        /// <summary>便签：折角便签线绘。</summary>
        private static Drawing.Bitmap CreateNoteImage(AppTheme theme)
        {
            var bmp = new Drawing.Bitmap(16, 16);
            using (var g = Drawing.Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var pen = MenuPen(theme))
                {
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(3f, 2.5f),
                        new Drawing.PointF(13f, 2.5f),
                        new Drawing.PointF(13f, 10.5f),
                        new Drawing.PointF(10.5f, 13f),
                        new Drawing.PointF(3f, 13f),
                        new Drawing.PointF(3f, 2.5f)
                    });
                    g.DrawLines(pen, new[]
                    {
                        new Drawing.PointF(10.5f, 13f),
                        new Drawing.PointF(10.5f, 10.5f),
                        new Drawing.PointF(13f, 10.5f)
                    });
                }
            }
            return bmp;
        }

        private static Drawing.Icon CreateAppIcon(out IntPtr hIcon)
        {
            using (var bitmap = new Drawing.Bitmap(32, 32))
            {
                using (var graphics = Drawing.Graphics.FromImage(bitmap))
                {
                    graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    graphics.Clear(Drawing.Color.Transparent);
                    using (var background = new Drawing.SolidBrush(Drawing.Color.FromArgb(45, 125, 250)))
                    using (var shape = RoundedRect(new Drawing.Rectangle(1, 1, 30, 30), 7))
                        graphics.FillPath(background, shape);
                    using (var pen = new Drawing.Pen(Drawing.Color.White, 3.5f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        pen.LineJoin = LineJoin.Round;
                        graphics.DrawLines(pen, new[]
                        {
                            new Drawing.PointF(9, 16.5f),
                            new Drawing.PointF(14, 21.5f),
                            new Drawing.PointF(23, 11)
                        });
                    }
                }
                // GetHicon 的句柄不归 Icon 管理，退出时必须 DestroyIcon
                hIcon = bitmap.GetHicon();
                return Drawing.Icon.FromHandle(hIcon);
            }
        }

        private static GraphicsPath RoundedRect(Drawing.Rectangle bounds, int radius)
        {
            var diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr hIcon);

        /// <summary>托盘右键菜单配色跟随当前主题。</summary>
        private sealed class ThemeMenuColors : WinForms.ProfessionalColorTable
        {
            private static Drawing.Color C(byte r, byte g, byte b) => Drawing.Color.FromArgb(r, g, b);
            private bool Dark => ThemeService.Current == AppTheme.Dark;

            public override Drawing.Color ToolStripDropDownBackground => Dark ? C(43, 45, 51) : C(255, 255, 255);
            public override Drawing.Color ImageMarginGradientBegin => ToolStripDropDownBackground;
            public override Drawing.Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
            public override Drawing.Color ImageMarginGradientEnd => ToolStripDropDownBackground;
            public override Drawing.Color MenuBorder => Dark ? C(60, 62, 69) : C(216, 220, 226);
            public override Drawing.Color MenuItemBorder => Dark ? C(76, 141, 255) : C(45, 125, 250);
            public override Drawing.Color MenuItemSelected => Dark ? C(52, 54, 60) : C(238, 242, 247);
            public override Drawing.Color MenuItemSelectedGradientBegin => MenuItemSelected;
            public override Drawing.Color MenuItemSelectedGradientEnd => MenuItemSelected;
            public override Drawing.Color MenuItemPressedGradientBegin => MenuItemSelected;
            public override Drawing.Color MenuItemPressedGradientEnd => MenuItemSelected;
            public override Drawing.Color SeparatorDark => Dark ? C(60, 62, 69) : C(232, 234, 238);
            public override Drawing.Color SeparatorLight => SeparatorDark;
        }

        /// <summary>选中/按下底色直接自绘：色表选中渐变路径实测不生效（深色下仍默认浅蓝），绕开它。</summary>
        private sealed class ThemeMenuRenderer : WinForms.ToolStripProfessionalRenderer
        {
            public ThemeMenuRenderer() : base(new ThemeMenuColors()) { }

            protected override void OnRenderMenuItemBackground(WinForms.ToolStripItemRenderEventArgs e)
            {
                var item = e.Item;
                if (item.Selected || item.Pressed)
                {
                    var dark = ThemeService.Current == AppTheme.Dark;
                    using (var bg = new Drawing.SolidBrush(dark
                        ? Drawing.Color.FromArgb(52, 54, 60)
                        : Drawing.Color.FromArgb(238, 242, 247)))
                        e.Graphics.FillRectangle(bg, new Drawing.Rectangle(0, 0, item.Width, item.Height));
                    return;
                }
                base.OnRenderMenuItemBackground(e);
            }
        }
    }
}
