# Taskly 实机 UIA 自测指南（踩坑备忘）

> 供 AI 助手/后续会话执行「自己跑一遍实机测试」时直接调用，避免重踩本会话踩过的坑。
> 配套资产：`docs/uia-test/test.ps1` + `names.json`（47 项端到端回归，受 git 跟踪；运行时数据/截图在 gitignore 的 `obj/notetest/`）、`obj/shots/src`（数据重定向测试副本，本地按 §0 重建）。
> 推送流程另见 `GIT_PUSH_GUIDE.md`；README 截图重拍的安全做法同源（不碰真实 AppData）。

---

## 0. 安全前置（先读，避免污染用户数据）

1. **绝不直接跑真实 exe 做写操作测试**。套路：源码拷到 `obj/shots/src`，给副本 `Services/DataStore.cs` 打环境变量补丁后单独构建：
   - `RealDirectory => Environment.GetEnvironmentVariable("TASKLY_DATA_DIR") ?? %AppData%\Taskly`
   - `DemoDirectory => env 存在时 env + "-demo"`（**演示目录也要重定向**，否则演示切换会写真实 `TasklyDemo`）
   - 副本可另加 `TASKLY_SAVE_LOG` 保存/生命周期日志（SaveNotes 与 NoteService 各操作 append 一行：时间+目录+note id+首行），排查跨目录写穿时开。
2. **生产代码改动后同步副本**：只拷改动的生产文件过去，**不要覆盖副本的 DataStore.cs**（补丁在里面）。改完副本要重新 build。`App.xaml.cs` 的单实例逻辑无需补丁，直接同步生产版。
3. 测试前 `tasklist | grep -i taskly`：用户真实实例可能在跑 → 托盘图标同名会歧义；测试进程一律按 `Process.Path -eq 副本exe` 识别与清理，**不杀用户进程**。
4. 测试结束清理：只杀副本进程、收起托盘溢出区、删临时 ps1；用时间戳核对真实 `%AppData%\Taskly` 未被写入（用户自己手动试用留下的文件属正常，别误删）。
5. **副本按 TASKLY_DATA_DIR 单实例**（互斥体名含数据目录）：同一目录已有副本进程时再次启动只会唤醒旧进程并立即退出，test.ps1 的启动断言随之失败。跑前按 `Process.Path -eq 副本exe` 杀净残留并 `Wait-Process` 等其退出（主窗隐藏到托盘后 `CloseMainWindow` 不会退出，必须 `Stop-Process -Force`）。不同 TASKLY_DATA_DIR 之间互不阻塞；副本与用户真实实例因数据目录不同也互不阻塞。

## 1. PowerShell / bash 层（本会话最耗时的坑）

| 坑 | 现象 | 对策 |
|---|---|---|
| **PS 5.1 按 ANSI/GBK 读无 BOM 的 UTF-8 ps1** | 中文注释的 GBK 尾字节可能是 `0x5C`/`0x60`（反斜杠/反引号）→ 行 continuation 吞掉换行 → 报「意外的 `}`」且行号看似无辜 | **探针脚本只写 ASCII**；中文名字/文案放 `names.json`，`Get-Content -Raw -Encoding UTF8 \| ConvertFrom-Json` 读入。test.ps1 本体含中文注释、靠 **UTF-8 BOM** 保命：**Edit/Write 工具重写会丢 BOM，改完必须补**（`[IO.File]::WriteAllText($p,$c,(New-Object Text.UTF8Encoding $true))`） |
| **PS 5.1 `ConvertFrom-Json` 顶层数组作单个对象输出** | 探针里 `@(Get-Content \| ConvertFrom-Json)` 双层包裹 → `.Count` 恒 1、`[0].prop` 成员枚举成数组 → `-match` 返回 Object[] 报「无法转 Boolean」 | 直接读 json 别套 `@()`（`$x = Get-Content \| ConvertFrom-Json` 即内层数组）；回归 `Tasks/Notes` 函数没炸是因为**函数输出会再 unroll 一层**把外包裹剥掉——别照抄到探针 |
| **IEX 复用 test.ps1 函数段** | `Invoke-Expression $head` 报「Path 空字符串」且行号指向 IEX 行 | IEX 无脚本上下文 → head 里 `Join-Path $PSScriptRoot 'names.json'` 的 `$PSScriptRoot` 为空；先 `$head.Replace('$PSScriptRoot', "'<绝对目录>'")` 再 IEX |
| bash 内联 `powershell -Command "...$_..."` | `$_`/`$z`/反引号被 bash 展开吃掉 → 解析错误 | 一律 Write 成 ps1 再 `-File` 执行 |
| 控制台中文乱码 | 输出 `ǩ` 等 | 只是 codepage 问题，**不是数据坏**；比对用 hex 码点（`'{0:x4}' -f [int]$_`）或读文件 |
| `Add-Type -Path xxx.exe` | 报「不支持 .EXE 扩展名」 | `[Reflection.Assembly]::LoadFrom()`（先 Load Newtonsoft 再 Load exe） |
| 无头环境无消息泵 | `RequestSave*` 的 DispatcherTimer 永不 tick | 无头校验只走 `SaveNotes/SaveTasks/Flush` 立即路径 |
| scriptblock 里用脚本级类型变量静态访问（`$TS::Descendants`） | 经 helper 函数 `& $fn` 调用时偶发解析为 null → 「scope 值 null」 | scriptblock 内一律写全类型字面量 `[System.Windows.Automation.TreeScope]::Descendants` |

