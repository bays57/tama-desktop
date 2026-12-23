# Temporary: pictures of the current build on a real Windows PC, for a look at it before it replaces an older one.
# Not part of the app. It works on a copy in ..\look, and the saved data of that copy stays there too.
# No microphone, no Codex. The windows stay outside the screen.
# Run with Windows PowerShell:  powershell -NoProfile -ExecutionPolicy Bypass -File .\pc-look.ps1
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { }
$look = Join-Path (Split-Path -Parent $PSScriptRoot) 'look'
$copy = Join-Path $look ('code-' + (Get-Date).ToString('HHmmss')); $data = Join-Path $copy 'saved'
New-Item -ItemType Directory -Force -Path $data | Out-Null
foreach ($item in 'src', 'art', 'voice', 'tests', 'companion.txt', 'reo.txt', 'Tama.png', 'build.ps1') { Copy-Item -LiteralPath $item -Destination $copy -Recurse }

# The copy keeps its own settings, and can run next to an installed Tama.
$utf8 = New-Object System.Text.UTF8Encoding $false
$usual = 'Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)'
foreach ($file in Get-ChildItem -Path (Join-Path $copy 'src\*.cs')) {
    $text = [System.IO.File]::ReadAllText($file.FullName)
    $changed = $text.Replace($usual, '@"' + $data + '"').Replace('Local\NagiDesk.Companion.', 'Local\TamaLook.Companion.')
    if ($changed -ne $text) { [System.IO.File]::WriteAllText($file.FullName, $changed, $utf8); '  own data folder in ' + $file.Name }
}
if (Select-String -Path (Join-Path $copy 'src\*.cs') -SimpleMatch 'SpecialFolder.LocalApplicationData' -Quiet) { throw 'A file still uses the usual settings.' }

$build = Join-Path $copy 'build.ps1'
$text = [System.IO.File]::ReadAllText($build)
$one = [regex]::Replace($text, 'foreach \(\$suite in ([^)]*)\)', "foreach (`$suite in 'PcLook')")
if ($one -eq $text) { throw 'The list of suites was not found.' }
[System.IO.File]::WriteAllText($build, $one, $utf8)
$env:TAMA_LOOK = $look
& (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy Bypass -File $build -Test
"  exit $LASTEXITCODE"
Get-ChildItem -Path (Join-Path $look '*.png') | ForEach-Object { '  ' + $_.FullName + '  ' + $_.Length }
