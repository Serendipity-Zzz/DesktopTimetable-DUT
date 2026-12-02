param(
 [Parameter(Mandatory)][string]$OutputDirectory,
 [Parameter(Mandatory)][string]$BuildDirectory,
 [ValidateSet('Debug','Release')][string]$Configuration='Debug'
)
$ErrorActionPreference='Stop'
$OutputDirectory=[IO.Path]::GetFullPath($OutputDirectory)
$BuildDirectory=[IO.Path]::GetFullPath($BuildDirectory)
$vswhere=Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Microsoft Visual Studio/Installer/vswhere.exe'
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if(!$vs){throw 'Visual Studio C++ x64 Build Tools and the Windows SDK are required'}
Import-Module (Join-Path $vs 'Common7/Tools/Microsoft.VisualStudio.DevShell.dll')
Enter-VsDevShell -VsInstallPath $vs -SkipAutomaticLocation -DevCmdArguments '-arch=x64 -host_arch=x64'
New-Item -ItemType Directory -Path $OutputDirectory,$BuildDirectory -Force|Out-Null
$iconDirectory=Join-Path $PSScriptRoot '../src/DlutTimetable.Desktop/Assets'
$resource=Join-Path $BuildDirectory 'launcher.res'
Push-Location $iconDirectory
try {
 & rc.exe /nologo "/fo$resource" (Join-Path $PSScriptRoot 'windows-launcher.rc')
 if($LASTEXITCODE -ne 0){throw 'Launcher resource compilation failed'}
} finally {Pop-Location}
$optimization=if($Configuration -eq 'Release'){'/O2'}else{'/Od'}
$options=@('/nologo','/W4','/WX','/utf-8','/MT',$optimization)
$executable=Join-Path $OutputDirectory 'Timetable.exe'
$object=Join-Path $BuildDirectory 'Timetable.obj'
& cl.exe @options "/Fe$executable" "/Fo$object" (Join-Path $PSScriptRoot 'windows-launcher.c') $resource /link /SUBSYSTEM:WINDOWS user32.lib
if($LASTEXITCODE -ne 0){throw 'Timetable.exe compilation failed'}
