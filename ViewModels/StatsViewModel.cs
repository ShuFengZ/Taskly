using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Input;

namespace Taskly.ViewModels
{
    /// <summary>热力格：某天的完成数与色阶（0 无 / 1 / 2 / 3 / ≥4）。Date 为 null = 未来格（不显示）。</summary>
    public sealed class HeatCell
    {
        public DateTime? Date { get; }
        public int Count { get; }
        public int Level { get; }
        public bool IsToday { get; }
        /// <summary>格内数字（Level ≥ 1 且格子够大时显示）；空格给空串，省掉 XAML 里压不过本地绑定的触发器。</summary>
        public string NumberText => Level > 0 ? Count.ToString(CultureInfo.InvariantCulture) : string.Empty;
        /// <summary>悬停文案：日期 · 完成数 + 当天完成项标题列表。</summary>
        public string ToolTip { get; }

        public static HeatCell Future { get; } = new HeatCell(null, 0, false, string.Empty);

        public HeatCell(DateTime? date, int count, bool isToday, string toolTip)
        {
            Date = date;
            Count = count;
            Level = count <= 0 ? 0 : count >= 4 ? 4 : count;
            IsToday = isToday;
            ToolTip = toolTip;
        }
    }

    /// <summary>月份标签：落在该周列的横向偏移（DIP）。</summary>
    public sealed class HeatMonthLabel
    {
        public double Offset { get; }
        public string Label { get; }
        public HeatMonthLabel(double offset, string label) { Offset = offset; Label = label; }
    }

    /// <summary>关键数字卡：大数字 + 标签。</summary>
    public sealed class StatTile
    {
        public string Value { get; }
        public string Label { get; }
        public StatTile(string value, string label) { Value = value; Label = label; }
    }

    /// <summary>柱：一个周/月桶的完成数与归一化后的柱高（DIP，按轴上限而非最大值归一）。</summary>
    public sealed class StatBar
    {
        public string Label { get; }
        public string ToolTip { get; }
        public int Count { get; }
        public double Height { get; }
        public bool HasValue => Count > 0;
        public bool IsCurrent { get; }

        public StatBar(string label, string toolTip, int count, double height, bool isCurrent)
        {
            Label = label;
            ToolTip = toolTip;
            Count = count;
            Height = height;
            IsCurrent = isCurrent;
        }
    }

    /// <summary>纵轴刻度：数值 + 标签；Y = 网格线像素位置（绘图区内），Top = 标签容器位置（居中于线，底部刻度贴底防裁切）。</summary>
    public sealed class StatTick
    {
        public double Value { get; }
        public string Label { get; }
        public double Y { get; }
        public double Top { get; }

        public StatTick(double value, string label, double y, double top)
        {
            Value = value;
            Label = label;
            Y = y;
            Top = top;
        }
    }

    /// <summary>统计视图：完成热力图（近 26 周 × 周一～周日）+ 周/月完成柱状图。
    /// 口径：按 CompletedAt 的日期分桶，排除回收站，无完成时间的旧项不计，重复任务每完成一次算一次；
    /// 跟随优先级/分类/搜索（MatchesWith 状态 0、月份 null），不跟状态/月份/今天筛选——统计有自己的时间范围。
    /// 几何（格距 / 绘图区高度）由主窗口 SizeChanged 喂入自适应，XAML 中尺寸全部绑定到 CellPitch / CellSize / HeatWidth。</summary>
    public sealed class StatsViewModel : ViewModelBase
    {
        private readonly MainViewModel _owner;
        private Dictionary<DateTime, List<string>> _byDay = new Dictionary<DateTime, List<string>>();
        public const int HeatWeeks = 26;
        public const int BarBuckets = 12;
        /// <summary>格间距与格距夹紧范围（DIP）：格距按热力区可用宽度自适应，太小看不清、太大像色块。</summary>
        public const double CellGap = 3;
        public const double MinCellPitch = 14;
        public const double MaxCellPitch = 26;
        private double _cellPitch = MinCellPitch;
        private double _plotHeight = 160;
        private List<(int Week, string Label)> _labelWeeks = new List<(int, string)>();