## 2. UIA 元素定位坑

- **Border/Grid 无 automation peer**：Name 挂在 TextBlock/Button/CheckBox 等有 peer 的元素上（仓库 XAML 已照做）。
- **TogglePattern 不触发 ButtonBase.Click**：ToggleButton、开弹层的按钮用**真实鼠标点击**（SetCursorPos + mouse_event）；普通 WPF Button 的 InvokePattern 可用。
- **Popup（StaysOpen=False）**：focus 变化/外部点击即关；截图用静默 CopyFromScreen（不做 SetFocus）；开弹层走 Click handler 而非 IsChecked 绑 IsOpen。
- **模态期间弹层 HWND 可能仍 visible**（模态自己的消息泵不处理 WPF 异步关闭）→ 同名搜索会命中弹层行而非对话框（见下条同名坑）。
- **同名陷阱（本会话三连）**：
  1. 主窗口 Title == 托盘 tooltip 文本（`Taskly - 个人待办`）→ root 按 Name 搜会命中主窗口；
  2. 侧栏「便签」按钮 Name == 托盘子菜单项 Name；
  3. 弹层行删除按钮 Name == MessageBox 标题（`删除便签`）。
  对策：按 ControlType/ClassName/HWND 范围约束（托盘菜单只搜 `WindowsForms10*` 窗口；MessageBox 只认 `#32770`）。
