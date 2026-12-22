# Optional WebRTC media peer for Tama. No microphone, API key or sign-in needed for setup.
param([string]$Python='python.exe')
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'NagiDesk\CodexAudio'
$py=Join-Path $root 'venv\Scripts\python.exe'
if(-not (Test-Path -LiteralPath $py)){
    & $Python -I -c 'import sys; sys.exit(0 if sys.version_info[:2] == (3,10) and sys.maxsize > 2**32 else 1)'
    if($LASTEXITCODE -ne 0){throw 'Use -Python to specify a 64-bit CPython 3.10 installation.'}
    & $Python -I -m venv (Join-Path $root 'venv')
    if($LASTEXITCODE -ne 0){throw 'Unable to create the isolated WebRTC environment.'}
}
& $py -I -m pip --disable-pip-version-check install --isolated --no-cache-dir --only-binary=:all: --index-url https://pypi.org/simple -r (Join-Path $PSScriptRoot 'rtc-requirements.txt')
if($LASTEXITCODE -ne 0){throw 'WebRTC dependencies failed.'}
& $py -I -m pip --disable-pip-version-check check
if($LASTEXITCODE -ne 0){throw 'Dependency mismatch.'}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'peer.py') -Destination (Join-Path $root 'peer.py') -Force
& $py -I -u (Join-Path $PSScriptRoot 'verify-rtc.py')
if($LASTEXITCODE -ne 0){throw 'WebRTC self-test failed.'}
