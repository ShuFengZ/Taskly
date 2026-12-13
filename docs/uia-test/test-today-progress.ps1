# ASCII-only probe: today progress card (stable denominator / filter linkage / themes / visibility)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public class W {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  public static List<IntPtr> Hwnds(uint pid) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid) list.Add(h); return true; }, IntPtr.Zero);
    return list;
  }
  public static void Click(int x, int y) {
    SetCursorPos(x, y);
    System.Threading.Thread.Sleep(60);
    mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
    mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    System.Threading.Thread.Sleep(150);
  }
}
"@
[W]::SetProcessDPIAware() | Out-Null
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$exe = Join-Path $root 'obj\shots\src\bin\Debug\net48\Taskly.exe'
$data = Join-Path $root 'obj\notetest\data-tp'
$demo = $data + '-demo'
$out = Join-Path $root 'obj\notetest\out'
# fresh seed each run: deterministic demo data (dedicated throwaway dirs)
Remove-Item -Recurse -Force $data, $demo -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data, $out | Out-Null
[IO.File]::WriteAllText((Join-Path $data '.demo-mode'), '')
$names = Get-Content (Join-Path $PSScriptRoot 'names-today-progress.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$realJson = Join-Path $env:APPDATA 'Taskly\tasks.json'
$realBefore = if (Test-Path $realJson) { (Get-Item $realJson).LastWriteTimeUtc } else { $null }
Get-Process | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 500
$env:TASKLY_DATA_DIR = $data
$proc = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 3
$fails = 0
function Check($label, $cond) {
  if ($cond) { Write-Output ("PASS " + $label) } else { Write-Output ("FAIL " + $label); $script:fails++ }
}
function Roots {
  $list = @()
  foreach ($h in [W]::Hwnds([uint32]$proc.Id)) {
    $e = [System.Windows.Automation.AutomationElement]::FromHandle($h)
    if ($e) { $list += $e }
  }
  return $list
}
function FindId($id) {
  $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
  foreach ($r in Roots) {
    $e = $r.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($e) { return $e }
  }
  return $null
}
function FindName($name, $ctype) {
  $c1 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
  $c2 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, $ctype)
  $cond = New-Object System.Windows.Automation.AndCondition($c1, $c2)
  foreach ($r in Roots) {
    $e = $r.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    if ($e) { return $e }
  }
  return $null
}
function ClickEl($e) {
  $r = $e.Current.BoundingRectangle
  [W]::Click([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
}
function InvokeEl($e) {
  $p = $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
  if ($p) { $p.Invoke() } else { ClickEl $e }
}
function Shot($file) {
  Start-Sleep -Milliseconds 400
  $rect = $null; $hwnd = [IntPtr]::Zero
  foreach ($r in Roots) {
    $b = $r.Current.BoundingRectangle
    if ($b.Width -gt 800) { $rect = $b; $hwnd = [IntPtr]$r.Current.NativeWindowHandle; break }
  }
  [W]::SetForegroundWindow($hwnd) | Out-Null
  Start-Sleep -Milliseconds 400
  $vs = [System.Windows.Forms.SystemInformation]::VirtualScreen
  [W]::SetCursorPos($vs.Right - 8, $vs.Bottom - 8) | Out-Null
  Start-Sleep -Milliseconds 300
  $bmp = New-Object System.Drawing.Bitmap([int]$rect.Width, [int]$rect.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen([int]$rect.X, [int]$rect.Y, 0, 0, $bmp.Size)
  $bmp.Save((Join-Path $out $file), [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  Write-Output ("SHOT " + $file)
}
function LoadTasks {
  return (Get-Content (Join-Path $demo 'tasks.json') -Raw -Encoding UTF8 | ConvertFrom-Json)
}
function Expect($tasks) {
  $today = (Get-Date).Date; $now = Get-Date
  $total = 0; $done = 0; $over = 0
  foreach ($t in $tasks) {
    if ($t.deletedAt) { continue }
    if (-not $t.dueDate) { continue }
    $due = [datetime]$t.dueDate
    $start = if ($t.startDate) { [datetime]$t.startDate } else { $due }
    $occ = ($start.Date -le $today -and $today -le $due.Date)
    $late = ($due -lt $now)
    $doneToday = ($t.isCompleted -and $t.completedAt -and ([datetime]$t.completedAt).Date -eq $today)
    if (-not ($occ -or ($late -and (-not $t.isCompleted -or $doneToday)))) { continue }
    $total++
    if ($t.isCompleted) { $done++ } elseif ($due -lt $now) { $over++ }
  }
  return @($total, $done, $over)
}
function Frac { $e = FindId 'TodayProgressFraction'; if ($e) { return $e.Current.Name } else { return $null } }
function RemText { $e = FindId 'TodayProgressRemaining'; if ($e) { return $e.Current.Name } else { return $null } }
function OverText { $e = FindId 'TodayProgressOverdue'; if ($e) { return $e.Current.Name } else { return $null } }

# S1: card hidden outside today scope
Check 'hidden-before-today' ((Frac) -eq $null)
# S2: enter today scope via month menu
ClickEl (FindId 'MonthNavMenu'); Start-Sleep -Milliseconds 500
ClickEl (FindId 'MonthMenuItemToday'); Start-Sleep -Milliseconds 900
$tasks = LoadTasks
$e = Expect $tasks
Check 'fraction-matches-json' ((Frac) -eq ("{0}  /  {1}" -f $e[1], $e[0]))
Check 'remaining-matches-json' ((RemText) -eq ($names.remaining -f ($e[0] - $e[1])))
Check 'overdue-matches-json' ((OverText) -eq ($names.overdue -f $e[2]))
# mirror: card total/done == today list row count / checked count (status=all)
$main = $null
foreach ($r in Roots) { $b = $r.Current.BoundingRectangle; if ($b.Width -gt 800) { $main = $r; break } }
$cbCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
$cbs = $main.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cbCond)
$checked = 0
foreach ($c in $cbs) {
  $tg = $c.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
  if ($tg -and $tg.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On) { $checked++ }
}
Check 'card-mirrors-list' (($e[0] -eq $cbs.Count) -and ($e[1] -eq $checked))
Shot 'tp-01-light.png'
# S3: complete one overdue non-recurring task -> done+1, total stable, overdue-1
$now = Get-Date
$t = $tasks | Where-Object { -not $_.isCompleted -and -not $_.deletedAt -and $_.dueDate -and ([datetime]$_.dueDate) -lt $now -and $_.recurrence -eq 'None' } | Select-Object -First 1
$cb = FindName $t.title ([System.Windows.Automation.ControlType]::CheckBox)
Check 'overdue-checkbox-found' ($cb -ne $null)
ClickEl $cb; Start-Sleep -Milliseconds 1200
$e2 = Expect (LoadTasks)
Check 'stable-denominator' (($e2[0] -eq $e[0]) -and ($e2[1] -eq ($e[1] + 1)) -and ($e2[2] -eq ($e[2] - 1)))
Check 'fraction-after-complete' ((Frac) -eq ("{0}  /  {1}" -f $e2[1], $e2[0]))
Check 'completed-overdue-stays-in-list' ((FindName $t.title ([System.Windows.Automation.ControlType]::CheckBox)) -ne $null)
Shot 'tp-02-done.png'
# S4: priority filter linkage (high), then reset
InvokeEl (FindName $names.high ([System.Windows.Automation.ControlType]::Button)); Start-Sleep -Milliseconds 700
$eh = Expect ((LoadTasks) | Where-Object { $_.priority -eq 'High' })
Check 'fraction-follows-priority' ((Frac) -eq ("{0}  /  {1}" -f $eh[1], $eh[0]))
Shot 'tp-03-filter.png'
InvokeEl (FindName $names.all ([System.Windows.Automation.ControlType]::Button)); Start-Sleep -Milliseconds 500
# S5: dark theme variant
InvokeEl (FindId 'ThemeDark'); Start-Sleep -Milliseconds 700
Shot 'tp-04-dark.png'
InvokeEl (FindId 'ThemeLight'); Start-Sleep -Milliseconds 500
# S6: exit today -> card hidden again
ClickEl (FindId 'MonthNavMenu'); Start-Sleep -Milliseconds 500
ClickEl (FindId 'MonthMenuItemCurrent'); Start-Sleep -Milliseconds 700
Check 'hidden-after-exit' ((Frac) -eq $null)
# S7: re-enter today with menu open (README-style shot)
ClickEl (FindId 'MonthNavMenu'); Start-Sleep -Milliseconds 500
ClickEl (FindId 'MonthMenuItemToday'); Start-Sleep -Milliseconds 700
ClickEl (FindId 'MonthNavMenu'); Start-Sleep -Milliseconds 600
Shot 'tp-05-menu.png'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}')
Start-Sleep -Milliseconds 300
# cleanup: copy process only; real AppData must be untouched
Stop-Process -Id $proc.Id -Force
Start-Sleep -Milliseconds 800
$realAfter = if (Test-Path $realJson) { (Get-Item $realJson).LastWriteTimeUtc } else { $null }
Check 'real-appdata-untouched' ($realBefore -eq $realAfter)
Write-Output ("FAILS=" + $fails)
