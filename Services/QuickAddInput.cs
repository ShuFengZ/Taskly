using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Taskly.Services
{
    /// <summary>快速添加解析结果：Title 为剥离识别词后的标题（空=调用方回退原文）；Preview 空=未识别。</summary>
    internal sealed class QuickAddParseResult
    {
        public string Title = string.Empty;
        public DateTime? DueDate;
        public DateTime? StartDate;
        public string Preview = string.Empty;
    }

    /// <summary>快速添加自然语言解析：日期 token（今天/明天/后天/周X/M月D日）+ 时刻（复用 TimeInput）。
    /// 区间必须先拆再喂 TimeInput（它把 '-' 当分隔符，"9-10" 会被误读成 9:10）。
    /// 误识别残余靠输入框下实时预览兜底（回车前可见），不加重工程。</summary>
    internal static class QuickAddInput
    {
        private const string Mod = @"凌晨|早上|早晨|上午|中午|下午|傍晚|晚上|晚间|夜里|深夜";
        // 时刻原子：带 点/时/: 标记的 1-2 位小时，或紧凑 3-4 位；护栏防吃年份/长数字串
        private const string Atom = @"(?<!\d)(?:\d{1,2}(?:点(?:半|\d{1,2}分?)?|时\d{1,2}分?|:\d{1,2})|\d{3,4})(?![年月日号\d])";

        public static QuickAddParseResult Parse(string? text, DateTime now)
        {
            var result = new QuickAddParseResult();
            var raw = (text ?? string.Empty).Trim();
            if (raw.Length == 0) return result;
            // 全角数字 1:1 归一（span 索引不变）； '-' 绝不全局归一（区间拆分在前）
            var s = new string(raw.Select(c => c >= '０' && c <= '９' ? (char)(c - '０' + '0') : c).ToArray());
            var today = now.Date;
            var spans = new List<(int Start, int End)>();

            // ---- 日期 token（首匹配）----
            DateTime? date = null;
            var dateLabel = string.Empty;
            var m = Regex.Match(s, @"大后天|后天|明天|明日|今天|今日");
            if (m.Success)
            {
                var offset = m.Value switch
                {
                    "今天" => 0,
                    "今日" => 0,
                    "明天" => 1,
                    "明日" => 1,
                    "后天" => 2,
                    _ => 3
                };
                date = today.AddDays(offset);
            }
            else
            {
                m = Regex.Match(s, @"(下|本|这)?(?:周|星期|礼拜)([一二三四五六日天1-7])");
                if (m.Success)
                {
                    var target = m.Groups[2].Value switch
                    {
                        "一" => 1, "二" => 2, "三" => 3, "四" => 4, "五" => 5, "六" => 6,
                        "1" => 1, "2" => 2, "3" => 3, "4" => 4, "5" => 5, "6" => 6,
                        _ => 0 // 日/天/7
                    };
                    var delta = (target - (int)today.DayOfWeek + 7) % 7; // 周X 逢 X = 今天
                    if (m.Groups[1].Value == "下") delta += 7;
                    date = today.AddDays(delta);
                }
                else
                {
                    m = Regex.Match(s, @"(?:(\d{4})年|明年)?(\d{1,2})月(\d{1,2})[日号]");
                    if (m.Success)
                    {
                        var month = int.Parse(m.Groups[2].Value);
                        var dayNum = int.Parse(m.Groups[3].Value);
                        if (month >= 1 && month <= 12 && dayNum >= 1 && dayNum <= DateTime.DaysInMonth(
                                m.Groups[1].Success ? int.Parse(m.Groups[1].Value)
                                : m.Value.StartsWith("明年") ? today.Year + 1 : today.Year, month))
                        {
                            var year = m.Groups[1].Success ? int.Parse(m.Groups[1].Value)
                                : m.Value.StartsWith("明年") ? today.Year + 1 : today.Year;
                            var d = new DateTime(year, month, dayNum);
                            if (!m.Groups[1].Success && !m.Value.StartsWith("明年") && d < today) d = d.AddYears(1);
                            date = d;
                        }
                        else m = Match.Empty; // 2月30日 之类不算 token，留在标题
                    }
                }
            }
            if (date.HasValue && m.Success)
            {
                spans.Add((m.Index, m.Index + m.Length));
                dateLabel = m.Value;
            }

            // ---- 时刻（日期 span 掩码后扫描，索引对齐）----
            var masked = date.HasValue && m.Success
                ? s.Substring(0, m.Index) + new string((char)0, m.Length) + s.Substring(m.Index + m.Length)
                : s;
            TimeSpan? start = null, end = null;
            var timeLabel = string.Empty;
            var range = Regex.Match(masked, $@"(?:(?<m1>{Mod})\s*)?(?<a1>{Atom})\s*(?:到|至|-|~|～|—|－)\s*(?:(?<m2>{Mod})\s*)?(?<a2>{Atom})");
            if (range.Success
                && TimeInput.TryParse(range.Groups["a1"].Value, out var t1)
                && TimeInput.TryParse(range.Groups["a2"].Value, out var t2))
            {
                t1 = ApplyMod(t1, range.Groups["m1"].Value);
                t2 = ApplyMod(t2, range.Groups["m2"].Value);
                if (t1 <= t2)
                {
                    start = t1; end = t2;
                    spans.Add((range.Index, range.Index + range.Length));
                    timeLabel = $"{t1:hh\\:mm}-{t2:hh\\:mm}";
                }
            }
            if (!start.HasValue)
            {
                foreach (Match single in Regex.Matches(masked, $@"(?:(?<m>{Mod})\s*)?(?<a>{Atom})"))
                {
                    var atom = single.Groups["a"].Value;
                    var mod = single.Groups["m"].Value;
                    // 裸 1-2 位数字仅在有修饰时才认（"买3个" 不认）
                    if (mod.Length == 0 && atom.Length <= 2 && atom.All(char.IsDigit)) continue;
                    if (!TimeInput.TryParse(atom, out var t)) continue;
                    t = ApplyMod(t, mod);
                    end = t;
                    spans.Add((single.Index, single.Index + single.Length));
                    timeLabel = t.ToString(@"hh\:mm");
                    break;
                }
                // 裸「中午」= 12:00
                if (!end.HasValue)
                {
                    var noon = Regex.Match(masked, "中午");
                    if (noon.Success)
                    {
                        end = new TimeSpan(12, 0, 0);
                        spans.Add((noon.Index, noon.Index + noon.Length));
                        timeLabel = "12:00";
                    }
                }
            }

            if (!date.HasValue && !end.HasValue)
            {
                result.Title = raw;
                return result;
            }

            var day = date ?? today;
            if (start.HasValue)
            {
                result.StartDate = day + start.Value;
                result.DueDate = day + end!.Value;
                result.Preview = $"已识别：{(date.HasValue ? dateLabel : "今天")} {timeLabel} → 时段";
            }
            else if (end.HasValue)
            {
                result.DueDate = day + end.Value;
                result.Preview = $"已识别：{(date.HasValue ? dateLabel : "今天")} {timeLabel} → 截止";
            }
            else
            {
                result.DueDate = day + new TimeSpan(23, 59, 0); // 当天截止哨兵
                result.Preview = $"已识别：{dateLabel} → 当天截止";
            }

            // ---- 剥离：仅删匹配 span，压缩空白；剥空回退原文 ----
            var title = s;
            foreach (var (startIdx, endIdx) in spans.OrderByDescending(x => x.Start))
                title = title.Substring(0, startIdx) + title.Substring(endIdx);
            title = Regex.Replace(title, @"\s+", " ").Trim().TrimStart('，', ',', '、', ';', '；');
            result.Title = title.Length > 0 ? title : raw;
            return result;
        }

        /// <summary>下午/晚上/中午 等修饰：hour&lt;12 时 +12；上午/凌晨 不变。</summary>
        private static TimeSpan ApplyMod(TimeSpan t, string mod)
            => mod switch
            {
                "下午" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                "晚上" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                "傍晚" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                "晚间" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                "夜里" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                "深夜" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                "中午" => t.Hours < 12 ? t.Add(new TimeSpan(12, 0, 0)) : t,
                _ => t
            };
    }
}