        public IReadOnlyList<HeatCell> Cells { get; private set; } = Array.Empty<HeatCell>();
        public IReadOnlyList<HeatMonthLabel> MonthLabels { get; private set; } = Array.Empty<HeatMonthLabel>();
        public IReadOnlyList<string> WeekdayLabels { get; } = new[] { "一", "二", "三", "四", "五", "六", "日" };
        public IReadOnlyList<StatBar> Bars { get; private set; } = Array.Empty<StatBar>();
        public IReadOnlyList<StatTick> Ticks { get; private set; } = Array.Empty<StatTick>();
        public IReadOnlyList<StatTile> Tiles { get; private set; } = Array.Empty<StatTile>();

        /// <summary>格距 = 格边长 + 间隙；整图定宽 26 × 格距，随可用宽度自适应（SetAvailableWidth）。</summary>
        public double CellPitch => _cellPitch;
        public double CellSize => _cellPitch - CellGap;
        public double HeatWidth => HeatWeeks * _cellPitch;
        /// <summary>格内数字：格子 ≥ 15px 才显示，字号约格宽一半。</summary>
        public bool ShowCellNumbers => CellSize >= 15;
        public double CellFont => Math.Round(CellSize * 0.5);

        private bool _isWeekly = true;
        /// <summary>柱状图分桶：true 周（近 12 周）/ false 月（近 12 个月）；不持久化。</summary>
        public bool IsWeekly
        {
            get => _isWeekly;
            private set
            {
                if (SetProperty(ref _isWeekly, value)) RebuildBars();
            }
        }
        public bool IsMonthly => !IsWeekly;
        public ICommand SetBarModeCommand { get; }

        private int _completedInRange;
        public int CompletedInRange => _completedInRange;
        public bool HasData => _completedInRange > 0;
        public string SummaryText => $"近 {HeatWeeks} 周共完成 {CompletedInRange} 项 · 按完成日期统计，已排除回收站";
        public string BarScopeText => IsWeekly ? "近 12 周 · 每周完成数" : "近 12 个月 · 每月完成数";

        public StatsViewModel(MainViewModel owner)
        {
            _owner = owner;
            SetBarModeCommand = new RelayCommand(p => IsWeekly = p as string != "month");
            Refresh();
        }

        /// <summary>唯一外部刷新入口：RefreshView 延后闭包 / 切柱状分桶调用。</summary>
        internal void Refresh()
        {
            var byDay = new Dictionary<DateTime, List<string>>();
            foreach (var t in _owner.Tasks)
            {
                var m = t.Model;
                if (m.DeletedAt != null || !m.IsCompleted || !m.CompletedAt.HasValue) continue;
                if (!_owner.MatchesStatsScope(t)) continue;
                var day = m.CompletedAt.Value.Date;
                if (!byDay.TryGetValue(day, out var titles)) byDay[day] = titles = new List<string>();
                titles.Add(m.Title);
            }
            _byDay = byDay;
            var today = DateTime.Today;
            BuildHeatmap(today);
            // 格子集合整体替换，必须显式通知：漏了会让勾选/新增后热力图停在旧数据（数字卡与柱状图各自有通知，曾出现"卡片变了格子没变"）
            OnPropertyChanged(nameof(Cells));
            var total = Cells.Where(c => c.Date.HasValue).Sum(c => c.Count);
            if (total != _completedInRange)
            {
                _completedInRange = total;
                OnPropertyChanged(nameof(CompletedInRange));
                OnPropertyChanged(nameof(HasData));
            }
            // 关键数字卡：范围内总数 / 本周 / 单日最多
            var thisWeek = WeekStart(today);
            var thisWeekCount = CountBetween(thisWeek, thisWeek.AddDays(7));
            var maxPerDay = Cells.Count == 0 ? 0 : Cells.Max(c => c.Count);
            Tiles = new[]
            {
                new StatTile(total.ToString(CultureInfo.InvariantCulture), $"近 {HeatWeeks} 周完成"),
                new StatTile(thisWeekCount.ToString(CultureInfo.InvariantCulture), "本周完成"),
                new StatTile(maxPerDay.ToString(CultureInfo.InvariantCulture), "单日最多"),
            };
            OnPropertyChanged(nameof(Tiles));
            RebuildBars();
            OnPropertyChanged(nameof(SummaryText));
        }

