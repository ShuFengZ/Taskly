# 推送到 GitHub 操作指南

> 本文档供 AI 助手（或其他工具）在执行「提交并推送到 GitHub」任务时直接调用。
> 目标仓库：`https://github.com/ShuFengZ/Taskly.git`
> 默认分支：`main`
> 项目路径：`D:\CSharpForAutoCAD\Taskly`

---

## 0. 关键前置知识（必读，避免踩坑）

本项目历史上踩过以下坑，**必须**遵守：

1. **git 可用性**：本项目会话通常运行在 Git Bash（bash）中，`git` 直接可用，无需额外配置 PATH。若在 PowerShell 中遇到 `git` 无法识别，先执行：
   ```powershell
   $env:Path += ";C:\Program Files\Git\bin;C:\Program Files\Git\cmd"
   ```
2. **中文提交信息**：本项目的 bash 会话中 `git commit -m "中文信息"` 实测可靠（仓库历史提交均为正确中文）。若某次会话出现乱码（`鍙` 等），改用唯一可靠方案：用写文件工具把中文提交信息写入临时文件（保证 UTF-8），再 `git commit -F 临时文件`，用完立即删除。
3. **暂存方式**：优先 `git add -u`（只暂存已跟踪文件的改动）或 `git add 指定文件`。`obj/`、`dist/`、`bin/` 均已被 `.gitignore` 排除，误提交风险低，但临时验证副本（如 `obj/uicheck/`）习惯上应清理后再提交。
4. **远程可能已同步**：先查 `git status`。如果工作树干净、本地与 `origin/main` 同步，说明改动已推送，**不要重复提交**，直接告知用户。
5. **运行中的实例会锁定 exe**：用户经常开着 Taskly。`dotnet build` 若报 MSB3021 / MSB3027（`bin\...\Taskly.exe` 被占用），说明编译本身已通过、只是无法覆盖输出——**不要杀用户的进程**。验证编译可输出到临时目录：
   ```powershell
   $out = "D:\CSharpForAutoCAD\Taskly\obj\_build_check"
   dotnet build Taskly.csproj -c Debug -v q --nologo -p:OutputPath=$out -p:AppendTargetFrameworkToOutputPath=false
   Remove-Item -Recurse -Force $out
   ```
   或等用户从托盘退出后再重试主构建。
6. **dist 重打包的两个坑**（UI 改动推送时按用户要求一并重打 dist 包）：
   - **命名带时间戳**：`dist\Taskly-yyyyMMdd-HHmm.zip`，每次打包都是独立产物，**不覆盖旧包**（可随时拿前一个 zip 回退）。本地文件名与 Release 资产名无关——上传时资产名仍用 `Taskly.zip`（README 直链 `releases/latest/download/Taskly.zip` 依赖它）。
   - `Compress-Archive` 对**正在运行的 exe/dll 是独占读**，会失败；且 `-Force` 会**先删旧 zip**，失败后旧包就没了。可靠流程：先用 `Copy-Item`（读共享，可拷贝运行中的文件）把三件套拷到暂存目录，再从暂存目录压缩；不加 `-Force`，同一分钟内重打会报错而不是悄悄覆盖：
     ```powershell
     $stage = "D:\CSharpForAutoCAD\Taskly\obj\zipstage"
     Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
     New-Item -ItemType Directory -Path $stage | Out-Null
     Copy-Item "bin\Release\net48\Taskly.exe","bin\Release\net48\Newtonsoft.Json.dll","bin\Release\net48\Taskly.exe.config" $stage
     $zip = "dist\Taskly-{0}.zip" -f (Get-Date -Format "yyyyMMdd-HHmm")
     Compress-Archive -Path "$stage\*" -DestinationPath $zip
     Remove-Item $stage -Recurse -Force
     ```
   - zip 须由 **Release** 输出打包（`dotnet build Taskly.csproj -c Release`），三件套即可：`Taskly.exe` + `Newtonsoft.Json.dll` + `Taskly.exe.config`。