- **Win32 MessageBox**：类 `#32770`；按钮 UIA ControlType 是 **Pane**（ClassName=Button）、**不支持 InvokePattern** → `FindAll(TrueCondition)` 后按 `ClassName -eq 'Button'` 挑，再真实鼠标点击；Yes 文案随 **OS 语言**（`是(Y)` / `Yes`），两者都匹配。
- **父树 FindFirst 拿到的元素是代理**：对其 FindAll 可能返回空 → 用 `EnumWindows` 找进程顶层 HWND，`AutomationElement.FromHandle(该hwnd)` 取根再搜（MessageBox/菜单/弹层都适用）。
- **演示切换（DataContext 重建）后弹层 HWND 对 UIA 不可见**但渲染完全正常 → 别死磕 UIA：改走托盘子菜单标题断言 + 截图目检双证。
- **自绘标题栏（WindowChrome）三坑**：① caption 内按钮必须 `WindowChrome.IsHitTestVisibleInChrome="True"`，否则点击被拖动区吞掉；② `SystemCommands.Minimize/CloseWindowCommand` 绑定在本环境不触发（原因未明），改 code-behind Click handler 确定性执行；③ 关闭=隐藏到托盘后，**Win32 ShowWindow 覆盖不了 WPF Visibility.Hidden**（SW_RESTORE/SW_SHOW 都无效或不等价），恢复必须走应用自身路径（托盘单击 → `window.Show()`）。
- **FlattenLists 活集合枚举崩溃（用户报「点不开便签」的真因）**：压平老 RTF 的 WPF List 时，移动 Inlines 会触发 WPF 内部规范化改写 `li.Blocks`，直接 `foreach (var b in li.Blocks)` 抛「集合被修改」→ 开窗即崩。**doc.Blocks / ListItems / li.Blocks 一律先 `.ToList()` 快照再操作**。复现法：raw-copy 真实 notes.json 到测试数据目录（**别用 ConvertTo-Json 重序列化**：单条会输出对象而非数组 → JsonStorage 走损坏备份+空列表，弹层空态假象）。
- **探针自身三坑**：① PS 5.1 读无 BOM ps1 按 ANSI → 脚本内中文字面量（如窗口名「便签」） garbled 比较恒假 → 定位一律用 ASCII AutomationId；② owned 窗口（弹层/便签窗）**不在 UIA root children**，须 EnumWindows 按 pid 枚举；③ 行标题期望值须用 `DisplayTitle()` 口径（显式标题优先于首行），别拿正文首行当期望。
- **RichTextBox 六坑**：① 无 ValuePattern → 输入走 `Set-Clipboard` + 聚焦 + `^a^v`，读走 TextPattern 或 json 纯文本投影；② **WPF List 不可用**：默认缩进过深（标记~75px）、MarkerOffset+段落边距组合弄丢标记、负边距直接布局崩溃 → 项目符号改**文本前缀「• 」实现**（缩进天然贴左=Win10 口径），老 RTF 里的 List 加载时压平为前缀段落；前缀 Run 须继承段首格式（否则加粗选区插裸前缀变混合、回显误灭）；③ `EditingCommands` 无 ToggleStrikethrough → 手动增删 TextDecorations（保留下划线）；④ Command 与 Click 先后不可靠 → 格式开关统一 code-behind Click；⑤ 文档首尾 TextPointer 的 `.Paragraph` 为 null（落在块间）→ `GetAdjacentElement(Backward/Forward)` 兜底；⑥ 全文 `TextRange.Text` 带尾 `\r\n` → 投影 `TrimEnd('\n')`；RTF 为 ASCII+\u 转义 JSON 安全；混合选区 GetPropertyValue 返回 UnsetValue → 回显视为未开启。
- **图标裁切**：`SidebarIconBaseStyle` 是 `Stretch=None`、路径坐标绝对值（垃圾桶到 13+描边≈13.75）；Path 布局槽小于坐标范围即裁切（12×12 槽垃圾桶只显示一半，用户截图报过）。槽须 ≥ 坐标最大值+描边/2（垃圾桶 14×14）；改图标尺寸先核 Data 坐标范围。目检截图时留意小图标完整性。
- **空 ItemsControl 无 UIA 实体**：断言折叠/展开别拿空列表的 AutomationId 当代理（展开态也不在树里）；用空态文案或行标题当代理。
- **x:Name ≠ AutomationId**：显式 `AutomationProperties.AutomationId` 会覆盖 x:Name 默认提供的 automation id（月份范围按钮 x:Name=MonthMenuToggle 但 AutomationId=MonthNavMenu）。定位一律用显式声明的 id；拿到 null 元素别点——PS 默认 null 属性访问不报错，`[int]$null` = 0 会静默点 (0,0)，整条链路假失败。
- **TextBlock 多 Run 的 UIA Name**：显式 `AutomationProperties.Name` 覆盖文本内容（分数块曾挂 Name=今日完成进度 导致读不到数字）；不挂时 Name = 各 Run 文本拼接且 **Run 间再插一个空格**（「5  /  11」双空格）；断言分数按双空格格式或去空格比较。TextBlock 不支持 TextPattern（GetCurrentPattern 直接抛 InvalidOperationException）。
- **RichTextBox 前景必须显式主题化**：默认样式把 Foreground 锁系统黑、阻断窗口 `TextElement.Foreground` 继承（浅色黑≈正文色未暴露，深色=黑字黑底，用户报过编辑对话框备注）；`FormatEditor.EditorBox` 显式 `PrimaryTextBrush`，便签与对话框同修。**二层坑**：RTF 的 `\cf0`+colortbl 会被读成 run 级**显式黑字**（本地值压过控件前景色，纯文本便签不暴露、带 RTF 便签仍黑）→ `FormatEditor.Load` RTF 路径 `StripEmbeddedForeground` 清各级本地 Foreground（v1 无字色功能，嵌入色恒为痕迹）。带 RTF 便签测试数据：`obj/notetest/assemble-note.ps1` + `rtf-payload.txt`（**勿用 ConvertTo-Json 拼 notes.json**：单元素变对象、数组包 value 壳，JsonStorage 读成空 Note 行名回退「新便签」假象）。
- **探针双坑（本会话）**：① `ControlType` **没有 TextBlock 字段**（正确是 `Text`；按 TextBlock 定位用 ClassName 字符串或 ControlType.Text），写错条件值为 null 恒不命中且 PS 不报错；② 多显示器异缩放下合成点击被 DPI 虚拟化打偏、新窗口跟随鼠标所在显示器落位——操作前 `SetWindowPos` 把主窗钉回主显示器再点。
- **托盘菜单验证改无头打法**（`obj/notetest/shot-tray-headless.ps1`，本地资产）：溢出区盲扫会反复右键到别家图标（NVIDIA 等，用户投诉过桌面乱弹菜单）——改为反射加载副本 exe：`TrayService` 五 Action 构造 → `Initialize()` → `SetNoteMenu` 注 provider（**scriptblock 转 Func 返回 List 必须一元逗号包裹**防 unroll）→ 反射 `_notifyIcon.ContextMenuStrip` → `menu.Show(x,y)` 触发 Opening → `ShowDropDown()` + **真实鼠标 hover** 出选中态（`Select()` 在非激活菜单不渲染）→ 截 union 矩形 → `Dispose()`。深色设置走 `ThemeService.Current` 的**私有 setter 反射**（无 WPF Application 不能 Apply）。选中底色像素对账比目检小图可靠。
- **托盘子菜单深色两坑（已修）**：① `ToolStripMenuItem.DropDown` 不继承主菜单 ForeColor（默认系统黑）→ Opening 里显式同步 DropDown.ForeColor + 逐子项；② 色表选中渐变路径实测不生效（深色仍默认浅蓝）→ `ThemeMenuRenderer` 子类 override `OnRenderMenuItemBackground` 自绘选中/按下底。DropDown 的 Renderer 用**独立实例**勿共享主菜单实例。
- **RichTextBox 的 ClassName ≠ TextBox**：备注换 RichTextBox 后 `FindAll(ClassName='TextBox')` 索引漂移（旧 `[1]` 变时间输入框）→ 一律按 AutomationId 定位（`TaskTitleBox`/`TaskNotesBox`）+ TextPattern 读。
- **共用控件双身份**：格式编辑器抽为 `Views/FormatEditor`（便签窗+任务编辑框共用），身份由宿主 code-behind 设（`NoteTextBox`/便签内容 vs `TaskNotesBox`/任务备注）；`FmtBold` 等开关 AutomationId 两窗同名 → 搜索必须限定窗口子树。抽控件后旧断言全绿是重构安全网。
- **双击卡片开编辑**：卡片标题 TextBlock 与完成 CheckBox 同名（都=任务标题）→ 按 `ClassName -eq 'TextBlock'` 过滤；两次真实点击间隔 ~90ms 触发 Border 的 `MouseBinding LeftDoubleClick`。
- **混合选区回显为 Off 是设计**：全选跨加粗+非加粗段 → `GetPropertyValue` UnsetValue → 开关 Off；断言加粗回显要**只选目标段**（`^{HOME}` + `+{DOWN}`），别全选后期望 On。
- **可缩放对话框布局模式**（TaskEditDialog 现状）：`ResizeMode=CanResize` + 固定初始 Height（**别用 SizeToContent**，与手动缩放冲突）；DockPanel 按钮 dock 底恒可见；ScrollViewer 包内容 Grid，**Grid MinHeight 绑 ScrollViewer.ViewportHeight**、备注区星号行 → 够高时拉伸吃剩余空间、太矮时整体滚动不裁按钮。回归用 SetWindowPos 拖高 160px 断言备注区 BoundingRectangle 跟随长高。
- **推送刷新的订阅时机**：列表刷新从拉（打开时重建）改推（service 事件）时，**service 必须先于 VM 构造创建**，否则订阅静默落空、列表恒空且无任何报错。本会话 NoteService 原在 OnStartup 主窗之后创建，移到主窗前才修复。便签列表形态历经 弹层→侧栏内联分组→**标题栏按钮下拉弹层（现状）**；「残留弹层旧行闭包」坑适用于任何 StaysOpen=False 弹层（含现便签弹层与月份菜单）：测试开弹层前先 Esc 清残留；行点击开窗同时收弹层（回归断言锁定）。

