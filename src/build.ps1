param([switch]$Test,[switch]$Local)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$framework = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath 'release.zip')) {
    Invoke-WebRequest -Uri 'https://github.com/Flowseal/zapret-discord-youtube/releases/download/2.0.0/zapret-discord-youtube-2.0.0.zip' -OutFile release.zip -UseBasicParsing
}
if ((Get-FileHash release.zip -Algorithm SHA256).Hash -ne 'D684DD566FF286A4C4FC5615E06455058859F01E98142E2853468A9509AC3D70') {throw 'Unexpected ZIP digest'}
$opts=@('/nologo','/utf8output','/optimize+','/platform:x64','/codepage:65001','/langversion:5','/win32icon:app.ico','/resource:release.zip,core.zip','/resource:guard.lua,guard.lua','/resource:app.ico,app.ico','/resource:active.ico,active.ico')
foreach($r in @('System','System.Core','System.Xml','System.Xaml','System.Drawing','System.Windows.Forms','System.IO.Compression','System.Web.Extensions','System.Security','System.ServiceProcess','System.Management','Microsoft.CSharp','WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase')){$opts+="/reference:$framework\$r.dll"}
$iconrefs=$opts | Where-Object { $_ -like '/reference:*' }
& "$framework\csc.exe" /nologo /nowarn:0649 /target:exe /out:BuildIcon.exe /define:ICON_BUILD /codepage:65001 @iconrefs Flame.cs Expressions.cs
if($LASTEXITCODE){throw 'Icon compilation failed'}
& '.\BuildIcon.exe'
if($LASTEXITCODE){throw 'Icon render failed'}
if(Test-Path 'style.xaml') {$opts+='/resource:style.xaml,style.xaml'}
$opts+='/resource:flags.dat,flags.dat'
$files = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | Where-Object {$Test -or $_.Name -ne 'Tests.cs'} | ForEach-Object {$_.Name})
if ($Test) { $opts+=@('/target:exe','/out:Tests.exe','/main:Aven.Tests') }
else { $opts+=@('/target:winexe','/out:AVEN ZAPRET.exe','/main:Aven.Program') }
& "$framework\csc.exe" @opts @files
if($LASTEXITCODE){throw 'Compilation failed'}
if($Test) { if($Local){& '.\Tests.exe' --local}else{& '.\Tests.exe'}; if($LASTEXITCODE){throw 'Verification failed'} }


