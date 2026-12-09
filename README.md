# Taskly

个人待办桌面应用 · WPF / .NET Framework 4.8 · 中文界面

轻量、离线、单窗口的待办管理工具：列表与月历双视图、时段事件（会议/培训）、到期提醒、回收站、分类管理、浅/深主题、系统托盘常驻、月度总结一键导出。数据全部保存在本机 JSON 文件，无网络、无账号、无遥测。

---

## 功能

### 列表视图
- 顶部输入框**回车快速添加**；「＋ 新建」对话框填写完整信息
- 勾选完成（沉底 + 删除线）、编辑、删除（进回收站）
- 侧栏筛选：全部 / 未完成 / 已完成 / 回收站（线性图标 + 计数徽标；选中行浅底 + 左侧蓝色指示条）
- **筛选叠加可视化**：状态 × 优先级 × 分类 × 搜索同时生效（AND）；列表上方活跃筛选 chips 条（并排展示、可单删、可清除全部，无筛选时隐藏）；侧栏组标题非默认时点亮并带当前值（如「优先级 · 高」）
- **优先级筛选**：侧栏「全部/高/中/低」分段控件（高/中/低带优先级色点，与列表色条同色），与状态/分类/搜索叠加，选择持久化
- 分类过滤 + 关键字搜索（标题与备注，可叠加）；侧栏分类行按一级分类显示**色点**（与编辑对话框下拉同色，子分类缩进同色）
- **剩余天数**：列表/面板日期后追加「还有N天 / 今天 / 明天 / 已过期N天」（按截止日自然日差，跨天事件按结束时间）；今明两天 accent 强调、过期红色；ToolTip 同步显示
- 排序：未完成在前 → 优先级（高/中/低）→ 截止时间升序 → 创建时间降序

### 日历视图
- 顶栏「日历/列表」一键切换，选择会被记住
- 月历网格**周一开头**，行数按需（5 或 6 行），不浪费整行下月日期
- 格子 = 日期 + 当天任务条（优先级色点 + 标题 + 时间），最多 3 条 + 「+N 更多」
- 今日 accent 描边、选中日高亮、非本月灰字、已完成淡化
- 点日期 → 右侧**当日明细面板**：两行行布局（标题独占首行可换行两行；次行时间区间｜编辑/删除），按时间升序，可勾选/编辑/删除/新增
- **悬停浮全信息**：面板标题、日历格子条、列表标题的 ToolTip 显示完整标题 + 时间区间 + 分类 + 备注首行
- **双击空白格**直接新建当天任务（日期预填）
- 跨天事件（如培训 12/10–12/12）出现在区间内每一格：首日标开始时间、末日标结束时间、中间日标「续」

### 时段事件与提醒
- 任务可选**开始时间**：填了即为时段事件（会议/培训/出差），截止时间语义变为结束时间
- 时间输入容错：`09:00`、`9:00`、`9：00`（中文冒号）、`９：００`（全角）、`9.00`、`9点`、`9点半`、`9点30`、`9时30分`、`0930`、`9` 均可识别；非法值（25:00、9:60）拒绝
- 截止日期留空时间 = 当天 23:59（"当天截止"）；开始留空时间 = 当天 00:00
- 提醒：纯截止任务到期提醒；时段事件**提前 15 分钟**提醒（托盘气泡，Win10 显示为系统通知）
- 已提醒标记持久化，重启不重复骚扰；修改开始/截止或取消完成后允许再次提醒

### 回收站
- 删除 = 软删除进回收站（保留确认弹窗）；正常视图/计数/日历/提醒/导出自动排除
- 回收站内：**还原**（回原分类原状态）、**彻底删除**（确认）、**清空**（确认，空时禁用）
- 永久保留、手动清理；行内显示删除时间，按删除时间倒序

### 分类管理（两级）
- **一级 = 分组，二级 = 具体分类**；任务只挂二级（无子分类的一级仍可挂，加了子类后自动变分组）
- 侧栏父行加粗 + 展开/收起箭头（折叠状态持久化），**双击父行也可展开/折叠**，子行缩进；点父行 = 聚合筛选（自身直挂 + 全部子类）
- 管理对话框：树感列表（└ 连接符 + 父行加粗 + 子类计数徽标）；**行内操作**（选中/悬停浮现 ＋子/↑/↓/改名/删除）；**双击行名就地改名**（回车确认 / Esc 取消）；添加一级自动进入改名态；删除父级联子类、任务转未分类
- 任务对话框分类下拉只列可挂分类，显示「父 · 子」路径；**按一级分类配色**：不可选分组标题行（父名加粗+父色）+ 子类缩进同色圆点，防快速点选误选；列表/面板元信息同路径
- 默认种子：工作 / 生活 / 学习（保留用户现有分类为一级）

