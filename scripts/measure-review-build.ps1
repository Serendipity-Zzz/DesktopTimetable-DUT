param(
 [ValidateRange(0,3600)][int]$WarmupSeconds=300,
 [ValidateRange(1,86400)][int]$SampleSeconds=600,
 [ValidateRange(1,60)][int]$IntervalSeconds=5,
 [ValidateSet('ClearFrosted','LiquidEdge','Solid')][string]$Material='ClearFrosted',
 [ValidateRange(0,30)][int]$SettingsCycles=0,
 [ValidateRange(0,50)][int]$WeekChanges=0,
 [ValidateRange(0,30)][int]$MaterialCycles=0,
 [ValidateRange(0,100)][int]$SceneCycles=0,
 [switch]$VerifySettingsPages,
 [switch]$VerifySettingsRetry,
 [switch]$CaptureHeapDump,
 [switch]$InspectResidentMemory,
 [string]$BuildArtifactsDirectory
)
# Local Debug observation only. Never discovers/updates a release or personal session.
$ErrorActionPreference='Stop'
if($MaterialCycles -gt 0 -and $Material -ne 'LiquidEdge'){throw 'Material cycles require the LiquidEdge fixture to start and end in the same GPU-backed presentation.'}
$root=Split-Path $PSScriptRoot -Parent
$dotnet=Join-Path $root '.tools/dotnet/dotnet.exe'
$application=Join-Path $root 'src/DlutTimetable.Desktop/bin/Debug/net10.0-windows10.0.19041.0/DlutTimetable.Desktop.exe'
$fixture=Join-Path $root 'tools/ResourceFixture/bin/Debug/net10.0/ResourceFixture.dll'
if($BuildArtifactsDirectory){
 $buildArtifacts=(Resolve-Path -LiteralPath $BuildArtifactsDirectory).ProviderPath
 $application=Join-Path $buildArtifacts 'bin/DlutTimetable.Desktop/debug/DlutTimetable.Desktop.exe'
 $fixture=Join-Path $buildArtifacts 'bin/ResourceFixture/debug/ResourceFixture.dll'
}
if(!(Test-Path -LiteralPath $application) -or !(Test-Path -LiteralPath $fixture)){
 throw 'Build the solution and tools/ResourceFixture in Debug before measuring.'
}
$directory=Join-Path $root ('artifacts/review-resource-'+[guid]::NewGuid().ToString('N'))
$data=Join-Path $directory 'data'
& $dotnet $fixture $data (Join-Path $root 'fixtures/dlut/synthetic-term.json') $Material
if($LASTEXITCODE -ne 0){throw 'Isolated fixture preparation failed'}
$buildApplication=$application
# Freeze a framework-dependent Debug copy for this observation. Later local
# builds cannot change its DLLs, and this is never a release/install directory.
$appDirectory=Join-Path $directory 'app'
Copy-Item -LiteralPath (Split-Path $buildApplication -Parent) -Destination $appDirectory -Recurse
$application=Join-Path $appDirectory 'DlutTimetable.Desktop.exe'
$database=Join-Path $data 'timetable.db'
$before=(Get-FileHash -LiteralPath $database).Hash
Add-Type @'
using System;using System.Collections.Generic;using System.Runtime.InteropServices;using System.Text;
public static class ReviewWindows {
 delegate bool Callback(IntPtr h,IntPtr p);
 [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback,IntPtr parameter);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,StringBuilder title,int count);
 [DllImport("user32.dll",SetLastError=true)] static extern IntPtr SendMessageTimeoutW(IntPtr h,uint message,UIntPtr w,IntPtr l,uint flags,uint timeout,out UIntPtr result);
 [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process,uint flags);
 [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window,out Rect rect);
 public static string[] VisibleTitles(int pid){var names=new List<string>();
  EnumWindows((h,p)=>{GetWindowThreadProcessId(h,out var owner);if(owner==(uint)pid&&IsWindowVisible(h)){
   var title=new StringBuilder(128);GetWindowText(h,title,title.Capacity);names.Add(title.ToString());}return true;},IntPtr.Zero);return names.ToArray();}
 static IntPtr Find(int pid,string name){var found=IntPtr.Zero;EnumWindows((h,p)=>{
  GetWindowThreadProcessId(h,out var owner);if(owner==(uint)pid&&IsWindowVisible(h)){var title=new StringBuilder(128);GetWindowText(h,title,title.Capacity);if(title.ToString()==name){found=h;return false;}}return true;},IntPtr.Zero);return found;}
 static void Send(int pid,string name,uint message,UIntPtr w,IntPtr l){var h=Find(pid,name);if(h==IntPtr.Zero)throw new InvalidOperationException("Owned control missing: "+name);
  GetWindowThreadProcessId(h,out var owner);if(owner!=(uint)pid)throw new InvalidOperationException("Window owner changed");
  if(SendMessageTimeoutW(h,message,w,l,3,3000,out var result)==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());}
 public static void ClickCommand(int pid,int index){var title="大工课表 · 按钮"+index;var point=new IntPtr((10<<16)|10);
  Send(pid,title,0x201,new UIntPtr(1),point);Send(pid,title,0x202,UIntPtr.Zero,point);}
 public static void OpenSettings(int pid)=>ClickCommand(pid,0);
 public static void CloseSettings(int pid)=>Send(pid,"大工课表 · 设置",0x10,UIntPtr.Zero,IntPtr.Zero);
 public static IntPtr SettingsWindow(int pid)=>Find(pid,"大工课表 · 设置");
 public static IntPtr TimetableWindow(int pid)=>Find(pid,"大工课表 · 周课表");
 public static void TogglePin(int pid)=>ClickCommand(pid,3);

}
'@
$start=[Diagnostics.ProcessStartInfo]::new($application)
$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
$start.Environment['DOTNET_ROOT']=Split-Path $dotnet -Parent
$start.Environment['DOTNET_ROOT_X64']=Split-Path $dotnet -Parent
$start.ArgumentList.Add('--data-directory');$start.ArgumentList.Add($data);$start.ArgumentList.Add('--background')
$buildFiles=@(Get-ChildItem -LiteralPath (Split-Path $application -Parent) -File |
 Where-Object {$_.Name -like 'DlutTimetable*.dll' -or $_.Name -eq 'DlutTimetable.Desktop.runtimeconfig.json'} |
 ForEach-Object {@{name=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
$process=[Diagnostics.Process]::Start($start);$null=$process.Handle
$owner=[ordered]@{
 rootPid=$process.Id;rootStartedUtc=$process.StartTime.ToUniversalTime().ToString('O');application=$application;
 buildSource=$buildApplication;isolatedDebugCopy=$true;
 dataDirectory=$data;configuration='Debug';material=$Material;measurementDirectory=(Join-Path $directory 'measurement');
 plannedWarmupSeconds=$WarmupSeconds;plannedSteadySeconds=$SampleSeconds;intervalSeconds=$IntervalSeconds;
 samplerPid=$PID;samplerStartedUtc=(Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('O');version='local-unreleased'
 buildFiles=$buildFiles
}
$owner|ConvertTo-Json -Depth 6|Set-Content -LiteralPath (Join-Path $directory 'owner.json') -Encoding utf8NoBOM
Write-Output ('Isolated observation owner: '+(Join-Path $directory 'owner.json'))
$failure=$null;$normalExit=$false;$summary=$null;$gpuObserved=$false;$completedCycles=0;$settingsWarmupCycles=0
$cycleSamples=[Collections.Generic.List[object]]::new()
$verifiedPages=[Collections.Generic.List[string]]::new()
$settingsWriteBeforeCycles=$null;$settingsWriteAfterCycles=$null
$settingsRetry=$null
$heapDump=$null
$residentMemoryReport=$null
$completedWeekChanges=0
$completedMaterialCycles=0
$completedSceneCycles=0
$materialSamples=[Collections.Generic.List[object]]::new()
function SendReviewCommand([byte]$command){
 if($process.HasExited -or $process.StartTime.ToUniversalTime().Ticks -ne ([datetimeoffset]$owner.rootStartedUtc).UtcTicks -or $process.Path -ne $application){throw 'Owned process identity changed'}
 $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
 $scope=$sid+[IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($data)).ToUpperInvariant()
 $hash=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($scope)))
 $pipe=[IO.Pipes.NamedPipeClientStream]::new('.','DlutTimetable-'+$hash.Substring(0,24),[IO.Pipes.PipeDirection]::Out)
 try{$pipe.Connect(3000);$pipe.WriteByte($command);$pipe.Flush()}finally{$pipe.Dispose()}
}
function ReadReviewSettings{
 $stream=[IO.File]::Open((Join-Path $data 'settings.json'),[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
 $reader=[IO.StreamReader]::new($stream)
 try{$reader.ReadToEnd()|ConvertFrom-Json}finally{$reader.Dispose()}
}
function ChangeReviewWeek([bool]$next){
 $target=if($next){2}else{1}
 Add-Type -AssemblyName UIAutomationClient
 Add-Type -AssemblyName UIAutomationTypes
 $window=[System.Windows.Automation.AutomationElement]::FromHandle([ReviewWindows]::TimetableWindow($process.Id))
 $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::IsRangeValuePatternAvailableProperty,$true)
 $view=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
 if(!$view){throw 'Timetable week accessibility control missing'}
 $view.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue($target)
 WaitReview {try{(ReadReviewSettings).lastSelectedWeek -eq $target}catch [IO.IOException]{$false}} 'Week change did not persist the expected week'
 Start-Sleep -Milliseconds 150
}
function WaitReview([scriptblock]$condition,[string]$failureMessage){
 $until=[datetime]::UtcNow.AddSeconds(10)
 do{
  if($process.HasExited){throw 'Owned application exited during settings verification'}
  if(& $condition){return}
  Start-Sleep -Milliseconds 100
 }while([datetime]::UtcNow -lt $until)
 throw $failureMessage
}
function VerifySettingsWriteRetry{
 # Only the newly generated synthetic settings file is locked. Read sharing
 # permits loading it but denies the atomic replacement performed by SaveAsync.
 SettingsCycle
 $settingsPath=Join-Path $data 'settings.json'
 $logPath=Join-Path $data 'logs/runtime-diagnostics.jsonl'
 [ReviewWindows]::OpenSettings($process.Id)
 WaitReview { [ReviewWindows]::SettingsWindow($process.Id) -ne [IntPtr]::Zero } 'Settings did not open'
 Add-Type -AssemblyName UIAutomationClient
 Add-Type -AssemblyName UIAutomationTypes
 $window=[System.Windows.Automation.AutomationElement]::FromHandle([ReviewWindows]::SettingsWindow($process.Id))
 $condition=[System.Windows.Automation.AndCondition]::new(
  [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'通用'),
  [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::TabItem))
 $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
 $motion=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,'减少动画（≤120 ms）'))
 if(!$motion){throw 'Reduced motion setting missing'}
 Start-Sleep -Milliseconds 300
 $beforeBytes=[IO.File]::ReadAllBytes($settingsPath)
 $beforeSettings=[Text.Encoding]::UTF8.GetString($beforeBytes)|ConvertFrom-Json
 $expected=!$beforeSettings.reducedMotion
 $failureCount=@(Get-Content -LiteralPath $logPath|Where-Object {$_ -match '"Code":"SettingsWriteFailed"'}).Count
 $lock=[IO.File]::Open($settingsPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
 try{
  $motion.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
  WaitReview { @(Get-Content -LiteralPath $logPath|Where-Object {$_ -match '"Code":"SettingsWriteFailed"'}).Count -gt $failureCount } 'Write failure was not observed'
  if([Convert]::ToBase64String([IO.File]::ReadAllBytes($settingsPath)) -cne [Convert]::ToBase64String($beforeBytes)){throw 'Failed write changed persisted settings'}
 }finally{$lock.Dispose()}
 # Closing the popup changes no stored layout: this specifically exercises
 # the failure retry exception to the unchanged-scene write suppression.
 [ReviewWindows]::CloseSettings($process.Id)
 WaitReview {
  try{
   $stream=[IO.File]::Open($settingsPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
   $reader=[IO.StreamReader]::new($stream)
   try{($reader.ReadToEnd()|ConvertFrom-Json).reducedMotion -eq $expected}finally{$reader.Dispose()}
  }catch [IO.IOException]{$false}
 } 'Unchanged scene did not retry failed settings write'
 $recovered=Get-Content -LiteralPath $settingsPath -Raw|ConvertFrom-Json
 foreach($property in $beforeSettings.PSObject.Properties){
  if($property.Name -eq 'reducedMotion'){continue}
  if(($property.Value|ConvertTo-Json -Depth 10 -Compress) -cne ($recovered.($property.Name)|ConvertTo-Json -Depth 10 -Compress)){throw ('Retry changed unrelated setting: '+$property.Name)}
 }
 $savedAt=[IO.File]::GetLastWriteTimeUtc($settingsPath)
 SettingsCycle
 Start-Sleep -Milliseconds 500
 if([IO.File]::GetLastWriteTimeUtc($settingsPath) -ne $savedAt){throw 'Successful retry did not restore unchanged-scene write suppression'}
 if(@(Get-ChildItem -LiteralPath $data -Filter 'settings.json.*.tmp').Count -ne 0){throw 'Failed write left temporary settings files'}
 return @{failureObserved=$true;originalPreserved=$true;retriedOnUnchangedScene=$true;unrelatedSettingsPreserved=$true;subsequentPopupDidNotWrite=$true;temporaryFilesCleared=$true}
}
function CycleSnapshot([string]$phase){
 $process.Refresh()
 $cycleSamples.Add(@{phase=$phase;utc=[datetimeoffset]::UtcNow.ToString('O');privateBytes=$process.PrivateMemorySize64;workingSetBytes=$process.WorkingSet64;
   handles=$process.HandleCount;threads=$process.Threads.Count;gdi=[ReviewWindows]::GetGuiResources($process.Handle,0);user=[ReviewWindows]::GetGuiResources($process.Handle,1)})
}
function WaitReviewScene([int]$state,[string]$title,[bool]$panel,[bool]$edge){
 WaitReview {
  $titles=[ReviewWindows]::VisibleTitles($process.Id)
  if($titles -notcontains $title -or ($titles -contains '大工课表 · 周课表') -ne $panel -or
     ($titles -contains '大工课表 · GPU 边缘') -ne $edge){return $false}
  try{(ReadReviewSettings).state -eq $state}catch [IO.IOException]{$false}
 } ('Owned scene did not settle: '+$title+' / '+$state)
}
function SceneCycle([int]$cycle){
 $liquid=$Material -eq 'LiquidEdge'
 [ReviewWindows]::TogglePin($process.Id)
 WaitReviewScene 1 '大工课表 · 按钮1' $true $liquid
 [ReviewWindows]::ClickCommand($process.Id,1)
 WaitReviewScene 2 '大工课表 · 侧边条' $false $false
 CycleSnapshot ('scene-{0}-edge' -f $cycle)
 SendReviewCommand 1
 WaitReviewScene 0 '大工课表 · 按钮2' $true $liquid
 [ReviewWindows]::ClickCommand($process.Id,2)
 WaitReviewScene 3 '大工课表 · 悬浮球' $false $false
 CycleSnapshot ('scene-{0}-ball' -f $cycle)
 SendReviewCommand 1
 WaitReviewScene 0 '大工课表 · 按钮3' $true $liquid
 CycleSnapshot ('scene-{0}-restored' -f $cycle)
}
function FindReviewControl($element,[string]$name,$patternAvailable){
 $condition=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$name)
 if($patternAvailable){
  $condition=[System.Windows.Automation.AndCondition]::new($condition,
   [System.Windows.Automation.PropertyCondition]::new($patternAvailable,$true))
 }
 $element.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
}
function MaterialCycle([int]$cycle){
 Add-Type -AssemblyName UIAutomationClient
 Add-Type -AssemblyName UIAutomationTypes
 [ReviewWindows]::OpenSettings($process.Id)
 WaitReview { [ReviewWindows]::SettingsWindow($process.Id) -ne [IntPtr]::Zero } 'Settings did not open'
 $window=[System.Windows.Automation.AutomationElement]::FromHandle([ReviewWindows]::SettingsWindow($process.Id))
 $selectionItem=[System.Windows.Automation.AutomationElement]::IsSelectionItemPatternAvailableProperty
 $expandable=[System.Windows.Automation.AutomationElement]::IsExpandCollapsePatternAvailableProperty
 (FindReviewControl $window '材质与配色' $selectionItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
 WaitReview { $null -ne (FindReviewControl $window '背景材质' $expandable) } 'Material selector did not load'
 $combo=FindReviewControl $window '背景材质' $expandable
 $expand=$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
 $choices=[ordered]@{Solid='实色';ClearFrosted='轻透磨砂';LiquidEdge='液态边缘'}
 foreach($kind in $choices.Keys){
  $expand.Expand()
  $name=$choices[$kind]
  WaitReview { $null -ne (FindReviewControl $combo $name) } ('Material choice unavailable: '+$kind)
  $item=FindReviewControl $combo $name
  $selection=$null
  for($depth=0;$depth -lt 5 -and $item;$depth++){
   if($item.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)){break}
   $item=[System.Windows.Automation.TreeWalker]::RawViewWalker.GetParent($item)
  }
  if(!$selection){throw ('Material selection provider unavailable: '+$kind)}
  $selection.Select();$expand.Collapse()
  WaitReview {try{(ReadReviewSettings).material -eq $kind}catch [IO.IOException]{$false}} ('Material did not persist: '+$kind)
  $expectedEdge=$kind -eq 'LiquidEdge'
  WaitReview { ([ReviewWindows]::VisibleTitles($process.Id) -contains '大工课表 · GPU 边缘') -eq $expectedEdge } ('Unexpected GPU edge state: '+$kind)
  $phase=('material-{0}-{1}' -f $cycle,$kind)
  CycleSnapshot $phase
  $gpu=@(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory -Property Name,DedicatedUsage,SharedUsage -ErrorAction SilentlyContinue |
   Where-Object {$_.Name -match ('^pid_'+$process.Id+'_')})
  $materialSamples.Add(@{phase=$phase;kind=$kind;edgeVisible=$expectedEdge;
   gpuDedicatedBytes=if($gpu.Count){[long](($gpu|Measure-Object DedicatedUsage -Sum).Sum)}else{$null};
   gpuSharedBytes=if($gpu.Count){[long](($gpu|Measure-Object SharedUsage -Sum).Sum)}else{$null}})
 }
 [ReviewWindows]::CloseSettings($process.Id)
 WaitReview { [ReviewWindows]::SettingsWindow($process.Id) -eq [IntPtr]::Zero } 'Settings did not close after material cycle'
}
function SettingsCycle([bool]$visit=$false){
 $until=[datetime]::UtcNow.AddSeconds(10)
 while(!([ReviewWindows]::VisibleTitles($process.Id) -contains '大工课表 · 按钮0')){
  if($process.HasExited -or [datetime]::UtcNow -ge $until){throw 'Owned settings command did not become ready'}
  Start-Sleep -Milliseconds 50
 }
 [ReviewWindows]::OpenSettings($process.Id)
 $until=[datetime]::UtcNow.AddSeconds(10)
 while(!([ReviewWindows]::VisibleTitles($process.Id) -contains '大工课表 · 设置')){
  if($process.HasExited -or [datetime]::UtcNow -ge $until){throw 'Owned settings window did not open'}
  Start-Sleep -Milliseconds 50
 }
 Start-Sleep -Milliseconds 150
 if($visit){
  Add-Type -AssemblyName UIAutomationClient
  Add-Type -AssemblyName UIAutomationTypes
  $window=[System.Windows.Automation.AutomationElement]::FromHandle([ReviewWindows]::SettingsWindow($process.Id))
  $checks=@(
   @('布局与四态','等比缩放（780×468，固定 5:3）'),
   @('材质与配色','背景材质'),
   @('数据与账号','从学校刷新课表'),
   @('通用','退出程序'),
   @('布局与四态','等比缩放（780×468，固定 5:3）')
  )
  foreach($check in $checks){
   $condition=[System.Windows.Automation.AndCondition]::new(
    [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$check[0]),
    [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::TabItem))
   $tab=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$condition)
   if(!$tab){throw ('Missing settings tab: '+$check[0])}
   $tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
   $until=[datetime]::UtcNow.AddSeconds(10)
   do{
    $control=$window.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$check[1]))
    if($control -and !$control.Current.IsOffscreen){break}
    Start-Sleep -Milliseconds 50
   }while([datetime]::UtcNow -lt $until)
   if(!$control -or $control.Current.IsOffscreen){throw ('Selected settings page did not load: '+$check[0])}
   $verifiedPages.Add($check[0])
  }
 }
 [ReviewWindows]::CloseSettings($process.Id)
 $until=[datetime]::UtcNow.AddSeconds(10)
 while([ReviewWindows]::VisibleTitles($process.Id) -contains '大工课表 · 设置'){
  if($process.HasExited -or [datetime]::UtcNow -ge $until){throw 'Owned settings window did not close'}
  Start-Sleep -Milliseconds 50
 }
}
try{
 $deadline=[datetime]::UtcNow.AddSeconds(30)
 do{
  if($process.HasExited){throw 'Isolated application exited before readiness'}
  $titles=[ReviewWindows]::VisibleTitles($process.Id)
  $gpuObserved=$titles -contains '大工课表 · GPU 边缘'
  if(($titles -contains '大工课表 · 周课表') -and ($Material -ne 'LiquidEdge' -or $gpuObserved)){break}
  Start-Sleep -Milliseconds 100
 }while([datetime]::UtcNow -lt $deadline)
 if(!($titles -contains '大工课表 · 周课表') -or ($Material -eq 'LiquidEdge' -and !$gpuObserved)){
  throw 'Requested presentation did not become ready; no resource pass is inferred'
 }
 if($VerifySettingsPages){SettingsCycle $true}
 if($VerifySettingsRetry){$settingsRetry=VerifySettingsWriteRetry}
 if($WeekChanges -gt 0){
  WaitReview { [ReviewWindows]::VisibleTitles($process.Id) -contains '大工课表 · 按钮3' } 'Pin command did not become ready'
  [ReviewWindows]::TogglePin($process.Id)
  WaitReview {try{(ReadReviewSettings).state -eq 1}catch [IO.IOException]{$false}} 'Timetable did not enter movable mode'
  ChangeReviewWeek $true;ChangeReviewWeek $false
  for($i=0;$i -lt 30;$i++){Start-Sleep -Seconds 2;CycleSnapshot 'week-baseline'}
  for($i=0;$i -lt $WeekChanges;$i++){
   ChangeReviewWeek ($i%2 -eq 0);$completedWeekChanges++;CycleSnapshot ('week-'+$completedWeekChanges)
  }
  for($i=0;$i -lt 30;$i++){Start-Sleep -Seconds 2;CycleSnapshot 'week-settled'}
  Write-Output ('Completed '+$completedWeekChanges+' isolated week changes; starting resource sampling')
 }
 if($SettingsCycles -gt 0){
  SettingsCycle;$settingsWarmupCycles++ # Warm the settings layout/JIT once before the baseline.
  for($i=0;$i -lt 30;$i++){Start-Sleep -Seconds 2;CycleSnapshot 'baseline'}
  $settingsWriteBeforeCycles=[IO.File]::GetLastWriteTimeUtc((Join-Path $data 'settings.json'))
  for($i=0;$i -lt $SettingsCycles;$i++){SettingsCycle;$completedCycles++;CycleSnapshot ('settings-'+$completedCycles)}
  for($i=0;$i -lt 30;$i++){Start-Sleep -Seconds 2;CycleSnapshot 'settled'}
  $settingsWriteAfterCycles=[IO.File]::GetLastWriteTimeUtc((Join-Path $data 'settings.json'))
  Write-Output ('Completed '+$completedCycles+' isolated settings cycles; starting resource sampling')
 }
 if($MaterialCycles -gt 0){
  for($i=1;$i -le $MaterialCycles;$i++){MaterialCycle $i;$completedMaterialCycles++}
  for($i=0;$i -lt 30;$i++){Start-Sleep -Seconds 2;CycleSnapshot 'material-settled'}
  Write-Output ('Completed '+$completedMaterialCycles+' isolated material cycles; starting resource sampling')
 }
 if($SceneCycles -gt 0){
  SendReviewCommand 1
  WaitReviewScene 0 '大工课表 · 按钮3' $true ($Material -eq 'LiquidEdge')
  for($i=1;$i -le $SceneCycles;$i++){SceneCycle $i;$completedSceneCycles++}
  for($i=0;$i -lt 30;$i++){Start-Sleep -Seconds 2;CycleSnapshot 'scene-settled'}
  Write-Output ('Completed '+$completedSceneCycles+' isolated scene cycles; starting resource sampling')
 }
 & (Join-Path $PSScriptRoot 'measure-resource-budget.ps1') -RootProcessId $process.Id -ExpectedProcessName DlutTimetable.Desktop `
   -WarmupSeconds $WarmupSeconds -SampleSeconds $SampleSeconds -IntervalSeconds $IntervalSeconds -OutputDirectory $owner.measurementDirectory
 $summaryPath=Join-Path $owner.measurementDirectory 'summary.json'
 if(Test-Path -LiteralPath $summaryPath){$summary=Get-Content -LiteralPath $summaryPath -Raw|ConvertFrom-Json}
 if(!$summary -or !$summary.completedRequestedDuration -or $summary.readFailures -gt 0){throw 'Incomplete resource observation'}
 if($Material -eq 'LiquidEdge' -and !([ReviewWindows]::VisibleTitles($process.Id) -contains '大工课表 · GPU 边缘')){
  throw 'GPU edge was no longer active at the end of observation'
 }
 if($InspectResidentMemory){
  $residentMemoryReport=Join-Path $directory 'resident-memory.json'
  & (Join-Path $PSScriptRoot 'inspect-resident-modules.ps1') -RootProcessId $owner.rootPid `
    -ExpectedStartUtc $owner.rootStartedUtc -ExpectedExecutable $application -OutputFile $residentMemoryReport -Regions
 }
 if($CaptureHeapDump){
  # Diagnostic capture happens AFTER resource samples. It may suspend this
  # owned synthetic process and must not be used to improve budget readings.
  $dumpTool=Join-Path $root '.tools/diagnostics/dotnet-dump.exe'
  if(!(Test-Path -LiteralPath $dumpTool)){throw 'Local dotnet-dump tool missing'}
  if($process.HasExited -or $process.Path -ne $application -or $process.StartTime.ToUniversalTime().Ticks -ne ([datetimeoffset]$owner.rootStartedUtc).UtcTicks){throw 'Dump target identity changed'}
  $heapDump=Join-Path $directory 'settings-heap.dmp'
  $dumpStart=[Diagnostics.ProcessStartInfo]::new($dumpTool)
  $dumpStart.UseShellExecute=$false;$dumpStart.CreateNoWindow=$true
  $dumpStart.Environment['DOTNET_ROOT']=Split-Path $dotnet -Parent
  $dumpStart.Environment['DOTNET_ROOT_X64']=Split-Path $dotnet -Parent
  foreach($argument in @('collect','--process-id',[string]$process.Id,'--type','Heap','--output',$heapDump)){$dumpStart.ArgumentList.Add($argument)}
  $dumpProcess=[Diagnostics.Process]::Start($dumpStart)
  try{$dumpProcess.WaitForExit();if($dumpProcess.ExitCode -ne 0){throw 'Owned heap capture failed'}}finally{$dumpProcess.Dispose()}
 }
}catch{$failure=$_.Exception.Message}
finally{
 # Use the existing application shutdown command scoped to this unique data root.
 # This does not invoke UIA, terminate a process, or send input to any other HWND.
 try{
  if(!$process.HasExited){
   SendReviewCommand 2
   $normalExit=$process.WaitForExit(15000) -and $process.ExitCode -eq 0
  }
 }catch{if(!$failure){$failure='Graceful exit failed: '+$_.Exception.GetType().Name}}
 $report=[ordered]@{
  owner=$owner;failure=$failure;normalExit=$normalExit;retainedForInspection=(!$process.HasExited);
  databaseUnchanged=((Get-FileHash -LiteralPath $database).Hash -eq $before);startupRegistrationExercised=$false;
  gpuObservedAtStart=$gpuObserved;summary=$summary;formalResourceAcceptance=$false;
  settingsCyclesRequested=$SettingsCycles;settingsCyclesCompleted=$completedCycles;settingsWarmupCycles=$settingsWarmupCycles;cycleSamples=$cycleSamples.ToArray();
  verifiedSettingsPages=$verifiedPages.ToArray();
  settingsRetry=$settingsRetry;
  heapDump=$heapDump;
  residentMemoryReport=$residentMemoryReport;
  weekChangesRequested=$WeekChanges;weekChangesCompleted=$completedWeekChanges;
  materialCyclesRequested=$MaterialCycles;materialCyclesCompleted=$completedMaterialCycles;materialSamples=$materialSamples.ToArray();
  sceneCyclesRequested=$SceneCycles;sceneCyclesCompleted=$completedSceneCycles;
  settingsFileUnchangedDuringCycles=$(if($null -ne $settingsWriteBeforeCycles){$settingsWriteBeforeCycles -eq $settingsWriteAfterCycles}else{$null});
  scope='Unreleased Debug build, isolated validated synthetic cache, no demo mode or school requests. Actual display environment; not the prescribed Release hardware matrix.'
 }
 $report.buildUnchanged=(@($buildFiles|Where-Object {(Get-FileHash -LiteralPath (Join-Path (Split-Path $application -Parent) $_.name)).Hash -ne $_.sha256}).Count -eq 0)
 $report|ConvertTo-Json -Depth 10|Set-Content -LiteralPath (Join-Path $directory 'report.json') -Encoding utf8NoBOM
 Write-Output ('Review measurement report: '+(Join-Path $directory 'report.json'))
 $process.Dispose()
}
if($failure -or !$normalExit -or !$report.databaseUnchanged -or !$report.buildUnchanged){throw 'Review observation incomplete; inspect its report and owner, without restarting any retained process.'}
