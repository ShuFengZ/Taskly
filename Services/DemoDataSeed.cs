using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using Taskly.Models;

namespace Taskly.Services
{
    /// <summary>演示数据种子：以「今天」为锚动态生成覆盖全功能的教学任务（过期/今天/明天/跨天/重复/上月已完成/回收站），
    /// 标题与备注即教程。首次进入演示目录注入；此后保留改动，托盘可强制重置。</summary>
    public static class DemoDataSeed
    {
        /// <summary>仅演示目录为空（首次进入）时注入；同事练习过的痕迹保留。</summary>
        public static void SeedIfEmpty(DataStore data)
        {
            if (data.Tasks.Count > 0) return;
            Seed(data);
        }

        /// <summary>强制重置：清空任务与分类重新注入（设置不动，主题等偏好不回滚）。</summary>
        public static void Seed(DataStore data)
        {
            var today = DateTime.Today;
            var now = DateTime.Now;
            var lastMonth = new DateTime(today.Year, today.Month, 1).AddMonths(-1);

            var work = new Category { Name = "工作", SortOrder = 0 };
            var life = new Category { Name = "生活", SortOrder = 1 };
            var study = new Category { Name = "学习", SortOrder = 2 };
            var project = new Category { Name = "项目凤凰", ParentId = work.Id, SortOrder = 0 };
            var daily = new Category { Name = "日常事务", ParentId = work.Id, SortOrder = 1 };
            var health = new Category { Name = "健康", ParentId = life.Id, SortOrder = 0 };
            var family = new Category { Name = "家庭", ParentId = life.Id, SortOrder = 1 };
            var reading = new Category { Name = "读书", ParentId = study.Id, SortOrder = 0 };
            var course = new Category { Name = "课程", ParentId = study.Id, SortOrder = 1 };

            var tasks = new List<TodoItem>
            {
                Task("从这里开始：三分钟快速上手", TodoPriority.High, today.AddHours(18), null, daily.Id,
                    "1 顶部输入框回车快速添加，试着输入「明天下午3点交周报」看实时预览\n" +
                    "2 双击卡片编辑；勾选完成沉底加删除线\n" +
                    "3 顶栏切换 列表/日历/四象限 三视图，改动即时同步\n" +
                    "4 删除进回收站，侧栏「回收站」可还原\n" +
                    "5 玩够了托盘右键「返回我的数据」，你的真实数据不受任何影响"),
                Task("产品评审会（时段事件）", TodoPriority.High, today.AddHours(15.5), today.AddHours(14), project.Id,
                    "填了开始时间即为时段事件：截止语义变结束时间，开始前 15 分钟托盘提醒；日历与面板显示时间区间"),
                Task("新员工培训（跨天事件）", TodoPriority.Medium, today.AddDays(1).AddHours(17), today.AddDays(-1).AddHours(9), course.Id,
                    "跨天事件出现在覆盖到的每个日历格：首日标开始、中间日标「续」、末日标结束"),
                Task("补交上周周报（过期示例）", TodoPriority.High, today.AddDays(-3).AddHours(18), null, daily.Id,
                    "过期红色「已过期N天」；月份菜单「今天的事」会收进过期未完成"),
                Task("补交上月发票（过期但今天完成示例）", TodoPriority.Medium, today.AddDays(-2).AddHours(18), null, daily.Id,
                    "过期结转今天勾选完成：留在今天列表沉底、计入今日进度；历史迟完成不入今天的账", completedAt: today.AddHours(10)),
                Task("回复客户邮件", TodoPriority.Medium, today.AddHours(17), null, daily.Id),
                Task("晚间跑步 3 公里", TodoPriority.Low, today.AddHours(20), null, health.Id),
                Task("早间站会（工作日重复）", TodoPriority.Low, today.AddHours(9.75), today.AddHours(9.5), daily.Id,
                    "工作日重复：勾选完成自动生成下一个工作日的一次", TodoRecurrence.Weekdays),
                Task("准备明天会议材料", TodoPriority.Medium, today.AddDays(1).AddHours(9), null, project.Id,
                    "明天到期显示蓝色「明天」"),
                Task("写周报（每周重复示例）", TodoPriority.Medium, today.AddDays(2).AddHours(17), null, daily.Id,
                    "勾选完成自动生成下周一次，保时刻与跨度；取消勾选不收回已生成的", TodoRecurrence.Weekly),
                Task("预约年度体检", TodoPriority.Medium, today.AddDays(8).AddHours(9), null, health.Id,
                    "侧栏搜索框输入「体检」试试：搜索同时匹配标题与备注"),
                Task("提交项目阶段报告", TodoPriority.High, today.AddDays(5).AddHours(18), null, project.Id),
                Task("采购周末食材", TodoPriority.Low, today.AddDays(2).AddHours(10), null, family.Id),
                Task("给绿植浇水（无优先级示例）", TodoPriority.None, today.AddDays(1).AddHours(8), null, family.Id,
                    "四象限视图按 高/中/低/无 四档优先级分组"),
                Task("有空读几页书（无截止日期示例）", TodoPriority.None, null, null, reading.Id,
                    "无截止日期的任务恒显示在列表/四象限（待办池），日历格子不显示"),
                Task("整理桌面与线缆", TodoPriority.Low, today.AddDays(4).AddHours(19), null, null,
                    "未分类：侧栏「未分类」行可筛出"),
                Task("晨会同步", TodoPriority.Medium, today.AddHours(9), null, daily.Id,
                    "已完成沉底加删除线；取消勾选恢复", completedAt: today.AddHours(9.25)),
                Task("提交上月月报", TodoPriority.High, lastMonth.AddDays(24).AddHours(18), null, daily.Id,
                    "月度导出按截止月归月：这条进上月月报", completedAt: lastMonth.AddDays(24).AddHours(17.7)),
                Task("客户现场拜访", TodoPriority.Medium, lastMonth.AddDays(11).AddHours(17), lastMonth.AddDays(11).AddHours(14), project.Id,
                    null, completedAt: lastMonth.AddDays(11).AddHours(17.2)),
                Task("读完《深度工作》", TodoPriority.Low, lastMonth.AddDays(19).AddHours(23).AddMinutes(59), null, reading.Id,
                    null, completedAt: lastMonth.AddDays(21).AddHours(21)),
                Task("整理发票报销（无截止日期）", TodoPriority.Medium, null, null, null,
                    "无截止日期按完成月归月：这条也在上月月报", completedAt: lastMonth.AddDays(9).AddHours(15)),
                Task("已取消的聚餐（回收站示例）", TodoPriority.Medium, today.AddDays(3).AddHours(19), null, family.Id,
                    "回收站内可还原或彻底删除", deletedAt: today.AddDays(-1).AddHours(10)),
                Task("旧版方案草稿（回收站示例）", TodoPriority.Low, today.AddDays(-6).AddHours(18), null, project.Id,
                    null, deletedAt: today.AddDays(-5).AddHours(16)),
            };

            // 教程任务备注带格式载荷：项目符号+加粗关键词，同事进演示即见五开关效果
            var tutorial = tasks[0];
            tutorial.Notes = "备注框底部五开关与便签同款：加粗/倾斜/下划线/删除线/项目符号（本条即示例）\n"
                + string.Join("\n", tutorial.Notes!.Split('\n').Select(l => "• " + l));
            tutorial.NotesRtf = BuildTutorialRtf(tutorial.Notes);

            // 种子时刻已到的提醒预置已发送：进演示不被过期任务气泡轰炸；未到点的保留，正好现场演示提醒
            foreach (var t in tasks)
                t.ReminderSent = t.ReminderAt().HasValue && t.ReminderAt()!.Value <= now;

            data.Categories.Clear();
            data.Categories.AddRange(new[] { work, life, study, project, daily, health, family, reading, course });
            data.Tasks.Clear();
            data.Tasks.AddRange(tasks);
            data.SaveCategories();
            data.SaveTasks();

            data.Notes.Clear();
            data.Notes.AddRange(new[]
            {
                new Note
                {
                    Topmost = true, // 顺带演示置顶态（图钉高亮）
                    Text = "便签快速上手\n" +
                           "拖顶条移动我，拖右下角缩放；点图钉切换置顶。\n" +
                           "点 × 关闭：便签保留，从标题栏便签按钮或托盘右键再开。\n" +
                           "点工具条「转为任务」：首行变标题、其余变备注，可勾选同时删除便签。"
                },
                new Note
                {
                    Title = "临时备忘（示例）", // 显式标题示例：正文不再重复标题行
                    Text = "会议室 3F-B · 项目评审 15:30\n" +
                           "前台电话 010-12345678\n" +
                           "命令 dotnet build Taskly.csproj -c Release\n" +
                           "瞥见式参考信息放这里，不用进任务列表。"
                },
            });
            data.SaveNotes();
        }

