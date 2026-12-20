$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'

$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

$src = Join-Path $root 'src\HeadsetVoiceBridge.cs'
$out = Join-Path $root 'HeadsetVoiceBridge.exe'

& $csc /nologo /target:winexe /codepage:65001 /utf8output `
    /r:"$fw\System.Windows.Forms.dll" `
    /r:"$fw\System.Drawing.dll" `
    /r:"$fw\System.Web.Extensions.dll" `
    /r:"$fw\System.Runtime.dll" `
    /r:"$fw\System.Runtime.WindowsRuntime.dll" `
    /r:"$fw\System.Runtime.InteropServices.WindowsRuntime.dll" `
    /r:"$fw\System.Threading.Tasks.dll" `
    /r:"$winmd\Windows.Media.winmd" `
    /r:"$winmd\Windows.Foundation.winmd" `
    /out:$out `
    $src

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Built: $out" -ForegroundColor Green
