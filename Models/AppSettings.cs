namespace Taskly.Models
{
    public enum AppTheme
    {
        Light,
        Dark
    }

    public class AppSettings
    {
        public AppTheme Theme { get; set; } = AppTheme.Light;
        /// <summary>首次最小化到托盘的气泡提示是否已显示过。</summary>
        public bool TrayHintShown { get; set; }
        /// <summary>上次使用的视图（列表/日历）。</summary>
        public bool IsCalendarView { get; set; }
        /// <summary>侧栏收起的父分类 Id。</summary>
        public System.Collections.Generic.List<System.Guid> CollapsedCategoryIds { get; set; }
            = new System.Collections.Generic.List<System.Guid>();
        /// <summary>优先级筛选：0=全部 1=高 2=中 3=低。</summary>
        public int PriorityFilter { get; set; }
        /// <summary>日历当日明细面板收起状态。</summary>
        public bool PanelCollapsed { get; set; }
        public int SchemaVersion { get; set; } = 1;
    }
}
