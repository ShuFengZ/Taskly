$ErrorActionPreference = 'Stop'
$root = 'D:\CSharpForAutoCAD\Taskly'
$exe = Join-Path $root 'obj\shots\src\bin\Debug\net48\Taskly.exe'
$work = Join-Path $root 'obj\notetest'
$data = Join-Path $work 'data'
$out = Join-Path $work 'out'
New-Item -ItemType Directory -Force -Path $data, $out | Out-Null
if (Test-Path $data) { Remove-Item (Join-Path $data '*') -Recurse -Force -ErrorAction SilentlyContinue }
$env:TASKLY_DATA_DIR = $data
$env:TASKLY_SAVE_LOG = (Join-Path $work 'savelog.txt')
if (Test-Path $env:TASKLY_SAVE_LOG) { Remove-Item $env:TASKLY_SAVE_LOG -Force }
$N = Get-Content (Join-Path $PSScriptRoot 'names.json') -Raw -Encoding UTF8 | ConvertFrom-Json

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class Win {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int index);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  public static List<IntPtr> WindowsOf(uint pid) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h)) list.Add(h); return true; }, IntPtr.Zero);
    return list;
  }
}
"@
[Win]::SetProcessDPIAware() | Out-Null
$g0 = [System.Drawing.Graphics]::FromHwnd([IntPtr]::Zero)
$scale = $g0.DpiX / 96.0
$g0.Dispose()