### 主题与托盘
- 浅色 / 深色一键切换并持久化；标题栏随主题换色（DWM 沉浸式深色）
- 点关闭 → 隐藏到系统托盘常驻（首次气泡引导）；双击恢复；右键「打开 / 退出」
- 退出 / 注销时数据同步落盘

### 月度导出
- 侧栏「导出月度完成」→ 月份选择 dialog：‹› 翻月 + 上月/本月快捷 + 实时「该月归属已完成 N 项」预览，默认上月
- **归月口径**：有截止日期的任务按截止月归月（11月到期+已完成→11月报，不论何时勾选完成）；无截止日期的按完成月；每条任务只进一份月报
- 自动存到 `文档\Taskly\Taskly-yyyy-MM-月度完成.md`（UTF-8 BOM）；**同月文件已存在时确认覆盖**
- **两级分组**：`## 一级（n 项）` 大节内 `### 二级（m 项）` 小节；一级直挂任务列在大节下
- 统计概览 + 完成日期 + 优先级 + 备注续行 + 时段区间

---

## 截图与快速上手

> 截图位于 `docs/screenshots/`，使用脱敏演示数据截取。

**1️⃣ 列表视图（主界面）**：顶部输入框回车快速添加；「＋ 新建」填完整信息；行内勾选完成 / 编辑 / 删除；右侧日期带剩余天数（今明蓝色、过期红色）。

![列表视图](docs/screenshots/01-list.png)

**2️⃣ 筛选叠加**：状态 × 优先级 × 分类 × 搜索同时生效；列表上方 chips 条显示当前活跃筛选（可单删 / 清除全部），侧栏组标题点亮带当前值。

![筛选叠加](docs/screenshots/02-filters.png)

**3️⃣ 日历视图**：顶栏「日历」切换；月历格子显示当天任务（色点+标题+时间，跨天事件标「续」）；点日期右侧出当日明细面板；双击空白格直接新建当天任务。

![日历视图](docs/screenshots/03-calendar.png)

**4️⃣ 新建 / 编辑对话框**：标题、备注、优先级、分类、开始日期（可选，会议/培训等时段事件）、截止日期（结束时间）；时间支持 `9:00` / `9：00` / `9点30` / `0930` 等容错写法。

![编辑对话框](docs/screenshots/04-edit-dialog.png)

**5️⃣ 分类下拉配色**：按一级分类着色，分组标题不可选、子类缩进同色圆点，快速点选不易串行。

![分类下拉](docs/screenshots/05-category-dropdown.png)

**6️⃣ 分类管理**：两级树感列表；选中/悬停行浮现 ＋子 / ↑ / ↓ / 改名 / 删除；双击行名就地改名（回车确认 / Esc 取消）。

![分类管理](docs/screenshots/06-category-manage.png)

**7️⃣ 回收站**：删除先入回收站（可还原）；彻底删除 / 清空需确认；永久保留、手动清理。

![回收站](docs/screenshots/07-trash.png)

