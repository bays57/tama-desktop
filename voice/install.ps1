# Windows x64, CPython 3.10. Does not change the user's Python, CUDA, PATH or microphone settings.
param([string]$Python = 'python.exe', [switch]$CpuOnly)
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'NagiDesk\VoiceEngine'
$py = Join-Path $root 'venv\Scripts\python.exe'
$model = Join-Path $root 'kotoba'
$revision = 'f44edd35eaeb2274e85ac7b31fb2c6f59ff1c4bc'
$base = "https://huggingface.co/kotoba-tech/kotoba-whisper-v2.0-faster/resolve/$revision"
$files = @{
    'config.json' = 'A9306624F5EC14270A014B647E5C316B6E03A662C369758D1B90697A7B0655B9'
    'preprocessor_config.json' = '7CCC62C6F2765AF1F3B46C00C9B5894426835A05021C8B9C01EECB6DFB542711'
    'vocabulary.json' = 'C69260F2AB26D659B7C398F9A2B2B48ED0DF16C3B47D7326782FD9CBA71690C1'
    'tokenizer.json' = 'F70C9740A90657B489CF05B0FA0605C1D497DB542F11A70A8CC80A025C94C7D8'
    'model.bin' = '60D2BC2E33DE9D43F2745BE09CAEFE1161ACAB670F6796D4A750D8D848382B36'
}
if (-not (Test-Path -LiteralPath $py)) {
    & $Python -I -c 'import sys; sys.exit(0 if sys.version_info[:2] == (3,10) and sys.maxsize > 2**32 else 1)'
    if ($LASTEXITCODE -ne 0) { throw 'Requires 64-bit CPython 3.10. Use -Python to specify the full path.' }
    & $Python -I -m venv (Join-Path $root 'venv')
    if ($LASTEXITCODE -ne 0) { throw 'Unable to create isolated speech environment.' }
}
$pipArgs = @('-I','-m','pip','install','--isolated','--disable-pip-version-check','--only-binary=:all:','--no-cache-dir','--index-url','https://pypi.org/simple')
& $py @pipArgs 'pip==26.3.1'
if ($LASTEXITCODE -ne 0) { throw 'pip installation failed.' }
& $py @pipArgs -r (Join-Path $PSScriptRoot 'requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'Speech dependencies failed.' }
if (-not $CpuOnly -and (Get-Command nvidia-smi.exe -ErrorAction SilentlyContinue)) {
    & $py @pipArgs --require-hashes -r (Join-Path $PSScriptRoot 'gpu.txt')
    if ($LASTEXITCODE -ne 0) { throw 'GPU runtime failed. To install CPU dependencies only use -CpuOnly.' }
}
& $py -I -m pip --disable-pip-version-check check
if ($LASTEXITCODE -ne 0) { throw 'Speech environment verification failed.' }
if (-not (Test-Path -LiteralPath $model)) { New-Item -ItemType Directory -Path $model | Out-Null }
foreach ($name in $files.Keys) {
    $target = Join-Path $model $name
    if ((Test-Path -LiteralPath $target) -and (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $files[$name]) { continue }
    $part = "$target.download"
    & curl.exe --proto '=https' --proto-redir '=https' -fLS --retry 3 -o $part "$base/$name"
    if ($LASTEXITCODE -ne 0) { throw "Unable to fetch $name" }
    if ((Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash -ne $files[$name]) { throw "Invalid checksum for $name" }
    Copy-Item -LiteralPath $part -Destination $target -Force
    Remove-Item -LiteralPath $part
}
$worker = Join-Path $root 'worker.py'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'worker.py') -Destination $worker -Force
# Load the model and VAD only. No audio device is opened during setup.
$result = '{"cmd":"quit"}' | & $py -I -u $worker
if ($LASTEXITCODE -ne 0 -or ($result | ConvertFrom-Json).type -ne 'ready') { throw 'Voice engine startup test failed.' }
Write-Output $result