$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
function Cond-Id([string]$id) { New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id) }
function Cond-Name([string]$n) { New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $n) }
function Cond-Class([string]$c) { New-Object System.Windows.Automation.PropertyCondition($AE::ClassNameProperty, $c) }
function Find-In($el, $cond) {
  if ($null -eq $el) { return $null }
  $el.FindFirst([System.Windows.Automation.TreeScope]::Subtree, $cond)
}
function Proc { Get-Process Taskly -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Select-Object -First 1 }
function Proc-Elements {
  $p = Proc; if (-not $p) { return @() }
  $els = @()
  foreach ($h in [Win]::WindowsOf([uint32]$p.Id)) { $els += $AE::FromHandle($h) }
  return $els
}
function Wait-El([scriptblock]$fn, [int]$ms = 6000) {
  $deadline = (Get-Date).AddMilliseconds($ms)
  while ((Get-Date) -lt $deadline) {
    $r = & $fn
    if ($r) { return $r }
    Start-Sleep -Milliseconds 250
  }
  return $null
}
function Find-Any([scriptblock]$cond) { foreach ($e in Proc-Elements) { $r = Find-In $e (& $cond); if ($r) { return $r } } return $null }
function Click-Point($el) {
  $r = $el.Current.BoundingRectangle
  if ($r.Width -le 0 -or $r.Height -le 0) { $r = $el.GetClickablePoint(); return @{ X = $r.X; Y = $r.Y } }
  return @{ X = $r.X + $r.Width / 2; Y = $r.Y + $r.Height / 2 }
}
function Click-El($el) {
  if ($null -eq $el) { 'WARN click null'; return }
  $pt = Click-Point $el
  [Win]::SetCursorPos([int]$pt.X, [int]$pt.Y) | Out-Null
  Start-Sleep -Milliseconds 120
  [Win]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 350
}
function Click-Quick($el) {
  $pt = Click-Point $el
  [Win]::SetCursorPos([int]$pt.X, [int]$pt.Y) | Out-Null
  [Win]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
}
function Double-Click($el) {
  $pt = Click-Point $el
  [Win]::SetCursorPos([int]$pt.X, [int]$pt.Y) | Out-Null
  Start-Sleep -Milliseconds 120
  [Win]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 90
  [Win]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 500
}
function Edit-Dialog([string]$title) { Wait-El { foreach ($e in Proc-Elements) { if ($e.Current.Name -eq $title) { return $e } } } }
function Task-Notes-Text($dlg) {
  $tp = (Find-In $dlg (Cond-Id 'TaskNotesBox')).GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
  $tp.DocumentRange.GetText(-1).Replace("`r`n", "`n").TrimEnd("`n")
}
function Toggle-On($el) {
  $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On
}
function Invoke-El($el) {
  if ($null -eq $el) { 'WARN invoke null'; return }
  $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  Start-Sleep -Milliseconds 350
}
function Hwnd-Of([scriptblock]$cond) {
  $p = Proc; if (-not $p) { return [IntPtr]::Zero }
  foreach ($h in [Win]::WindowsOf([uint32]$p.Id)) {
    $e = $AE::FromHandle($h)
    if (Find-In $e (& $cond)) { return $h }
  }
  return [IntPtr]::Zero
}
function Hwnd-Of-Class([string]$prefix, [scriptblock]$cond) {
  $p = Proc; if (-not $p) { return [IntPtr]::Zero }
  foreach ($h in [Win]::WindowsOf([uint32]$p.Id)) {
    $e = $AE::FromHandle($h)
    if ($e.Current.ClassName -like "$prefix*" -and (Find-In $e (& $cond))) {
      $r = New-Object Win+RECT
      [Win]::GetWindowRect($h, [ref]$r) | Out-Null
      if ($r.Right -gt $r.Left -and $r.Bottom -gt $r.Top) { return $h }
    }
  }
  return [IntPtr]::Zero
}
function Right-Click($el) {
  $pt = Click-Point $el
  [Win]::SetCursorPos([int]$pt.X, [int]$pt.Y) | Out-Null
  Start-Sleep -Milliseconds 120
  [Win]::mouse_event(8,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(16,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 600
}
function Shot([string]$name, $hwnd) {
  if ($null -eq $hwnd) { "shot $name SKIPPED(null)"; return }
  $rect = New-Object Win+RECT
  [Win]::GetWindowRect([IntPtr]$hwnd, [ref]$rect) | Out-Null
  $w = $rect.Right - $rect.Left; $h = $rect.Bottom - $rect.Top
  if ($w -le 0 -or $h -le 0) { "shot $name SKIPPED"; return }
  $bmp = New-Object System.Drawing.Bitmap $w, $h
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bmp.Size)
  $g.Dispose()
  $bmp.Save((Join-Path $out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  "shot $name ${w}x${h}"
}
function Notes { $p = Join-Path $data 'notes.json'; if (Test-Path $p) { @(Get-Content $p -Raw -Encoding UTF8 | ConvertFrom-Json) } else { @() } }
function Tasks { $p = Join-Path $data 'tasks.json'; if (Test-Path $p) { @(Get-Content $p -Raw -Encoding UTF8 | ConvertFrom-Json) } else { @() } }
$fails = @()
function Check([string]$name, [bool]$ok, [string]$detail = '') {
  if ($ok) { "PASS $name" } else { $script:fails += "$name $detail"; "FAIL $name $detail" }
}
function Note-Window { Wait-El { foreach ($e in Proc-Elements) { if ($e.Current.Name -eq $N.noteTitle) { return $e } } } }
# RichTextBox has no ValuePattern: paste via clipboard; read via TextPattern
function Set-NoteText([string]$text) {
  Set-Clipboard -Value $text
  Click-El (Find-In $noteEl (Cond-Id 'NoteTextBox'))
  Start-Sleep -Milliseconds 200
  [System.Windows.Forms.SendKeys]::SendWait('^a')
  [System.Windows.Forms.SendKeys]::SendWait('^v')
  Start-Sleep -Milliseconds 400
}
function Get-NoteText {
  $tp = (Find-In $noteEl (Cond-Id 'NoteTextBox')).GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern)
  $tp.DocumentRange.GetText(-1).Replace("`r`n", "`n").TrimEnd("`n")
}
function Find-Menu([scriptblock]$cond) {
  foreach ($e in Proc-Elements) {
    if ($e.Current.ClassName -like 'WindowsForms10*') {
      $r = Find-In $e (& $cond)
      if ($r) { return $r }
    }
  }
  return $null
}
$script:trayPos = $null
function Right-Click-At([int]$x, [int]$y) {
  [Win]::SetCursorPos($x, $y) | Out-Null
  Start-Sleep -Milliseconds 120
  [Win]::mouse_event(8,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(16,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 600
}
function Ensure-Overflow {
  $rootEl = [System.Windows.Automation.AutomationElement]::RootElement
  $trayWnd = Wait-El { $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Shell_TrayWnd'))) } 4000
  if (-not $trayWnd) { return $null }
  $ovWnd = $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'NotifyIconOverflowWindow')))
  if (-not $ovWnd) {
    $notify = Find-In $trayWnd (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'TrayNotifyWnd'))
    $chev = Find-In $notify (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Button'))
    if ($chev) { Click-El $chev; Start-Sleep -Milliseconds 500 }
    $ovWnd = Wait-El { $rootEl.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'NotifyIconOverflowWindow'))) } 3000
  }
  return $ovWnd
}
function Menu-Open { Wait-El { Find-Menu { Cond-Name $N.notesMenu } } 1200 }
function Overflow-Rect($ov) {
  $ob = Find-In $ov (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'ToolbarWindow32'))
  if (-not $ob) { return $null }
  $br = New-Object Win+RECT
  [Win]::GetWindowRect([IntPtr]$ob.Current.NativeWindowHandle, [ref]$br) | Out-Null
  if ($br.Right -le $br.Left -or $br.Bottom -le $br.Top) { return $null }
  return $br
}
function Open-TrayMenu {
  # SAFETY: every right-click must land inside an OPEN overflow toolbar rect, never on desktop/taskbar
  $ov = Ensure-Overflow
  if ($script:trayPos -and $ov) {
    $br = Overflow-Rect $ov
    if ($br -and $script:trayPos.x -ge $br.Left -and $script:trayPos.x -lt $br.Right -and $script:trayPos.y -ge $br.Top -and $script:trayPos.y -lt $br.Bottom) {
      Right-Click-At $script:trayPos.x $script:trayPos.y
      if (Menu-Open) { return $true }
      [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
      Start-Sleep -Milliseconds 250
    } else { $script:trayPos = $null }
  }
  $ov = Ensure-Overflow
  if (-not $ov) { return $false }
  $br = Overflow-Rect $ov
  if (-not $br) { return $false }
  $cells = @()
  for ($row = 0; $row -lt 4; $row++) { for ($col = 0; $col -lt 5; $col++) {
    $x = $br.Left + 16 + $col * 32; $y = $br.Top + 16 + $row * 32
    if ($x -lt ($br.Right - 8) -and $y -lt ($br.Bottom - 8)) { $cells += ,@($x, $y) }
  } }
  for ($attempt = 0; $attempt -lt 2; $attempt++) {
    foreach ($c in $cells) {
      # Esc after a miss also closes the overflow panel: re-ensure before next click
      $ov = Ensure-Overflow
      if (-not $ov) { break }
      Right-Click-At $c[0] $c[1]
      if (Menu-Open) { $script:trayPos = @{ x = $c[0]; y = $c[1] }; return $true }
      [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
      Start-Sleep -Milliseconds 250
    }
    Start-Sleep -Milliseconds 400
  }
  return $false
}
function Tray-Menu-Item([string]$name) {
  if (-not (Open-TrayMenu)) { return $null }
  return Wait-El { Find-Menu { Cond-Name $name } } 4000
}

# ---------- launch ----------
if (Proc) { Stop-Process -Id (Proc).Id -Force; Start-Sleep -Milliseconds 800 }
Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) | Out-Null
$main = Wait-El { $p = Proc; if ($p -and $p.MainWindowHandle -ne 0) { $AE::FromHandle($p.MainWindowHandle) } } 15000
Check 'launch' ($null -ne $main)
if (-not $main) { "ABORT"; exit 1 }
Start-Sleep -Milliseconds 1200
# deterministic on-screen placement for repeatable clicks
[Win]::SetWindowPos([IntPtr]$main.Current.NativeWindowHandle, [IntPtr]::Zero, 100, 100, 0, 0, 0x15) | Out-Null
Start-Sleep -Milliseconds 400

# ---------- S1 caption chrome + empty dropdown ----------
$mainH = [IntPtr]$main.Current.NativeWindowHandle
Click-El (Find-In $main (Cond-Id 'CaptionMin'))
Start-Sleep -Milliseconds 600
$minOk = $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Minimized
[Win]::ShowWindow($mainH, 9) | Out-Null
[Win]::SetForegroundWindow($mainH) | Out-Null
Start-Sleep -Milliseconds 600
Check 'caption-min-restore' ($minOk -and $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Normal)
Click-El (Find-In $main (Cond-Id 'CaptionMax'))
Start-Sleep -Milliseconds 700
$maxOk = $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Maximized
Click-El (Find-In $main (Cond-Id 'CaptionMax'))
Start-Sleep -Milliseconds 700
Check 'caption-max-toggle' ($maxOk -and $main.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState -eq [System.Windows.Automation.WindowVisualState]::Normal)
Click-El (Find-In $main (Cond-Id 'NotesMenuButton'))
$newBtn = Wait-El { Find-Any { Cond-Id 'NoteNew' } }
Check 'dropdown-new-button' ($null -ne $newBtn)
$emptyEl = Wait-El { Find-Any { Cond-Name $N.emptyPopup } } 3000
Check 'dropdown-empty-text' ($null -ne $emptyEl)
Shot '01-caption-dropdown' $mainH

# ---------- S2 new note + edit + save ----------
if ($newBtn) { Click-El $newBtn }
$noteEl = Note-Window
Check 'note-window-open' ($null -ne $noteEl)
$tb = Find-In $noteEl (Cond-Id 'NoteTextBox')
Set-NoteText $N.noteTextA
Start-Sleep -Milliseconds 1200
$ns = Notes
Check 'note-text-saved' ($ns.Count -eq 1 -and $ns[0].text -eq $N.noteTextA) "count=$($ns.Count) text=$($ns[0].text)"
Check 'note-title-null' ($ns[0].title -eq $null)
$vt = (Find-In $noteEl (Cond-Id 'NoteTitleBox')).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
$vt.SetValue($N.noteTitleA)
Start-Sleep -Milliseconds 1200
$ns = Notes
Check 'note-title-saved' ($ns[0].title -eq $N.noteTitleA) "title=$($ns[0].title)"
# format toggles on full selection: RTF payload + plain projection intact + toggle state echo
Click-El (Find-In $noteEl (Cond-Id 'NoteTextBox'))
[System.Windows.Forms.SendKeys]::SendWait('^a')
Click-El (Find-In $noteEl (Cond-Id 'FmtBold'))
Click-El (Find-In $noteEl (Cond-Id 'FmtStrike'))
Click-El (Find-In $noteEl (Cond-Id 'FmtBullets'))
Start-Sleep -Milliseconds 1200
$ns = Notes
$bul = [string][char]0x2022 + ' '
$pref = (($N.noteTextA -split "`n") | ForEach-Object { $bul + $_ }) -join "`n"
Check 'format-saved' ($ns[0].rtf -match '\\b' -and $ns[0].rtf -match '\\strike' -and $ns[0].text -eq $pref) "b=$($ns[0].rtf -match '\\b') s=$($ns[0].rtf -match '\\strike') text=$($ns[0].text)"
Check 'format-toggle-state' ((Find-In $noteEl (Cond-Id 'FmtBold')).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On)
Check 'bullets-toggle-state' ((Find-In $noteEl (Cond-Id 'FmtBullets')).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On)
Shot '09-note-formatted' $noteEl.Current.NativeWindowHandle
Shot '02-note-light' $noteEl.Current.NativeWindowHandle

# ---------- S3 topmost ----------
$pin = Find-In $noteEl (Cond-Name $N.topmost)
Click-El $pin
Start-Sleep -Milliseconds 400
$h = [IntPtr]$noteEl.Current.NativeWindowHandle
$top = ([Win]::GetWindowLong($h, -20) -band 0x8) -ne 0
$ns = Notes
Check 'topmost-on-persisted' ($top -and $ns[0].topmost -eq $true) "top=$top json=$($ns[0].topmost)"

# ---------- S4 move + resize geometry ----------
[Win]::SetWindowPos($h, [IntPtr]::Zero, 300, 200, 320, 260, 0x14) | Out-Null
Start-Sleep -Milliseconds 1200
$w = (Notes)[0].window
$ok = [math]::Abs($w.x - 300 / $scale) -lt 3 -and [math]::Abs($w.y - 200 / $scale) -lt 3 -and [math]::Abs($w.width - 320 / $scale) -lt 3 -and [math]::Abs($w.height - 260 / $scale) -lt 3
Check 'geometry-saved' $ok "x=$($w.x) y=$($w.y) w=$($w.width) h=$($w.height) scale=$scale"

# ---------- S5 close keeps note ----------
Invoke-El (Find-In $noteEl (Cond-Name $N.noteClose))
Start-Sleep -Milliseconds 500
$gone = -not (Proc-Elements | Where-Object { $_.Current.Name -eq $N.noteTitle })
Check 'close-keeps-note' ($gone -and (Notes).Count -eq 1)

# ---------- S6 reopen restores ----------
Click-El (Find-In $main (Cond-Id 'NotesMenuButton'))
Start-Sleep -Milliseconds 300
Click-El (Wait-El { Find-Any { Cond-Name $N.noteTitleA } })
$noteEl = Note-Window
Check 'popup-closes-on-open' ($null -eq (Find-Any { Cond-Id 'NoteNew' }))
$h = [IntPtr]$noteEl.Current.NativeWindowHandle
$rect = New-Object Win+RECT
[Win]::GetWindowRect($h, [ref]$rect) | Out-Null
$top = ([Win]::GetWindowLong($h, -20) -band 0x8) -ne 0
$txt = (Notes)[0].text
$ttl = (Find-In $noteEl (Cond-Id 'NoteTitleBox')).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
Click-El (Find-In $noteEl (Cond-Id 'NoteTextBox'))
[System.Windows.Forms.SendKeys]::SendWait('^a')
Start-Sleep -Milliseconds 300
$boldOn = (Find-In $noteEl (Cond-Id 'FmtBold')).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On
Check 'reopen-restores' ([math]::Abs($rect.Left - 300) -lt 3 -and [math]::Abs($rect.Top - 200) -lt 3 -and $top -and $txt -eq $pref -and $ttl -eq $N.noteTitleA -and $boldOn) "rect=$($rect.Left),$($rect.Top) top=$top ttl=$ttl bold=$boldOn"

# ---------- S7 convert with delete ----------
Invoke-El (Find-In $noteEl (Cond-Name $N.convert))
$dlg = Wait-El { foreach ($e in Proc-Elements) { if ($e.Current.Name -eq $N.dialogTitle) { return $e } } }
Check 'convert-dialog-open' ($null -ne $dlg)
# 备注已是 RichTextBox（ClassName≠TextBox，FindAll 索引会漂移）：按身份定位 + TextPattern 读
$titleVal = (Find-In $dlg (Cond-Id 'TaskTitleBox')).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
$notesVal = Task-Notes-Text $dlg
Check 'convert-prefill-explicit' ($titleVal -eq $N.noteTitleA -and $notesVal -eq $pref) "title=$titleVal notes=$notesVal"
$chk = Find-In $dlg (Cond-Id 'DeleteNoteCheck')
Check 'checkbox-default-off' ($chk.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState -eq [System.Windows.Automation.ToggleState]::Off)
Shot '03-convert-dialog' $dlg.Current.NativeWindowHandle
$chk.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
Invoke-El (Find-In $dlg (Cond-Name $N.save))
Start-Sleep -Milliseconds 800
$ts = Tasks; $ns = Notes
Check 'convert-delete-note' ($ts.Count -eq 1 -and $ts[0].title -eq $N.noteTitleA -and $ns.Count -eq 0) "tasks=$($ts.Count) notes=$($ns.Count)"
Check 'convert-rtf-carried' ($ts[0].notesRtf -match '\\b' -and $ts[0].notesRtf -match '\\strike') "rtf=$($ts[0].notesRtf)"

# ---------- S7b task notes format: edit dialog five toggles + persistence ----------
'== S7b'
# 双击卡片开编辑（真实用户路径）；卡片标题 TextBlock 与完成 CheckBox 同名，按 ClassName 过滤
$cardTitle = Wait-El {
  $els = $main.FindAll([System.Windows.Automation.TreeScope]::Subtree, (Cond-Name $N.noteTitleA))
  @($els | Where-Object { $_.Current.ClassName -eq 'TextBlock' }) | Select-Object -First 1
}
if ($cardTitle) { Double-Click $cardTitle }
$dlg2 = Edit-Dialog $N.editDialogTitle
Check 'task-edit-open' ($null -ne $dlg2)
if ($dlg2) {
  # 自由缩放：窗口拖高 160px，备注区星号行应吃剩余空间跟随拉伸
  $h1 = (Find-In $dlg2 (Cond-Id 'TaskNotesBox')).Current.BoundingRectangle.Height
  $dh = [IntPtr]$dlg2.Current.NativeWindowHandle
  $dr = New-Object Win+RECT
  [Win]::GetWindowRect($dh, [ref]$dr) | Out-Null
  [Win]::SetWindowPos($dh, [IntPtr]::Zero, $dr.Left, $dr.Top, $dr.Right - $dr.Left, ($dr.Bottom - $dr.Top) + 160, 0x14) | Out-Null
  Start-Sleep -Milliseconds 600
  $h2 = (Find-In $dlg2 (Cond-Id 'TaskNotesBox')).Current.BoundingRectangle.Height
  Check 'task-dialog-resize-stretches-notes' ($h2 -gt $h1 + 100) "h1=$h1 h2=$h2"
  Click-El (Find-In $dlg2 (Cond-Id 'TaskNotesBox'))
  [System.Windows.Forms.SendKeys]::SendWait('^a')
  Start-Sleep -Milliseconds 300
  Check 'task-edit-bold-echo' (Toggle-On (Find-In $dlg2 (Cond-Id 'FmtBold')))
  Click-El (Find-In $dlg2 (Cond-Id 'FmtItalic'))
  Shot '10-task-edit-formatted' $dlg2.Current.NativeWindowHandle
  Invoke-El (Find-In $dlg2 (Cond-Name $N.save))
  Start-Sleep -Milliseconds 800
  $t0 = (Tasks)[0]
  Check 'task-format-saved' ($t0.notesRtf -match '\\i' -and $t0.notesRtf -match '\\b' -and $t0.notes -eq $pref) "i=$($t0.notesRtf -match '\\i') notes=$($t0.notes)"
  # 再开验证跨关开持久化
  $cardTitle2 = Wait-El {
    $els = $main.FindAll([System.Windows.Automation.TreeScope]::Subtree, (Cond-Name $N.noteTitleA))
    @($els | Where-Object { $_.Current.ClassName -eq 'TextBlock' }) | Select-Object -First 1
  }
  if ($cardTitle2) { Double-Click $cardTitle2 }
  $dlg3 = Edit-Dialog $N.editDialogTitle
  if ($dlg3) {
    Click-El (Find-In $dlg3 (Cond-Id 'TaskNotesBox'))
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    Start-Sleep -Milliseconds 300
    Check 'task-format-persisted' (Toggle-On (Find-In $dlg3 (Cond-Id 'FmtItalic')))
    Invoke-El (Find-In $dlg3 (Cond-Name $N.cancel))
    Start-Sleep -Milliseconds 500
  } else { Check 'task-format-persisted' $false 'dlg3 null' }
}

# ---------- S8 convert keep ----------
'== S8'
Click-El (Find-In $main (Cond-Id 'NotesMenuButton'))
Start-Sleep -Milliseconds 300
Click-El (Wait-El { Find-Any { Cond-Id 'NoteNew' } })
$noteEl = Note-Window
if ($noteEl) {
  Set-NoteText $N.noteTextB
  Invoke-El (Find-In $noteEl (Cond-Name $N.convert))
}
$dlg = Wait-El { foreach ($e in Proc-Elements) { if ($e.Current.Name -eq $N.dialogTitle) { return $e } } }
$t8 = (Find-In $dlg (Cond-Id 'TaskTitleBox')).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
Check 'convert-notitle-firstrule' ($t8 -eq (($N.noteTextB -split "`n")[0])) "title=$t8"
Invoke-El (Find-In $dlg (Cond-Name $N.save))
Start-Sleep -Milliseconds 800
Check 'convert-keep-note' ((Tasks).Count -eq 2 -and (Notes).Count -eq 1) "tasks=$((Tasks).Count) notes=$((Notes).Count)"
# 纯文本备注不落 RTF（HasFormatting 门控）：新旧 exe 互操作干净
Check 'plain-notes-no-rtf' ((Tasks)[1].notesRtf -eq $null) "rtf=$((Tasks)[1].notesRtf)"

# ---------- S9 delete via popup confirm ----------
'== S9'
Click-El (Find-In $main (Cond-Id 'NotesMenuButton'))
Start-Sleep -Milliseconds 300
# popup's own hwnd: contains NoteNew but NOT CaptionMin (main subtree also hosts popup content; custom caption makes main UIA Name empty)
$ph = [IntPtr]::Zero
foreach ($w in [Win]::WindowsOf([uint32](Proc).Id)) {
  $e = $AE::FromHandle($w)
  if ((Find-In $e (Cond-Id 'NoteNew')) -and -not (Find-In $e (Cond-Id 'CaptionMin'))) { $ph = $w; break }
}
Shot '08-dropdown-rows' $ph
Click-El (Wait-El { Find-Any { Cond-Name $N.rowDelete } })
# MessageBox = Win32 #32770 top-level window; take root from its OWN hwnd (parent-tree proxy FindAll is limited)
$boxFn = {
  $p = Proc; if (-not $p) { return $null }
  foreach ($h in [Win]::WindowsOf([uint32]$p.Id)) {
    $e = $AE::FromHandle($h)
    if ($e.Current.ClassName -eq '#32770' -and $e.Current.Name -eq $N.deleteBoxTitle) { return $e }
  }
  return $null
}
$box = Wait-El $boxFn
Check 'delete-confirm-shown' ($null -ne $box)
if ($box) {
  # Win32 MessageBox buttons expose ControlType Pane; enumerate all then filter ClassName Button
  $all = $box.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
  $btns = @($all | Where-Object { $_.Current.ClassName -eq 'Button' })
  'dbg box desc=' + $all.Count + ' btns=' + $btns.Count
  $yes = $btns | Where-Object { ($_.Current.Name -like ($N.yes + '*')) -or ($_.Current.Name -like 'Yes*') } | Select-Object -First 1
  if (-not $yes) { 'WARN yes-button names: ' + (($btns | ForEach-Object { $_.Current.Name }) -join '|') }
  Click-El $yes
  Start-Sleep -Milliseconds 500
}
Check 'delete-confirmed' ((Notes).Count -eq 0)

# ---------- S10 tray submenu ----------
$menuItem = Tray-Menu-Item $N.notesMenu
Check 'tray-notes-item' ($null -ne $menuItem)
if ($menuItem) {
  Shot '04-tray-menu' (Hwnd-Of-Class 'WindowsForms10' { Cond-Name $N.notesMenu })
  try { $menuItem.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { Click-El $menuItem }
  Start-Sleep -Milliseconds 500
  $newItem = Wait-El { Find-Menu { Cond-Name $N.noteNew } } 3000
  Check 'tray-submenu-new' ($null -ne $newItem)
  if ($newItem) { Click-El $newItem }
  $noteEl = Note-Window
  Check 'tray-new-note' ($null -ne $noteEl -and (Notes).Count -eq 1)
}

# ---------- S11 demo switch closes note windows ----------
$demoItem = Tray-Menu-Item $N.loadDemo
Check 'tray-load-demo' ($null -ne $demoItem)
if ($demoItem) { Click-El $demoItem; Start-Sleep -Milliseconds 1500 }
$notesGone = -not (Proc-Elements | Where-Object { $_.Current.Name -eq $N.noteTitle })
Start-Sleep -Milliseconds 600
Shot '05-caption-demo' $main.Current.NativeWindowHandle
# demo notes present = caption badge count 2 (always in UIA tree; popup after DataContext swap is UIA-blind)
$badge = Wait-El { Find-Any { Cond-Id 'NotesCountBadge' } } 4000
Check 'demo-two-notes-and-closed' ($notesGone -and $badge.Current.Name -eq '2') "gone=$notesGone badge=$($badge.Current.Name)"
$backItem = Tray-Menu-Item $N.exitDemo
Check 'tray-exit-demo' ($null -ne $backItem)
if ($backItem) { Click-El $backItem; Start-Sleep -Milliseconds 1500 }
Check 'exit-demo-restores-notes' ((Notes).Count -eq 1) "count=$((Notes).Count)"

# ---------- S12 theme follows note window ----------
Invoke-El (Find-In $main (Cond-Id 'ThemeDark'))
Start-Sleep -Milliseconds 600
Shot '07-caption-dark' $main.Current.NativeWindowHandle
# post-swap popup is UIA-blind: open via tray submenu item titled by note display title
$ti = Tray-Menu-Item $N.notesMenu
if ($ti) {
  try { $ti.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { Click-El $ti }
  Start-Sleep -Milliseconds 500
  Click-El (Wait-El { Find-Menu { Cond-Name $N.emptyNote } } 3000)
}
$noteEl = Note-Window
Shot '06-note-dark' $noteEl.Current.NativeWindowHandle
Check 'note-open-in-dark' ($null -ne $noteEl)
Invoke-El (Find-In $main (Cond-Id 'ThemeLight'))
Start-Sleep -Milliseconds 400

# ---------- S12c stats view (4th view): open via ViewStats, summary carries a count, bar-mode toggle, back to list ----------
'== S12c'
$statsBtn = Find-In $main (Cond-Id 'ViewStats')
Check 'stats-button-present' ($null -ne $statsBtn)
if ($statsBtn) { Click-El $statsBtn; Start-Sleep -Milliseconds 600 }
$statsTitle = Find-In $main (Cond-Id 'StatsTitle')
$statsSummary = Find-In $main (Cond-Id 'StatsSummary')
$summaryOk = ($null -ne $statsSummary) -and ($statsSummary.Current.Name -match '\d+')
Check 'stats-view-open' (($null -ne $statsTitle) -and $summaryOk)
Shot '13-stats-light' $main.Current.NativeWindowHandle
$monthBtn = Find-In $main (Cond-Id 'StatsModeMonth')
if ($monthBtn) { Click-El $monthBtn; Start-Sleep -Milliseconds 500 }
Check 'stats-bar-mode-toggle' ($null -ne (Find-In $main (Cond-Id 'StatsBarScope')))
$listBtn = Find-In $main (Cond-Id 'ViewList')
if ($listBtn) { Click-El $listBtn; Start-Sleep -Milliseconds 500 }
Check 'stats-back-to-list' ($null -eq (Find-In $main (Cond-Id 'StatsTitle')))
# ---------- S12b caption close hides to tray; tray left-click restores (real user path) ----------
Click-El (Find-In $main (Cond-Id 'CaptionClose'))
Start-Sleep -Milliseconds 700
$hiddenOk = ($null -ne (Proc)) -and $main.Current.IsOffscreen
Ensure-Overflow | Out-Null
[Win]::SetCursorPos($script:trayPos.x, $script:trayPos.y) | Out-Null
[Win]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
Start-Sleep -Milliseconds 800
Check 'caption-close-hides' ($hiddenOk -and -not $main.Current.IsOffscreen) "hidden=$hiddenOk offscreenNow=$($main.Current.IsOffscreen)"

# ---------- S13 exit flush (within debounce window) ----------
'== S13'
Set-NoteText ($N.noteTextB + ' flush')
$exitItem = $null
if ($script:trayPos) {
  Ensure-Overflow | Out-Null
  [Win]::SetCursorPos($script:trayPos.x, $script:trayPos.y) | Out-Null
  [Win]::mouse_event(8,0,0,0,[UIntPtr]::Zero); [Win]::mouse_event(16,0,0,0,[UIntPtr]::Zero)
  Start-Sleep -Milliseconds 250
  $exitItem = Wait-El { Find-Menu { Cond-Name $N.exit } } 700
  if ($exitItem) { Click-Quick $exitItem; 'exit path=quick' }
}
if (-not $exitItem) {
  if (Open-TrayMenu) {
    $exitItem = Wait-El { Find-Menu { Cond-Name $N.exit } } 2500
    if ($exitItem) { Click-El $exitItem; 'exit path=full' }
  }
}
$deadline = (Get-Date).AddSeconds(6)
while ((Proc) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200 }
Check 'exit-process-gone' ($null -eq (Proc))
$ns = Notes
Check 'exit-flush-latest' ($ns.Count -eq 1 -and $ns[0].text.EndsWith('flush')) "text=$($ns[0].text)"

# ---------- summary ----------
if (Proc) { Stop-Process -Id (Proc).Id -Force; Start-Sleep -Milliseconds 500 }
# tidy: close tray overflow if left open
$root2 = [System.Windows.Automation.AutomationElement]::RootElement
$ovLeft = $root2.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'NotifyIconOverflowWindow')))
if ($ovLeft) {
  $tw = $root2.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Shell_TrayWnd')))
  $nt = Find-In $tw (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'TrayNotifyWnd'))
  $cv = Find-In $nt (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, 'Button'))
  if ($cv) { Click-El $cv }
}
"FAILS=$($fails.Count)"
foreach ($f in $fails) { "  $f" }
'done'
