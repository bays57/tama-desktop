# Optional real WebRTC call using ChatGPT sign-in. This can consume
# account allowance. Synthetic input and received PCM stay in memory.
param([switch]$CheckWebRtc, [switch]$CheckPersona, [switch]$CheckDirectK, [switch]$CheckDialogK)
$ErrorActionPreference = 'Stop'
if (-not ($CheckWebRtc -or $CheckPersona -or $CheckDirectK -or $CheckDialogK)) {
    Write-Output 'Not run. Pass -CheckWebRtc for one live synthetic turn using the signed-in account.'
    return
}

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    $refs = @('System.dll','System.Core.dll','System.Security.dll','System.Net.Http.dll','System.Web.Extensions.dll',
        'System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','WPF\System.Speech.dll',
        'WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
    $target = Join-Path ([IO.Path]::GetTempPath()) ('NagiCheckRtc-'+[guid]::NewGuid().ToString('N')+'.exe')
    $options = @('/nologo','/utf8output','/target:exe','/platform:x64','/optimize+','/codepage:65001',
        '/main:NagiDesk.CheckCodexRtc','/resource:companion.txt,NagiPersona',"/out:$target")
    foreach ($ref in $refs) { $options += "/reference:$framework\$ref" }
    $options += @("/reference:$framework\System.Runtime.dll",
        "/reference:$env:SystemRoot\System32\WinMetadata\Windows.Graphics.winmd",
        "/reference:$env:SystemRoot\System32\WinMetadata\Windows.Foundation.winmd")
    try {
        & $compiler @options 'src\*.cs' 'tests\CheckCodexRtc.cs'
        if ($LASTEXITCODE -ne 0) { throw 'CheckCodexRtc compilation failed.' }
        if ($CheckDialogK) { & $target --check-dialog-k } elseif ($CheckDirectK) { & $target --check-direct-k } elseif ($CheckPersona) { & $target --check-persona } else { & $target --check-webrtc }
        if ($LASTEXITCODE -ne 0) { throw 'No verified synthetic WebRTC reply. See the sanitized diagnostics above.' }
        Write-Output 'Verified non-silent reply audio with changing volume.'
    } finally {
        if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target }
    }
} finally {
    Pop-Location
}
