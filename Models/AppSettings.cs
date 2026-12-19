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
        /// <summary>上次使用的视图（列表/日历），v1 遗留字段；现由 ViewMode 承担，仅作旧文件迁移源。</summary>
        public bool IsCalendarView { get; set; }
        /// <summary>主视图：0=列表 1=日历 2=四象限 3=统计。</summary>
        public int ViewMode { get; set; }
        /// <summary>侧栏收起的父分类 Id。</summary>
        public System.Collections.Generic.List<System.Guid> CollapsedCategoryIds { get; set; }
            = new System.Collections.Generic.List<System.Guid>();
        /// <summary>优先级筛选：0=全部 1=高 2=中 3=低 4=无。</summary>
        public int PriorityFilter { get; set; }
        /// <summary>日历当日明细面板收起状态。</summary>
        public bool PanelCollapsed { get; set; }
        /// <summary>四象限手动分割比例（0.15–0.85）：行=上排占比，列=左列占比；双击分割线复位 0.5。</summary>
        public double QuadrantRowRatio { get; set; } = 0.5;
        public double QuadrantColRatio { get; set; } = 0.5;
        public int SchemaVersion { get; set; } = 1;
    }
}