## 3. 托盘（Win10 19045 本机特性，最绕的一段）

- **托盘工具栏子节点不暴露给 UIA**（可见区与溢出区的 ToolbarWindow32 都 children=0）；**hover 也不出 tooltip**（本机疑似第三方 shell 改造，root 有 SOUIHOST 窗口）→ tooltip 扫描法无效。
- 溢出开关 = `TrayNotifyWnd` 下**空名字、class=Button 的 Pane**；class=TrayButton 的两个 Pane 是「任务视图」「操作中心」，别点错。
- 可行打法（test.ps1 `Open-TrayMenu`）：
  1. 开溢出（chevron）；
  2. 溢出区网格逐格**右键**（pitch≈32、offset≈16；可见区 pitch≈24），每格后检测**自家菜单**：`WindowsForms10*` HWND 里含已知菜单项名；
  3. 命中即缓存坐标复用；点错别家菜单用 Esc 关。
- **点溢出区图标后溢出面板会关闭** → 缓存坐标下次右键落空：右键后先验证菜单出现，没出现就重开溢出再试原坐标，仍失败才全量重扫。
- **右键扫描的安全约束（用户投诉过桌面右键菜单乱弹）**：Esc 关别家菜单时会**连溢出面板一起关**，下一格右键就落桌面/任务栏 → 弹桌面右键菜单。约束：每次右键前 `Ensure-Overflow` 确认面板开着，且坐标落在溢出工具栏矩形内（缓存坐标也要复核）；只扫溢出区格子，不扫可见任务栏区。
- 子菜单展开用 ExpandCollapsePattern（失败 fallback 点击）；展开+UIA 树刷新可能慢 → 等待 ≥5s 并重试 Expand。
- 退出落盘（Flush）验证要在 **800ms 防抖窗口内**完成「SetValue→右键→点退出」：用缓存坐标快路径（~350ms）；慢路径只证明退出、不证明 Flush。