        /// <summary>热力区可用宽度喂入：格距 = 宽 / 26 夹紧在 [Min, Max]，变了才重排月份标签（格子尺寸由绑定跟随）。</summary>
        internal void SetAvailableWidth(double width)
        {
            if (width <= 0) return;
            var pitch = Math.Floor(width / HeatWeeks);
            pitch = Math.Max(MinCellPitch, Math.Min(MaxCellPitch, pitch));
            if (Math.Abs(pitch - _cellPitch) < 0.5) return;
            _cellPitch = pitch;
            OnPropertyChanged(nameof(CellPitch));
            OnPropertyChanged(nameof(CellSize));
            OnPropertyChanged(nameof(HeatWidth));
            OnPropertyChanged(nameof(ShowCellNumbers));
            OnPropertyChanged(nameof(CellFont));
            RebuildMonthLabels();
        }

        /// <summary>柱状图绘图区高度喂入（页面剩余高度），柱高按最大值归一到该高度；太矮时按 60 夹紧。</summary>
        internal void SetPlotHeight(double height)
        {
            var h = Math.Max(60, Math.Floor(height));
            if (Math.Abs(h - _plotHeight) < 0.5) return;
            _plotHeight = h;
            RebuildBars();
        }

        private void RebuildMonthLabels()
        {
            MonthLabels = _labelWeeks.Select(x => new HeatMonthLabel(x.Item1 * _cellPitch, x.Item2)).ToList();
            OnPropertyChanged(nameof(MonthLabels));
        }

        /// <summary>周一起算的该周周一。</summary>
        private static DateTime WeekStart(DateTime d) => d.AddDays(-((int)d.DayOfWeek + 6) % 7);

        private void BuildHeatmap(DateTime today)
        {
            var thisWeek = WeekStart(today);
            var firstWeek = thisWeek.AddDays(-7 * (HeatWeeks - 1));

            // 月份标签：某月 1 号落在哪一周（周一是 1 号，或该周周日已进入下月），标签就打在哪一列——
            // 按周一所在月打标签会把跨月那周（如 12/1 周二所在列）的标签推到下一列，与格子对不上；
            // 与上一个标签的间隔要求：普通标签 ≥ 2 周，带年份的长标签 ≥ 3 周（防长标签盖住相邻月）
            var labelWeeks = new List<(int, string)>();
            var lastWeek = -4;
            var lastMinGap = 0;
            for (var week = 0; week < HeatWeeks; week++)
            {
                var monday = firstWeek.AddDays(7 * week);
                var sunday = monday.AddDays(6);
                DateTime monthStart;
                if (monday.Day == 1) monthStart = monday;
                else if (sunday.Month != monday.Month) monthStart = sunday;
                else continue;
                if (labelWeeks.Count > 0 && week - lastWeek < lastMinGap) continue;
                lastWeek = week;
                var withYear = labelWeeks.Count == 0 || monthStart.Month == 1;
                lastMinGap = withYear ? 3 : 2;
                var text = withYear
                    ? monthStart.ToString("yyyy年M月", CultureInfo.InvariantCulture)
                    : monthStart.ToString("M月", CultureInfo.InvariantCulture);
                labelWeeks.Add((week, text));
            }
            _labelWeeks = labelWeeks;
            RebuildMonthLabels();

            // 行优先排列（UniformGrid 按行填充）：day 0..6 行 × week 0..25 列
            var cells = new List<HeatCell>(HeatWeeks * 7);
            for (var day = 0; day < 7; day++)
            {
                for (var week = 0; week < HeatWeeks; week++)
                {
                    var date = firstWeek.AddDays(7 * week + day);
                    if (date > today)
                    {
                        cells.Add(HeatCell.Future);
                        continue;
                    }
                    _byDay.TryGetValue(date, out var titles);
                    var n = titles?.Count ?? 0;
                    cells.Add(new HeatCell(date, n, date == today, CellToolTip(date, n, titles)));
                }
            }
            Cells = cells;
        }