**8️⃣ 月度导出**：「导出月度完成」选任意月份（默认上月），实时预览归属完成数；导出 Markdown 到 `文档\Taskly\`，两级分组，同月文件存在时确认覆盖。

![月度导出](docs/screenshots/08-export-month.png)

**9️⃣ 深色主题**：顶栏一键切换并持久化，标题栏随主题换色；点关闭隐藏到托盘，单击/双击托盘图标恢复，右键菜单打开/退出。

![深色主题](docs/screenshots/09-dark.png)

---

## 快速开始

### 环境要求
- Windows 10（1903+）/ Windows 11（自带 .NET Framework 4.8，无需额外安装）
- 开发：Visual Studio 2022 或 dotnet SDK（含 .NET Framework 4.8 targeting pack）

### 构建与运行
```bash
dotnet build Taskly.csproj            # Debug
dotnet build Taskly.csproj -c Release # Release
# 运行 bin\Debug\net48\Taskly.exe，或 VS2022 打开 Taskly.sln 按 F5
```

### 分发
`dist\Taskly.zip` 为发布包（Release），内含三个文件：

| 文件 | 说明 |
|---|---|
| Taskly.exe | 主程序（嵌入应用图标） |
| Newtonsoft.Json.dll | 唯一第三方依赖，**不可省略** |
| Taskly.exe.config | 运行时配置 |

同事解压即用；未签名 exe 首次运行可能触发 SmartScreen，选「更多信息 → 仍要运行」。

---

## 数据存储

位置：`%AppData%\Taskly\`（即 `C:\Users\<用户名>\AppData\Roaming\Taskly`）

| 文件 | 内容 |
|---|---|
| tasks.json | 任务（含开始/截止/删除时间等） |
| categories.json | 两级分类（ParentId）与排序 |
| settings.json | 主题、视图、托盘提示、侧栏折叠状态等偏好 |

- 原子写入（临时文件 + Replace），写入失败自动重试
- 文件损坏时自动备份为 `*.corrupt-时间戳` 并以空数据启动，不会崩溃
- 备份 = 拷走这三个文件；各机器数据独立，互不影响

---

## 项目结构

```
Taskly/
├── Models/            POCO：TodoItem / Category / AppSettings
├── Services/          DataStore(JSON 门面) / JsonStorage / ReminderService /
│                      TrayService / ThemeService / MonthlyExportService / TimeInput /
│                      CategoryPalette（一级分类配色，侧栏与编辑对话框共用）
├── ViewModels/        MainViewModel / CalendarViewModel / DayViewModel /
│                      TodoItemViewModel / CategoryViewModel / ViewModelBase / RelayCommand
├── Converters/        优先级色点 / 日期友好文本 / 格子时间(按日换算) 等
├── Views/             TaskEditDialog / CategoryManageDialog / CategoryOption
├── Themes/            Light.xaml / Dark.xaml（同名画刷键）/ Controls.xaml（隐式样式 + 侧栏、分段控件等具名样式）
├── MainWindow.xaml    列表 / 日历 / 回收站三态主界面
├── App.xaml(.cs)      组合根与生命周期（托盘常驻、退出落盘）
├── docs/screenshots/  README 配图（脱敏演示数据）
└── app.ico            应用图标（16–256 多尺寸）
```

## 技术要点

- **net48 WPF**，手写轻量 MVVM（`ViewModelBase` + `RelayCommand`），唯一 NuGet 依赖 `Newtonsoft.Json`
- 主题 = 同名画刷键双字典 + `MergedDictionaries[0]` 整槽替换，视图全 `DynamicResource`
- 列表排序/过滤走 `ICollectionView`（CustomSort + Filter）；日历直接遍历共享 VM 实例，勾选/编辑全视图免费同步
- 软删除 = `DeletedAt` 时间戳；提醒时刻 = 开始时间 -15min 或截止时间
- 自动化/无障碍友好：关键元素带 `AutomationProperties.Name/AutomationId`

## 已知边界

- 系统 MessageBox（确认框）为 Win32 原生浅色，不随主题
- 专注助手开启时提醒静默进通知中心
- v1 不做：拖拽改期、周视图、农历/节假日、单实例防双开、开机自启、窗口位置记忆

## 维护备忘（踩过的坑）

- WPF 的 Border/Grid 默认无 automation peer：UIA 名字要挂在 TextBlock/ListBoxItem 等有 peer 的元素上
- Popup 子内容在独立视觉树/HWND：模板内 DynamicResource 与视觉树遍历跨不过去，需经 `PART_Popup.Child` code-behind 赋样式
- 隐式 Window 样式可能不生效：窗口根显式声明 Background / TextElement.Foreground / 字体
- Win10 DWM 标题栏换色需 `SetWindowPos(FRAMECHANGED)` + `InvalidateRect/UpdateWindow` + `WM_NCACTIVATE` 强制完整重组
- net48 无 record/init/DateOnly/Range/x:Bind；含中文的 PowerShell 脚本需 UTF-8 BOM
- 依赖属性的本地值优先级高于 Style 触发器：要由 DataTrigger 控制的属性（如 Margin）默认值须写在 Style 里，不能直接写在元素上