## 4. 时序 / 几何 / 截图

- 防抖 800ms：编辑后等 ≥1s 再读 json 断言。
- 前台锁：`SetForegroundWindow` 可能被拒 → UIA `SetFocus()` + `GetForegroundWindow` 校验后再 CopyFromScreen；截完把鼠标移开避免 hover/tooltip 入镜。
- DPI：PS 侧 `SetProcessDPIAware()`；WPF 存的是 DIP，与 SetWindowPos 的像素比较要除 `Graphics.DpiX/96`。
- 置顶断言：`GetWindowLong(hwnd, -20) & 0x8`。
- **截图逐张目检**（历史教训：漏复核被用户发现）；Read 每张 PNG 确认渲染而非只看断言。
- 环境偶发干扰（用户动鼠标/ shell 慢）会造成 tray 链路偶发失败：失败先复跑一次再定性，别急着改生产代码。**回归必须在机器空闲时跑**：用户真实鼠标/键盘会干扰合成点击（实测 caption-min-restore 连挂两轮、空闲复跑 43/43 全绿；Invoke 路径不受影响可作对照）。

## 5. 回归资产与运行方式

```bash
# 47 项端到端（caption 三键/下拉/编辑/标题/格式五开关/置顶/几何/关开还原/转任务两路+RTF 携带/任务备注五开关与持久化/删除确认/托盘子菜单/演示切换/主题/关闭隐藏/退出Flush）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File docs\uia-test\test.ps1
# 期望尾行 FAILS=0；截图在 obj/notetest/out/，逐张 Read 目检
# 今日进度卡 13 项专项（今天态进出显隐/分数与剩余逾期对 JSON/稳定分母/优先级联动/深色/真实目录零写）：
powershell.exe -NoProfile -ExecutionPolicy Bypass -File docs\uia-test\test-today-progress.ps1
# 跨目录写穿排查：设 TASKLY_SAVE_LOG 后看 savelog.txt（data 与 data-demo 的 SAVE/TEXT/OPEN/CREATE 应完全隔离）
# 老 List RTF 复现（本地探针，只读真实数据）：obj/notetest/probe17.ps1 raw-copy 真实 notes.json → probe18.ps1 点行开窗断言
```

