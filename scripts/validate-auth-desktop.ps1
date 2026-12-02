param([switch]$ManualOnly,[string]$AppPath,[ValidateRange(1,10)][int]$Cycles=1,[switch]$SettingsCancel,
 [switch]$OfflineFixture,[string]$ReportFile,[ValidateSet('ExplicitExit','ParentCrash')][string]$ExitScenario)
if($SettingsCancel -and !$ManualOnly){throw 'SettingsCancel requires ManualOnly'}
if($ExitScenario -and $ManualOnly){throw 'ExitScenario requires an exit observation'}
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
Add-Type -AssemblyName UIAutomationClient;Add-Type -AssemblyName UIAutomationTypes
$helper=[regex]::Match((Get-Content (Join-Path $PSScriptRoot 'smoke-desktop.ps1') -Raw),"(?s)Add-Type @'\r?\n(.*?)\r?\n'@")
if(!$helper.Success){throw 'Owned-window helper missing'}
Add-Type -TypeDefinition $helper.Groups[1].Value
$dotnet=Join-Path $root '.tools/dotnet/dotnet.exe'
$app=Join-Path $root 'src/DlutTimetable.Desktop/bin/Release/net10.0-windows10.0.19041.0/DlutTimetable.Desktop.dll'
if($AppPath){$app=(Resolve-Path -LiteralPath $AppPath).Path}
if($OfflineFixture -and !$AppPath){throw 'An offline fixture requires an explicit local build'}
$output=if($SettingsCancel){'recovery-worker-ui.json'}elseif($ManualOnly){'manual-refresh-ui.json'}else{'auth-desktop.json'}
if(!$ReportFile){$ReportFile=Join-Path $root ('docs/validation/'+$output)}
$ReportFile=[IO.Path]::GetFullPath($ReportFile)
New-Item -ItemType Directory -Force -Path (Split-Path $ReportFile -Parent)|Out-Null
$runKey='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if(!$OfflineFixture){$before=(Get-ItemProperty -LiteralPath $runKey -Name DlutDesktopTimetable -ErrorAction SilentlyContinue).DlutDesktopTimetable}
$samples=[System.Collections.Generic.List[object]]::new()
function Named($element,[string]$name){$element.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::NameProperty,$name))}
function Wait-For([scriptblock]$condition){
 $deadline=[DateTime]::UtcNow.AddSeconds(15)
 while([DateTime]::UtcNow -lt $deadline){$value=&$condition;if($value){return $value};Start-Sleep -Milliseconds 50};throw "Auth desktop observation timed out: $mode / $stage"
}
function Owned-Tree([int]$owner){
 $tree=@($owner);$all=@(Get-CimInstance Win32_Process)
 do{$added=@($all|Where-Object{$_.ParentProcessId -in $tree -and $_.ProcessId -notin $tree}|ForEach-Object{[int]$_.ProcessId});$tree+=$added}while($added.Count)
 return $tree
}
$modes=if($ManualOnly){@(1..$Cycles|ForEach-Object {'CancelRetry'})}elseif($ExitScenario){@($ExitScenario)}else{@('ExplicitExit','ParentCrash')}
$proxy=$null
try {
if($OfflineFixture){
 # A listener that never forwards requests keeps WebView2 on the isolated loopback route.
 $proxy=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
 $proxy.Start()
}
foreach($mode in $modes){
 $data=Join-Path $root ('artifacts/auth-desktop-'+$mode+'-'+[Guid]::NewGuid().ToString('N'))
 New-Item -ItemType Directory -Path $data | Out-Null
 $start=[Diagnostics.ProcessStartInfo]::new($dotnet)
 $start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
 foreach($arg in $app,'--data-directory',$data){$start.ArgumentList.Add($arg)}
 if($OfflineFixture){
  $start.Environment['WEBVIEW2_USER_DATA_FOLDER']=Join-Path $data 'webview'
  $start.Environment['WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS']=('--proxy-server=http://127.0.0.1:{0} --disable-background-networking' -f $proxy.LocalEndpoint.Port)
 }
 $process=[Diagnostics.Process]::Start($start)
 $null=$process.Handle
 try {
  $stage='settings'
  $settingsWindow=Wait-For {[DesktopAudit]::Windows($process.Id)|Where-Object {$_.Visible -and $_.Title -eq '大工课表 · 设置'}|Select-Object -First 1}
  $settings=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$settingsWindow.Hwnd)
  if(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id) AND Name='DlutTimetable.AuthWorker.exe'"){throw 'Startup opened a school worker'}
  $cacheBefore=(Get-FileHash -LiteralPath (Join-Path $data 'timetable.db')).Hash
  $stage='settings data tab'
  $dataTab=Wait-For {Named ([System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$settingsWindow.Hwnd)) '数据与账号'}
  $dataTab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
  $login=Wait-For {Named $settings '从学校刷新课表'}
  if(!$login.Current.IsEnabled){throw 'Ordinary session login unavailable'}
  $login.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  $stage='worker process'
  $worker=Wait-For {Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id) AND Name='DlutTimetable.AuthWorker.exe'"|Select-Object -First 1}
  $stage='worker window'
  $workerWindow=Wait-For {[DesktopAudit]::Windows($worker.ProcessId)|Where-Object Title -eq '大工课表 · 学校登录'|Select-Object -First 1}
  $workerElement=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$workerWindow.Hwnd)
  $readyMatch=[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'AuthBrowserState')
  $stage='browser ready'
  $null=Wait-For {
   $workerElement=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$workerWindow.Hwnd)
   $state=$workerElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$readyMatch)
   $state -and $state.Current.HelpText -eq 'browser-ready'
  }
  $workerElement=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$workerWindow.Hwnd)
  $browserChromeStatus=$workerElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants,$readyMatch).Current.Name
  if($OfflineFixture -and !(Test-Path -LiteralPath (Join-Path $data 'webview'))){throw 'WebView2 did not create the isolated profile'}
  $cancelledTree=@()
  if($ManualOnly){
   $cancelledTree=@(Owned-Tree $worker.ProcessId)
   if($cancelledTree.Count -lt 2){throw 'Browser-ready worker had no observed child process'}
   $cancelledProcess=[Diagnostics.Process]::GetProcessById($worker.ProcessId);$null=$cancelledProcess.Handle
   $settings=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$settingsWindow.Hwnd)
   if((Named $settings '从学校刷新课表').Current.IsEnabled){throw 'Refresh not disabled while busy'}
   if(@(Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id) AND Name='DlutTimetable.AuthWorker.exe'").Count -ne 1){throw 'Multiple refresh workers'}
   $cancel=if($SettingsCancel){Named $settings '取消学校读取'}else{
    $workerElement.FindFirst([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty,'AuthCancel'))
   }
   $cancel.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
   $stage='cancel cleanup'
   try{if(!$cancelledProcess.WaitForExit(10000) -or $cancelledProcess.ExitCode -ne 0){throw 'Captured worker process did not exit normally after cancellation'}}finally{$cancelledProcess.Dispose()}
   $null=Wait-For {@($cancelledTree|Where-Object {Get-Process -Id $_ -ErrorAction SilentlyContinue}).Count -eq 0}
   $stage='retry admission';$null=Wait-For {
    $script:settings=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$settingsWindow.Hwnd)
    (Named $settings '从学校刷新课表').Current.IsEnabled
   }
   if((Get-FileHash -LiteralPath (Join-Path $data 'timetable.db')).Hash -cne $cacheBefore){throw 'Cancellation changed the cache'}
   (Named $settings '从学校刷新课表').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
   $stage='retry worker';$worker=Wait-For {Get-CimInstance Win32_Process -Filter "ParentProcessId=$($process.Id) AND Name='DlutTimetable.AuthWorker.exe'"|Select-Object -First 1}
  }
  $tree=@(Owned-Tree $worker.ProcessId)
  $watch=[Diagnostics.Stopwatch]::StartNew()
  if($mode -ne 'ParentCrash'){
   (Named $settings '通用').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
   (Named $settings '退出程序').GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
  }else{
   # Only the exact Process instance launched above is crashed. No name-based tree termination.
   $process.Kill($false)
  }
  if(!$process.WaitForExit(10000)){throw 'Parent exit exceeded deadline'}
  $stage='owned group exit'
  $null=Wait-For {@($tree|Where-Object{Get-Process -Id $_ -ErrorAction SilentlyContinue}).Count -eq 0}
  $passed=$watch.ElapsedMilliseconds -lt 10000 -and ($mode -eq 'ParentCrash' -or $process.ExitCode -eq 0)
  $samples.Add(@{mode=$mode;passed=$passed;parentPid=$process.Id;workerPid=$worker.ProcessId;observedOwnedProcessIds=$tree;cancelledBrowserGroup=$cancelledTree;cancelledBrowserGroupGone=($ManualOnly -and $cancelledTree.Count -gt 0);elapsedMs=$watch.Elapsed.TotalMilliseconds;exitCode=$process.ExitCode;remainingObservedProcesses=0;browserChromeStatus=$browserChromeStatus})
 } finally {if(!$process.HasExited){$process.Kill($false);$process.WaitForExit()};$process.Dispose()}
}
} finally {if($proxy){$proxy.Stop()}}
$unchanged=$null
if(!$OfflineFixture){
 $after=(Get-ItemProperty -LiteralPath $runKey -Name DlutDesktopTimetable -ErrorAction SilentlyContinue).DlutDesktopTimetable
 $unchanged=$before -ceq $after
}
@{capturedAtUtc=[DateTimeOffset]::UtcNow.ToString('O');samples=$samples;realStartupRegistrationUnchanged=$unchanged;offlineFixture=[bool]$OfflineFixture;settingsCancel=[bool]$SettingsCancel;manualOnly=$ManualOnly.IsPresent;cycles=$Cycles;scope='Isolated desktop, user refresh entry and owned browser cleanup. ManualOnly checks no startup worker, busy gate, cancellation cache preservation and explicit retry. Each cycle cancels one browser-ready worker then exits while the retry worker starts. No credentials entered or timetable fetched.'}|ConvertTo-Json -Depth 6|Set-Content -LiteralPath $ReportFile -Encoding utf8
if($unchanged -eq $false -or @($samples|Where-Object{!$_.passed}).Count){throw 'Auth desktop lifecycle checks failed'}
Write-Output ('Auth desktop: '+$samples.Count+' scenarios passed.')