7. **push 时凭据警告无害**：输出中可能出现 `git-credential-manager.exe: No such file or directory`（WorkBuddy 便携 Git 自带的 GCM 路径失效），凭据会从其他途径取得，**推送本身成功**，不用处理；除非用户要求修复 `credential.helper` 配置。
8. **提交信息尾部**：按本仓库惯例，提交信息末尾加：
   ```
   Co-Authored-By: Claude <noreply@anthropic.com>
   ```

---

## 1. 标准推送流程

### 步骤 1：检查状态

```bash
cd "D:\CSharpForAutoCAD\Taskly" && git status --short && git status -sb | head -2
```

处理分支情况：
- **无输出且 `## main...origin/main` 无 ahead/behind** → 已全部推送，告知用户"无需重复操作"并结束。
- **有 `M` / `??` 条目** → 继续步骤 2。
- **`## main...origin/main [ahead N]`** → 本地有未推送提交，直接跳到步骤 4（push）。

### 步骤 2：组织提交信息

中文提交信息，首行为一句话摘要（本项目惯例：中文、无前缀），空一行后列要点。写入方式见前置知识第 2 条。

### 步骤 3：暂存并提交

```bash
cd "D:\CSharpForAutoCAD\Taskly" && git add -u && git commit -m "提交标题

- 要点一
- 要点二

Co-Authored-By: Claude <noreply@anthropic.com>"
```

> 新增文件（如新截图、新源文件）`git add -u` 不会包含，需 `git add <文件>` 显式加入。

### 步骤 4：推送

```bash
cd "D:\CSharpForAutoCAD\Taskly" && git push
```

如果 push 被拒（`! [rejected]` / non-fast-forward）：
```bash
git pull --rebase
git push
```
> 除非明确必要，不要用 `git push --force`。修正已推送的提交信息用 `git commit --amend` + `git push --force-with-lease`。

### 步骤 5：验证

```bash
cd "D:\CSharpForAutoCAD\Taskly" && git --no-pager log -1 --pretty=format:'%h %s' && echo "" && git status -sb | head -2
```

确认：
- 提交信息显示为**正确中文**（不是乱码）。
- 工作树干净、与 `origin/main` 同步。
- 输出给用户：提交哈希、提交信息、涉及文件数、推送区间（如 `ff6a6b8..72eae00 main -> main`）。

### 步骤 6（按需）：UI 改动时重打 dist 包

界面有改动的提交，推送后按前置知识第 6 条流程重打 dist 包（`dist\Taskly-yyyyMMdd-HHmm.zip`，不覆盖旧包），并向用户报告包名与包内三件套的大小。`dist/` 不入 git，zip 无需提交。

---

## 2. 常见问题排查

| 现象 | 原因 | 解决 |
|------|------|------|
| `git` 无法识别 | PowerShell 会话未加载 PATH | `$env:Path += ";C:\Program Files\Git\bin;C:\Program Files\Git\cmd"` |
| 提交信息乱码（`鍙` 等） | 命令行传中文被损坏 | 写 UTF-8 临时文件 + `git commit -F`，用完删除 |
| 编译报 MSB3021 / MSB3027 exe 被占用 | 用户正运行 Taskly 锁住 `bin` 输出 | 不要杀进程；用 `-p:OutputPath=临时目录` 验证编译，或等用户退出后重试 |
| `Compress-Archive` 失败且旧 zip 消失 | 独占读运行中的 exe + `-Force` 先删旧包 | 按"暂存目录 Copy-Item → 压缩"流程重打（前置知识第 6 条） |
| push 输出 git-credential-manager 报错 | WorkBuddy 便携 Git 的 GCM 路径失效 | 无害，推送已成功；除非用户要求修复 credential.helper |
| 工作树干净但用户要求推送 | 改动已提交并推送 | 查 `git log origin/main`，告知无需重复推送 |
| push 被拒 non-fast-forward | 远程有新提交 | `git pull --rebase` 后重试 push |
| 新加的文件没进提交 | 只用了 `git add -u` | 对新文件显式 `git add <文件>` 后 amend 或补提交 |

---

## 3. 一次性模板（复制即用）

