using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Taskly.Services
{
    /// <summary>时间输入容错解析：全角冒号/数字、点号、点/时/分、紧凑数字、纯小时等统一归一化后校验。</summary>
    internal static class TimeInput
    {
        public static bool TryParse(string text, out TimeSpan time)
        {
            time = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(text)) return false;

            // 全角数字 → 半角
            var sb = new StringBuilder(text.Trim().Length);
            foreach (var ch in text.Trim())
                sb.Append(ch >= '０' && ch <= '９' ? (char)(ch - '０' + '0') : ch);

            // 统一分隔符：中文冒号、各类点号、_dash、顿号 → :
            var s = sb.ToString()
                .Replace('：', ':').Replace('．', ':').Replace('。', ':').Replace('·', ':').Replace('.', ':')
                .Replace('－', ':').Replace('-', ':').Replace('、', ':')
                .Replace("点半", ":30").Replace('点', ':').Replace('时', ':').Replace('分', ' ');
            s = new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());

            if (s.EndsWith(":")) s += "00";                                  // "9点" → 9:00
            if (s.Length <= 2 && s.All(char.IsDigit)) s += ":00";            // "9" → 9:00
            else if ((s.Length == 3 || s.Length == 4) && s.All(char.IsDigit))
                s = s.Insert(s.Length - 2, ":");                             // "930"/"0930" → 9:30

            return TimeSpan.TryParseExact(s, new[] { @"hh\:mm", @"h\:mm", @"hh\:m", @"h\:m" },
                CultureInfo.InvariantCulture, out time)
                && time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);
        }
    }
}