- 阶段：S1 **caption 三键**（最小化→恢复/最大化切换/关闭隐藏留到 S12b 托盘单击恢复）+ 空下拉 → S2 新建+编辑+标题 → S2b **格式五开关**（全选→加粗/删除线/项目符号前缀，RTF 控制字+前缀投影+回显断言）→ S3 置顶 → S4 几何 → S5 关窗保留 → S6 开下拉**点行标题**再开还原（全选后读加粗回显）→ S7 转任务勾删（**RTF 携带断言**）→ S7b **任务备注格式**（双击卡片开编辑→**拖高窗口断言备注区拉伸**→加粗回显→加倾斜保存→再开验持久化→取消；纯文本转任务断言 NotesRtf=null）→ S8 转任务保留 → S9 下拉**行内垃圾桶**删除确认 → S10 托盘子菜单 → S11 演示切换（**caption 徽标计数**断言，弹层换 DataContext 后 UIA 失明）→ S12 深色+caption 截图+托盘子菜单开「新便签」 → S12b 关闭隐藏→托盘单击恢复 → S13 退出 Flush。
- 演示种子格式示例验证法（临时探针，跑完删）：IEX 复用 test.ps1 函数段（§1 的 `$PSScriptRoot` 替换）→ 托盘加载演示 → 读 `<data>-demo/tasks.json` 首条断言 RTF/前缀投影 → 双击教程卡片开编辑 → `^{HOME}`+`+{DOWN}` 只选首段读加粗回显 → 截图目检 → 取消、杀副本进程。
- 无头快速校验（存储/种子/DisplayTitle 回退链）：LoadFrom 编译产物 + 临时目录，断言 roundtrip、null 键省略、损坏备份、种子幂等、截断与回退。
- README 图 11 重拍（本地资产不入 git）：`obj/shots/data-11/`（按图 01/11 反推重建的脱敏数据：同标题/分类/绝对日期，14 任务+1 回收站）+ `obj/notetest/shot-11.ps1` 套路（进今天态→开月份菜单→前台激活→鼠标移开→截窗矩形）。丢失时按图 01 行内容重建；今日账本口径下卡与列表完全镜像（分母=行数、分子=勾选数），data-11 的模型评审 completedAt 设为重拍当日以演示「过期但今天完成」沉底。
- 副本与生产的差异清单（保持最小）：DataStore 环境变量重定向 + 可选保存日志；NoteService 可选生命周期日志。其余文件与生产一致。

## 6. 症状速查

| 症状 | 真因 | 解法 |
|---|---|---|
| ps1 报「意外的 }」行号无辜 | 中文注释 GBK 尾字节 continuation | 脚本 ASCII 化，中文进 json |
| 「scope 值 null」 | scriptblock 内类型变量静态访问 | 全类型字面量 |
| MessageBox 按钮找不到/Invoke 报不支持 | ControlType=Pane、无 InvokePattern | TrueCondition+ClassName 挑+鼠标点 |
| 确认框「找到了」但按钮列表空 | 父树代理元素 / 命中弹层同名行 | 自有 HWND 取根 + #32770 约束 |
| 托盘搜索命中主窗口 | Title==tooltip 同名 | ControlType/菜单 HWND 约束 |
| 托盘菜单时灵时不灵 | 溢出面板点图标即关 / 子菜单刷新慢 | 验证+重开溢出重试；等待≥5s |
| 演示切换后弹层搜不到 | UIA 对换 DataContext 后的弹层 HWND 失明 | 托盘标题断言+截图双证 |
| 演示目录混入真实文本 | 测试点到残留弹层旧行（旧 service 闭包） | 开弹层前 Esc；应用侧无需改 |
| 几何断言差一个比例 | DPI DIP vs 像素 | 除 DpiX/96 |
| 对话框备注读到空/时间字段 | RichTextBox ClassName≠TextBox，FindAll 索引漂移 | AutomationId 定位 + TextPattern |
| 探针 json `.Count` 恒 1、属性变数组 | PS5.1 ConvertFrom-Json 单对象 + `@()` 双层包裹 | 直接读不套 `@()` |
| IEX 复用脚本报「Path 空字符串」 | IEX 无脚本上下文，`$PSScriptRoot` 空 | head 内替换为字面绝对路径 |
| 改完 ps1 全文件报「意外的 }」 | Edit/Write 重写丢 UTF-8 BOM | 补 BOM 再跑 |
| 全选后加粗回显 Off 以为坏了 | 混合选区=UnsetValue=Off（设计） | 只选目标段再断言 |
