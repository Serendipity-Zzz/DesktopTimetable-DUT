param([Parameter(Mandatory)][string]$AppPath,[string]$ReportDirectory,[switch]$DesktopCoverOnly)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$app=(Resolve-Path -LiteralPath $AppPath).Path
if(!$ReportDirectory){$ReportDirectory=Join-Path $root 'docs/validation'}
New-Item -ItemType Directory -Force -Path $ReportDirectory|Out-Null
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
# Reuse only the PID-scoped native helper, without executing the broader smoke.
$helper=[regex]::Match((Get-Content (Join-Path $PSScriptRoot 'smoke-desktop.ps1') -Raw),"(?s)Add-Type @'\r?\n(.*?)\r?\n'@").Groups[1].Value
Add-Type $helper
$checks=[Collections.Generic.List[object]]::new()
$cases=[Collections.Generic.List[object]]::new()
function Check($name,$passed){$checks.Add(@{name=$name;passed=[bool]$passed});if(!$passed){throw "Failed: $name"}}
function Owned($role){@([DesktopAudit]::Windows($process.Id)|Where-Object {$_.Visible -and $_.Title -eq ('大工课表 · '+$role)})|Select-Object -First 1}
function Wait-For([scriptblock]$condition,$label){
 $deadline=[datetime]::UtcNow.AddSeconds(12)
 while([datetime]::UtcNow -lt $deadline){if(&$condition){return};if($process.HasExited){throw "Process exited: $label"};Start-Sleep -Milliseconds 35}
 throw "Timed out: $label"
}
function Element($role){$w=Owned $role;if($w){[System.Windows.Automation.AutomationElement]::FromHandle([intptr]$w.Hwnd)}}
function Named($element,$name){if($element){$element.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$name))}}
function Invoke-Control($role,$name){
 Wait-For { $null -ne (Named (Element $role) $name) } $name
 (Named (Element $role) $name).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class EdgeCover {
 [StructLayout(LayoutKind.Sequential)] struct Rect {public int L,T,R,B;}
 [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {public int Size;public Rect Monitor,Work;public uint Flags;}
 [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
 [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
 public static int[] WorkArea(IntPtr hwnd){var m=new MonitorInfo{Size=Marshal.SizeOf<MonitorInfo>()};if(!GetMonitorInfo(MonitorFromWindow(hwnd,2),ref m))throw new Exception("Monitor unavailable");return new[]{m.Work.L,m.Work.T,m.Work.R,m.Work.B};}
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateWindowEx(uint ex,string cls,string title,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
 [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLong(IntPtr hwnd,int index);
 [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr hwnd);
 public static bool IsOrdinaryForegroundHit(IntPtr hit,IntPtr foreground){return foreground!=IntPtr.Zero&& GetAncestor(hit,2)==foreground&&(GetWindowLong(foreground,-20).ToInt64()&8)==0;}
 public static IntPtr Show(int x,int y){var h=CreateWindowEx(0x08000080,"STATIC","Controlled edge occlusion",0x90000100,x-100,y-100,200,200,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);if(h==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x13);return h;}
}
'@
$previousDpi=[DesktopAudit]::SetThreadDpiAwarenessContext([intptr](-4))
if($previousDpi -eq [intptr]::Zero){throw 'Could not switch the test thread to physical monitor coordinates'}
$cursor=[DesktopAudit]::Cursor()
function Log-Lines { @(Get-Content (Join-Path $data 'desktop-validation.log') -ErrorAction SilentlyContinue) }
function Trigger-Count($kind){@((Log-Lines)|Where-Object{$_ -match "HOVER $kind "}).Count}
function Open-FromStrip {
 $w=Owned '侧边条';[DesktopAudit]::Move($w.X+[int]($w.Width/2),$w.Y+[int]($w.Height/2))
 Wait-For {Owned '按钮0'} 'hover open'
}
function Stop-Owned {
 $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
 $scope=$sid+[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($data)).ToUpperInvariant()
 $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($scope)))
 $pipe=[IO.Pipes.NamedPipeClientStream]::new('.','DlutTimetable-'+$hash.Substring(0,24),[IO.Pipes.PipeDirection]::Out)
 try{$pipe.Connect(3000);$pipe.WriteByte(2);$pipe.Flush()}finally{$pipe.Dispose()}
 Check "$label normal exit" ($process.WaitForExit(10000) -and $process.ExitCode -eq 0)
}
try {
 $levels=if($DesktopCoverOnly){@(0)}else{0..1}
 foreach($direction in 0..3){foreach($level in $levels){
  $process=$null;$cover=[intptr]::Zero;$label="edge-$direction level-$level"
  $data=Join-Path $root ('artifacts/edge-interaction-'+[guid]::NewGuid().ToString('N'))
  New-Item -ItemType Directory -Path $data|Out-Null
  @{schemaVersion=1;state=2;edgeDirection=$direction;edgeLevel=$level}|ConvertTo-Json|Set-Content (Join-Path $data 'settings.json') -Encoding utf8
  try {
   [DesktopAudit]::Move(300,300)
   $process=Start-Process -FilePath (Join-Path $root '.tools/dotnet/dotnet.exe') -ArgumentList @('"'+$app+'"','--desktop-demo','--data-directory','"'+$data+'"') -WindowStyle Hidden -PassThru
   $null=$process.Handle
   Wait-For {
    $candidate=Owned '侧边条';if(!$candidate){return $false}
    $vertical=$direction -in @(0,2);$factor=$candidate.Dpi/96
    $area=[EdgeCover]::WorkArea([intptr]$candidate.Hwnd)
    $size=if($vertical){$candidate.Width -eq [math]::Round(6*$factor) -and $candidate.Height -eq [math]::Round(64*$factor)}else{$candidate.Width -eq [math]::Round(64*$factor) -and $candidate.Height -eq [math]::Round(6*$factor)}
    $anchored=switch($direction){0 {$candidate.X -eq $area[0]} 1 {$candidate.Y -eq $area[1]} 2 {$candidate.X+$candidate.Width -eq $area[2]} 3 {$candidate.Y+$candidate.Height -eq $area[3]}}
    $centered=if($vertical){[math]::Abs($candidate.Y-($area[1]+$area[3]-$candidate.Height)/2) -le 1}else{[math]::Abs($candidate.X-($area[0]+$area[2]-$candidate.Width)/2) -le 1}
    $size -and $anchored -and $centered
   } 'strip positioned at final size'
   $w=Owned '侧边条';$x=$w.X+[int]($w.Width/2);$y=$w.Y+[int]($w.Height/2)
   if($DesktopCoverOnly){
    $focus=[DesktopAudit]::GetForegroundWindow()
    $hit=[intptr][DesktopAudit]::Hit($x,$y)
    $kind='ordinary-foreground'
    if(![EdgeCover]::IsOrdinaryForegroundHit($hit,$focus)){
     $cover=[EdgeCover]::Show($x,$y)
     $kind='owned-ordinary-cover'
     Wait-For {[DesktopAudit]::Hit($x,$y) -eq $cover.ToInt64()} 'ordinary cover hit'
     $hit=$cover
    }
    $openedBefore=Trigger-Count 'Open'
    [DesktopAudit]::Move($x,$y)
    $deadline=[DateTime]::UtcNow.AddMilliseconds(1300)
    while([DateTime]::UtcNow -lt $deadline){
     if([DesktopAudit]::Hit($x,$y) -ne $hit.ToInt64() -or [DesktopAudit]::GetForegroundWindow() -ne $focus){throw "Cover changed during hover: $label"}
     if(Owned '周课表'){throw "Covered desktop strip opened: $label"}
     Start-Sleep -Milliseconds 40
    }
    Check "$label covered strip never opens" ($openedBefore -eq (Trigger-Count 'Open'))
    Check "$label hover preserves foreground" ([DesktopAudit]::GetForegroundWindow() -eq $focus)
    Stop-Owned
    $cases.Add(@{edge=$direction;level=$level;dpi=$w.Dpi;cover=$kind;coverVerified=$true;uncoveredHover=$false;log=@(Log-Lines)})
    Write-Output "$label passed with $kind"
    continue
   }
   $cover=[EdgeCover]::Show($x,$y)
   Write-Output "Layer probe $label strip=$($w.Hwnd) cover=$cover point=$x,$y hit=$([DesktopAudit]::DescribeHit($x,$y))"
   $expectedHit=if($level -eq 0){$cover.ToInt64()}else{$w.Hwnd}
   $hit=[DesktopAudit]::Hit($x,$y)
   if($hit -ne $expectedHit){
    try{Wait-For { [DesktopAudit]::Hit($x,$y) -eq $expectedHit } 'cover layering'}
    catch{
     $hit=[DesktopAudit]::Hit($x,$y)
     if($process.HasExited -or $hit -in @($w.Hwnd,$cover.ToInt64())){throw}
     Stop-Owned
     $cases.Add(@{edge=$direction;level=$level;dpi=$w.Dpi;strip=@($w.X,$w.Y,$w.Width,$w.Height);coverVerified=$false;uncoveredHover=$false;obstruction=[DesktopAudit]::DescribeHit($x,$y);log=@(Log-Lines)})
     Write-Output "$label controlled cover could not be exercised because another window wins the hit test"
     continue
    }
   }
   $focus=[DesktopAudit]::GetForegroundWindow()
   [DesktopAudit]::Move($x,$y);Start-Sleep -Milliseconds 1250
   if($level -eq 0){
    Check "$label covered strip never opens" (!(Owned '周课表') -and (Trigger-Count 'Open') -eq 0)
   }else{
    Wait-For {Owned '按钮0'} 'topmost hover over ordinary window'
    Check "$label visible topmost strip opens" ([bool](Owned '周课表'))
   }
   Check "$label hover preserves foreground" ([DesktopAudit]::GetForegroundWindow() -eq $focus)
   [EdgeCover]::DestroyWindow($cover)|Out-Null;$cover=[intptr]::Zero
   [DesktopAudit]::Move(300,300);Start-Sleep -Milliseconds 150
   if($level -eq 0 -and [DesktopAudit]::Hit($x,$y) -ne $w.Hwnd){
    # A window outside the test still covers the desktop layer. Keep its
    # stacking state and record which part of this case could be exercised.
    $obstruction=[DesktopAudit]::DescribeHit($x,$y)
    Stop-Owned
    $cases.Add(@{edge=$direction;level=$level;dpi=$w.Dpi;strip=@($w.X,$w.Y,$w.Width,$w.Height);coverVerified=$true;uncoveredHover=$false;obstruction=$obstruction;log=@(Log-Lines)})
    Write-Output "$label covered behavior passed; desktop remains occluded"
    continue
   }
   if(!(Owned '按钮0')){Open-FromStrip}
   $w=Owned '侧边条';$x=$w.X+[int]($w.Width/2);$y=$w.Y+[int]($w.Height/2)
   # Leaving less than one second then returning must cancel the pending close.
   [DesktopAudit]::Move(10,10);Start-Sleep -Milliseconds 650
   [DesktopAudit]::Move($x,$y);Start-Sleep -Milliseconds 550
   Check "$label reentry cancels close" ([bool](Owned '按钮0'))
   $closeBefore=Trigger-Count 'Close'
   [DesktopAudit]::Move(10,10)
   Wait-For { (Trigger-Count 'Close') -gt $closeBefore } 'closing trigger'
   Start-Sleep -Milliseconds 45
   [DesktopAudit]::Move($x,$y)
   Wait-For {Owned '按钮0'} 'closing reversed'
   Start-Sleep -Milliseconds 300
   Check "$label reverse survives old completion" ([bool](Owned '按钮0'))
   Invoke-Control '按钮0' '设置';Wait-For {Owned '设置'} 'settings popup'
   [DesktopAudit]::Move(10,10);Start-Sleep -Milliseconds 1250
   Check "$label settings suspends auto close" ([bool](Owned '周课表'))
   (Element '设置').GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
   Wait-For {!(Owned '设置')} 'settings closed'
   Start-Sleep -Milliseconds 650
   Check "$label settings close restarts wait" ([bool](Owned '周课表'))
   Wait-For {!(Owned '周课表')} 'eventual close'
   Check "$label close returns strip only" ([bool](Owned '侧边条') -and !(Owned '按钮0'))
   Open-FromStrip
   Invoke-Control '按钮0' '设置';Wait-For {Named (Element '设置') '通用'} 'general tab'
   (Named (Element '设置') '通用').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
   Invoke-Control '设置' '退出程序'
   Check "$label normal exit" ($process.WaitForExit(10000) -and $process.ExitCode -eq 0)
   $cases.Add(@{edge=$direction;level=$level;dpi=$w.Dpi;strip=@($w.X,$w.Y,$w.Width,$w.Height);coverVerified=$true;uncoveredHover=$true;log=@(Log-Lines)})
   Write-Output "$label passed"
  } finally {
   if($cover -ne [intptr]::Zero){[EdgeCover]::DestroyWindow($cover)|Out-Null}
   if($process){if(!$process.HasExited){$process.Kill($true);$process.WaitForExit()};$process.Dispose()}
  }
 }}
 $reportName=if($DesktopCoverOnly){'desktop-edge-cover.json'}else{'edge-interaction.json'}
 @{capturedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');checks=$checks;cases=$cases;desktopCoverOnly=[bool]$DesktopCoverOnly;allHoverCasesExercised=(@($cases|Where-Object {!$_.uncoveredHover}).Count -eq 0);note='Ordinary cover and real pointer on current physical monitor/DPI. Desktop cover-only mode exercises prevention of hover behind an ordinary window.'}|ConvertTo-Json -Depth 6|Set-Content (Join-Path $ReportDirectory $reportName) -Encoding utf8
 Write-Output "Edge interaction: $($checks.Count) checks passed."
} catch {
 @{error=$_.Exception.ToString();checks=$checks;cases=$cases;dataDirectory=$data;log=@(Log-Lines)}|ConvertTo-Json -Depth 6|Set-Content (Join-Path $ReportDirectory 'edge-interaction-failure.json') -Encoding utf8
 throw
} finally {
 try{[DesktopAudit]::Move($cursor[0],$cursor[1])}
 finally{[void][DesktopAudit]::SetThreadDpiAwarenessContext($previousDpi)}
}
