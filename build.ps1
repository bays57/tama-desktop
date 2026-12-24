param([string]$Output = "Tama.exe", [switch]$Test, [switch]$FrameProbe, [switch]$Secondary)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $framework 'csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw 'Requires Windows x64 with .NET Framework 4.8.' }
    $refs = @('System.dll','System.Core.dll','System.Security.dll','System.Net.Http.dll','System.Web.Extensions.dll',
        'System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','WPF\System.Speech.dll',
        'WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll')
    $cscArgs = @('/nologo','/utf8output','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/warn:4',
        "/out:$Output",'/resource:companion.txt,NagiPersona','/resource:reo.txt,ReoPersona','/resource:Tama.png,Tama.png')
    foreach ($ref in $refs) { $cscArgs += "/reference:$framework\$ref" }
    $cscArgs += @("/reference:$framework\System.Runtime.dll",
        "/reference:$env:SystemRoot\System32\WinMetadata\Windows.Graphics.winmd",
        "/reference:$env:SystemRoot\System32\WinMetadata\Windows.Foundation.winmd")
    foreach ($res in 'Star.png','Tama-Smile.png','Tama.mesh','Tama.trim','StarRest.png','StarJoy.png','StarThink.png','Dragon.png','Dragon.mesh',
                      'Solar.mesh','Solar.png','SolarRest.png','SolarJoy.png','SolarLimbs.png') { $cscArgs += "/resource:art\$res,$res" }
    $cscArgs += @('/win32icon:src\Tama.ico','/resource:src\Tama.ico,Tama.ico','/resource:src\Reo.ico,Reo.ico')
    $cscArgs += '/resource:voice\designs.json,TamaVoices.json'
    $cscArgs += @('/resource:voice\Reo.wav,TamaVoice.Reo.wav','/resource:voice\cotton.py,CottonScript')
    foreach ($id in 'ABCDEFGHIJKLMNOP'.ToCharArray()) {
        $cscArgs += "/resource:voice\designs\$id.wav,TamaVoice.$id.wav"
    }
    if ($Test -or $FrameProbe) {
        $testArgs = $cscArgs | Where-Object { $_ -notlike '/out:*' -and $_ -notlike '/target:*' }
        $testFile = Join-Path ([System.IO.Path]::GetTempPath()) ("NagiCheck-"+[guid]::NewGuid().ToString("N")+".exe")
        try {
            if ($FrameProbe) {
                & $compiler @testArgs '/target:exe' '/main:NagiDesk.FrameProbe' "/out:$testFile" 'src\*.cs' 'tests\FrameProbe.cs'
                if ($LASTEXITCODE -ne 0) { throw 'Frame probe compiler error' }
                if ($Secondary) { & $testFile '--secondary' } else { & $testFile }
                if ($LASTEXITCODE -ne 0) { throw 'Insufficient uninterrupted motion for measurement.' }
                return
            }
            foreach ($suite in 'ReoGestureTests','ReoPawTests','ReoSpeechTests','ClaudePlanTests','ProjectStageTests','AccessTests','GameWatchTests','GameFramesTests','GameWindowTests','ApiTests','AttachmentTests','ConversationTests','ChatLayoutTests','PcmTests','RealtimeTests','DuplexTests','CodexStreamTests','CodexMeterTests','SyncTests','DirectSessionTests','VoiceFxTests','VoiceSettingsTests','VoiceStyleTests','VoicePlayerTests','VoicePanelTests','DesignGalleryTests','CottonPlayerTests','CottonVoiceTests','DirectCottonTests','LookDialogueTests','SharedTalkTests','PersonalityTests','MemoryTests','AppearanceTests','RoamingTests','StarMotionTests','StarIdleTests') {
                & $compiler @testArgs '/target:exe' "/main:NagiDesk.$suite" "/out:$testFile" 'src\*.cs' "tests\$suite.cs"
                if ($LASTEXITCODE -ne 0) { throw "$suite compiler error" }
                & $testFile
                if ($LASTEXITCODE -ne 0) { throw "$suite did not pass" }
            }
        } finally {
            if (Test-Path -LiteralPath $testFile) { Remove-Item -LiteralPath $testFile }
        }
        return
    }
    & $compiler @cscArgs 'src\*.cs'
    if ($LASTEXITCODE -ne 0) { throw 'Tama build failed.' }
    Write-Output "Built $Output"
} finally {
    Pop-Location
}
