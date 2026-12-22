# Feed only generated speech to the recognizers. No mic, no speaker or external service.
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'NagiDesk\VoiceEngine'
$py=Join-Path $root 'venv\Scripts\python.exe'
Add-Type -AssemblyName System.Speech
$voices=New-Object System.Speech.Synthesis.SpeechSynthesizer
$sample='たま、ちょっと待って。','坂を転がる宝箱を、プレイヤーが追いかけるのはどうかな。','ジャンプした瞬間に、足場が崩れるようにしたい。','ストップ。','ゲーム制作のアイデアを一緒に考えてほしいんだよね。','こんばんは、今日は何してたの。'
$inputWaves=@()
try {
    $voices.SelectVoice('Microsoft Haruka Desktop')
    foreach ($phrase in $sample) {
        $stream=New-Object System.IO.MemoryStream
        try {
            $voices.SetOutputToWaveStream($stream)
            $voices.Speak($phrase)
            $voices.SetOutputToNull()
            $inputWaves+=[Convert]::ToBase64String($stream.ToArray())
            $stream.Position=0
            $sr=[System.Speech.Recognition.SpeechRecognitionEngine]::new([System.Globalization.CultureInfo]::GetCultureInfo('ja-JP'))
            try {
                $sr.LoadGrammar([System.Speech.Recognition.DictationGrammar]::new())
                $sr.SetInputToWaveStream($stream)
                $result=$sr.Recognize([TimeSpan]::FromSeconds(4))
                Write-Output ("Windows -> "+$result.Text)
            } finally { $sr.Dispose() }
        } finally { $stream.Dispose() }
    }
} finally { $voices.Dispose() }
$inputWaves | & $py -I -u (Join-Path $PSScriptRoot 'verify.py')
if ($LASTEXITCODE -ne 0) {throw 'Recognition verification failed.'}