```bash
# 1. 状态检查
cd "D:\CSharpForAutoCAD\Taskly" && git status --short && git status -sb | head -2

# 2. 暂存（新文件需显式 add）
git add -u

# 3. 提交 + 推送（若中文乱码改用 commit -F 临时文件）
git commit -m "提交标题

- 要点

Co-Authored-By: Claude <noreply@anthropic.com>" && git push

# 4. 验证
git --no-pager log -1 --pretty=format:'%h %s' && echo "" && git status -sb | head -2
```

---

## 4. 项目 git 配置备忘

- 全局用户名 / 邮箱：以 `git config user.name` / `git config user.email` 为准（不在文档中记录，避免公开仓库暴露个人信息）
- 远程：`origin` = `https://github.com/ShuFengZ/Taskly.git`
- 本地分支 `main` 跟踪 `origin/main`
- `.gitignore` 已忽略：`bin/`、`obj/`、`dist/`、`.vs/`、`.idea/`、`.vscode/`、`packages/`、`*.log` 等
- 仓库跟踪内容：全部源码（`Models/`、`ViewModels/`、`Views/`、`Services/`、`Converters/`、`Themes/`）、`MainWindow.xaml(.cs)`、`App.xaml(.cs)`、`app.ico`、`Taskly.csproj`、`Taskly.sln`、`README.md`、`GIT_PUSH_GUIDE.md`、`docs/screenshots/`（九张 README 截图）
- `dist\Taskly-yyyyMMdd-HHmm.zip` 是本地发布包（时间戳命名、不覆盖旧包），**不入 git**；UI 改动推送时用 Release 输出重打（见前置知识第 6 条）
- README 截图重拍有安全流程：`obj/uicheck` 临时副本 + `TASKLY_DATA_DIR` 环境变量重定向 + 脱敏演示数据，**绝不碰 `%AppData%\Taskly` 真实数据**；含中文的 PowerShell 脚本须保存为 UTF-8 **带 BOM**（PS 5.1 无 BOM 会按 ANSI 读出乱码）

---

## 5. 发版流程（tag + Release + 上传 zip；本机无 gh 时的 API 路线）

实测本机 **gh 未安装**、bash 的 curl 对 GitHub TLS 握手失败（exit 35）；git 自带 TLS 与 PowerShell .NET TLS 均通。可用路线（脚本范本 `obj/notetest/release-upload.ps1`，本地资产）：

1. 版本号看远程：`Invoke-RestMethod https://api.github.com/repos/ShuFengZ/Taskly/releases`（公开可读）。README 提到的 v1.1 曾长期未发版，打 tag 前先核对远程 tags/releases。
2. `git tag -a v1.x -m "Taskly v1.x" && git push origin v1.x`。
3. 凭据：用户级 `credential.helper` 指向失效的便携 GCM，但 git 会回退系统级真 `manager`（Windows 凭据管理器）——`"protocol=https`nhost=github.com`n`n" | git credential fill`（设 `GIT_TERMINAL_PROMPT=0`）可静默取到 push 同款 token；**token 全程不回显**。
4. `Invoke-RestMethod -Method Post .../releases`，headers 带 `Authorization: token …`、`Accept: application/vnd.github+json`、**User-Agent 必填**；body 用 UTF8 字节 + `application/json; charset=utf-8`。
5. **坑**：`Get-Content -Raw` 返回的字符串带 PSPath 等元数据，`ConvertTo-Json` 会把 body 序列化成对象 → GitHub 422；先 `[string]` 强转剥元数据。422 详情在 `$_.ErrorDetails.Message`（Response 流已被读空）。
6. 上传：响应 `upload_url` 去掉 `{?name,label}` 后 `?name=Taskly.zip`（资产名固定，本地包名带时间戳），`-Method Post -InFile dist\Taskly-<yyyyMMdd-HHmm>.zip -ContentType application/zip`。
7. 验证：`releases/latest` 的 tag/assets；README 直链 `releases/latest/download/Taskly.zip` 用 `Invoke-WebRequest -Method Head` 应 200 且 Content-Length 等于 zip 字节数；release 正文落盘 Read 核对中文（控制台码页乱码是显示问题）。