        private static TodoItem Task(string title, TodoPriority priority, DateTime? due, DateTime? start,
            Guid? categoryId, string? notes = null, TodoRecurrence recurrence = TodoRecurrence.None,
            DateTime? completedAt = null, DateTime? deletedAt = null)
            => new TodoItem
            {
                Title = title,
                Priority = priority,
                DueDate = due,
                StartDate = start,
                CategoryId = categoryId,
                Notes = notes,
                Recurrence = recurrence,
                IsCompleted = completedAt.HasValue,
                CompletedAt = completedAt,
                DeletedAt = deletedAt,
            };

        /// <summary>教程备注 RTF：FlowDocument 直接构建（无 UI 依赖），项目符号文本前缀与编辑器同口径；
        /// 首行整行加粗、步骤 2 的「双击卡片编辑」行内加粗，演示两种加粗形态。</summary>
        private static string BuildTutorialRtf(string plain)
        {
            var doc = new FlowDocument();
            var lines = plain.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                var p = new Paragraph();
                var line = lines[i];
                const string key = "双击卡片编辑";
                var idx = i == 0 ? -1 : line.IndexOf(key, StringComparison.Ordinal);
                if (i == 0)
                {
                    p.Inlines.Add(new Run(line) { FontWeight = FontWeights.Bold });
                }
                else if (idx >= 0)
                {
                    p.Inlines.Add(new Run(line.Substring(0, idx)));
                    p.Inlines.Add(new Run(key) { FontWeight = FontWeights.Bold });
                    p.Inlines.Add(new Run(line.Substring(idx + key.Length)));
                }
                else
                {
                    p.Inlines.Add(new Run(line));
                }
                doc.Blocks.Add(p);
            }
            var tr = new TextRange(doc.ContentStart, doc.ContentEnd);
            using (var ms = new MemoryStream())
            {
                tr.Save(ms, DataFormats.Rtf);
                return Encoding.ASCII.GetString(ms.ToArray());
            }
        }
    }
}