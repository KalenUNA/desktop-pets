param([ValidateSet('Public','Personal')][string]$Edition='Public')
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot 'src'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if(!(Test-Path -LiteralPath $compiler)){$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'}
$exe='desktop pets.exe'
if($Edition -eq 'Personal'){$exe='desktop pets - personal.exe'}
$opts=@('/nologo','/optimize+','/target:winexe','/platform:anycpu','/reference:System.Drawing.dll','/reference:System.Web.Extensions.dll','/reference:System.Runtime.WindowsRuntime.dll','/reference:System.Runtime.dll','/reference:Microsoft.VisualBasic.dll','/reference:System.Windows.Forms.dll',('/out:'+(Join-Path $PSScriptRoot $exe)))
if($Edition -eq 'Personal'){$opts+='/define:PERSONAL_EDITION'}
$metadata=Join-Path $env:WINDIR 'System32/WinMetadata'
foreach($name in 'Windows.Devices','Windows.Foundation'){$opts+=('/reference:'+(Join-Path $metadata "$name.winmd"))}
$wpf=Join-Path (Split-Path $compiler) 'WPF'
foreach($name in 'WindowsBase','UIAutomationClient','UIAutomationTypes'){$opts+=('/reference:'+(Join-Path $wpf "$name.dll"))}
$icon=Join-Path $src 'crow-head.ico'
$opts+=@('/win32icon:'+$icon)
$opts+=('/resource:'+$icon+',crow-head.ico')
$opts+='/reference:System.Security.dll'
foreach($pet in 'rat','cat','crow'){$opts+=('/resource:'+(Join-Path $src "poses/$pet.png")+",$pet.png")}
foreach($cue in 'Step','Rustle','Grab','Squeak','Mew','Caw','Bark'){
    $opts+=('/resource:'+(Join-Path $src "sounds/$cue.wav")+",sounds.$cue.wav")
}
$opts+=@(Get-ChildItem -LiteralPath $src -Filter '*.cs' | Where-Object Name -NE 'LiquidChat.cs' | Select-Object -ExpandProperty FullName)
& $compiler @opts
exit $LASTEXITCODE