        private static string CellToolTip(DateTime date, int count, List<string>? titles)
        {
            var sb = new StringBuilder();
            sb.Append(date.ToString("M月d日 dddd", CultureInfo.GetCultureInfo("zh-CN")));
            sb.Append(count == 0 ? " · 无完成记录" : $" · 完成 {count} 项");
            if (titles != null)
                foreach (var t in titles) sb.Append("\n• ").Append(t);
            return sb.ToString();
        }

        private void RebuildBars()
        {
            var today = DateTime.Today;
            var buckets = new List<(string Label, string ToolTip, int Count, bool IsCurrent)>(BarBuckets);
            if (IsWeekly)
            {
                var thisWeek = WeekStart(today);
                for (var i = BarBuckets - 1; i >= 0; i--)
                {
                    var start = thisWeek.AddDays(-7 * i);
                    var end = start.AddDays(7);
                    var n = CountBetween(start, end);
                    buckets.Add((start.ToString("M/d", CultureInfo.InvariantCulture),
                        $"{start:M/d} – {end.AddDays(-1):M/d} · 完成 {n} 项{(i == 0 ? "（本周进行中）" : string.Empty)}",
                        n, i == 0));
                }
            }
            else
            {
                var thisMonth = new DateTime(today.Year, today.Month, 1);
                for (var i = BarBuckets - 1; i >= 0; i--)
                {
                    var start = thisMonth.AddMonths(-i);
                    var end = start.AddMonths(1);
                    var n = CountBetween(start, end);
                    var label = i == BarBuckets - 1 || start.Month == 1
                        ? start.ToString("yy年M月", CultureInfo.InvariantCulture)
                        : start.ToString("M月", CultureInfo.InvariantCulture);
                    buckets.Add((label, $"{start:yyyy年M月} · 完成 {n} 项{(i == 0 ? "（本月进行中）" : string.Empty)}", n, i == 0));
                }
            }
            var max = buckets.Count == 0 ? 0 : buckets.Max(b => b.Count);
            // 纵轴：步长取 1/2/5×10ⁿ 的"好数"（约 4 档以内），轴上限 = 步长 × 向上取整，柱高按轴上限归一（最高柱不越过顶线）
            var step = Math.Max(1, NiceStep(max));
            var axisMax = max <= 0 ? 1 : Math.Ceiling(max / step) * step;
            Bars = buckets
                .Select(b => new StatBar(b.Label, b.ToolTip, b.Count,
                    b.Count == 0 ? 0 : Math.Max(3, Math.Round(b.Count / axisMax * _plotHeight)), b.IsCurrent))
                .ToList();
            var ticks = new List<StatTick>();
            for (var v = 0.0; v <= axisMax + 0.001; v += step)
            {
                var y = _plotHeight * (1 - v / axisMax);
                ticks.Add(new StatTick(v, v.ToString(step < 1 ? "0.#" : "0", CultureInfo.InvariantCulture), y,
                    Math.Min(y - 6, _plotHeight - 12)));
            }
            Ticks = ticks;
            OnPropertyChanged(nameof(Bars));
            OnPropertyChanged(nameof(Ticks));
            OnPropertyChanged(nameof(BarScopeText));
            OnPropertyChanged(nameof(IsMonthly));
        }

        /// <summary>好数步长：max/4 落到最近的 1/2/5×10ⁿ（≤1 取 1）。</summary>
        private static double NiceStep(double max)
        {
            if (max <= 0) return 1;
            var raw = max / 4;
            var pow = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            var n = raw / pow;
            var nice = n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10;
            return Math.Max(1, nice * pow);
        }

        private int CountBetween(DateTime from, DateTime to)
            => _byDay.Where(kv => kv.Key >= from && kv.Key < to).Sum(kv => kv.Value.Count);
    }
}
