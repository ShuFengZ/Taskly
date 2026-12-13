using System;

namespace Taskly.Models
{
    /// <summary>桌面便签：自由文本、无完成语义，不进任务列表/计数/月度导出。</summary>
    public class Note
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        /// <summary>可选标题：显式标签；留空回退正文首行（老数据/老习惯零影响）。</summary>
        public string? Title { get; set; }
        public string Text { get; set; } = string.Empty;
        /// <summary>RTF 格式载荷（RichTextBox 序列化，ASCII 含 \u 转义）；null = 纯文本老数据。
        /// Text 恒为纯文本投影：标题回退/转任务预填/托盘标题共用，格式不影响它们。</summary>
        public string? Rtf { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;
        public DateTime UpdatedAt { get; set; } = DateTime.Now;
        /// <summary>置顶（图钉）态，逐签持久化。</summary>
        public bool Topmost { get; set; }
        /// <summary>上次窗口位置/尺寸；null = 从未打开过，首开用级联默认位。</summary>
        public NoteRect? Window { get; set; }

        /// <summary>显示标题：显式标题优先，留空回退正文首个非空行，全空白回退「新便签」。
        /// 方法而非属性——避免被 Json.NET 序列化进 notes.json（同 TodoItem.ReminderAt() 约定）。</summary>
        public string DisplayTitle(int maxLength = 20)
        {
            var explicitTitle = Title?.Trim();
            // net48 mscorlib 无可空注解：IsNullOrEmpty 不窄化，用 != null 显式窄化
            if (explicitTitle != null && explicitTitle.Length > 0)
                return explicitTitle.Length > maxLength ? explicitTitle.Substring(0, maxLength) + "…" : explicitTitle;
            foreach (var line in Text.Split('\n'))
            {
                var t = line.Trim();
                if (t.Length == 0) continue;
                return t.Length > maxLength ? t.Substring(0, maxLength) + "…" : t;
            }
            return "新便签";
        }
    }

    /// <summary>窗口几何 POCO（WPF 设备无关像素）。普通类而非 WPF Rect：避开只读属性/构造器序列化坑。</summary>
    public class NoteRect
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; } = 280;
        public double Height { get; set; } = 280;
    }
}