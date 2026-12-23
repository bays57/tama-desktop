# Temporary check of pull requests 2 and 3 on a real Windows PC. Not part of the app.
# Builds here, runs the offline tests and sends four short fictional requests to Codex.
# It does not touch a running Tama, its settings or anything outside this folder.
# Run with Windows PowerShell:  powershell -NoProfile -ExecutionPolicy Bypass -File .\pc-check.ps1
param([switch]$NoLive)
$ErrorActionPreference = 'Continue'
Set-Location -LiteralPath $PSScriptRoot
try { [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false } catch { }
$shell = (Get-Process -Id $PID).Path

function Start-Program([string]$path, [string]$arguments) {
    $start = New-Object System.Diagnostics.ProcessStartInfo -ArgumentList $path, $arguments
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [System.Text.Encoding]::UTF8; $start.StandardErrorEncoding = [System.Text.Encoding]::UTF8
    $process = [System.Diagnostics.Process]::Start($start)
    $process.StandardInput.Close()
    return [pscustomobject]@{ Name = ''; Script = ''; Since = Get-Date; Process = $process
        Output = $process.StandardOutput.ReadToEndAsync(); Problems = $process.StandardError.ReadToEndAsync() }
}
function Complete-Program($job) {
    if ($job.Process.HasExited) { $code = $job.Process.ExitCode }
    else { $code = 'did not end'; & taskkill.exe /T /F /PID $job.Process.Id 2>&1 | Out-Null }
    if ($job.Script) { Remove-Item -LiteralPath $job.Script -ErrorAction SilentlyContinue }
    return [pscustomobject]@{ Name = $job.Name; Code = $code; Text = $job.Output.Result + $job.Problems.Result }
}
function Invoke-Program([string]$path, [string]$arguments, [int]$seconds) {
    $job = Start-Program $path $arguments
    $null = $job.Process.WaitForExit($seconds * 1000)
    return Complete-Program $job
}
function Show-Text([string]$text, [int]$lines) {
    $text -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First $lines | ForEach-Object { '    ' + $_ }
}

function Test-Codex([string]$label, [string]$path) {
    if (-not $path -or -not [System.IO.File]::Exists($path)) { "  $label : not there"; return }
    try {
        $version = (Invoke-Program $path '--version' 15).Text.Trim()
        $login = Invoke-Program $path 'login status' 15
        # Say only which kind of sign-in it is. Never print the account.
        $kind = 'not signed in'
        if ($login.Text -match 'using ChatGPT') { $kind = 'signed in with ChatGPT' } elseif ($login.Text -match 'API key') { $kind = 'signed in with an API key' }
        "  $label : STARTS, $version, $kind"
    } catch {
        $reason = $_.Exception
        while ($reason.InnerException) { $reason = $reason.InnerException }
        "  $label : REFUSED, $($reason.Message)"
    }
}

'== Codex: which copy can another program start'
$copies = @(Get-ChildItem -Path (Join-Path $env:LOCALAPPDATA 'OpenAI\Codex\bin\*\codex.exe') -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending)
if ($copies.Count -eq 0) { '  per-version copy : not there' }
foreach ($copy in $copies) { Test-Codex ('per-version copy ' + $copy.LastWriteTime.ToString('yyyy-MM-dd')) $copy.FullName }
Test-Codex 'standalone' (Join-Path $env:LOCALAPPDATA 'Programs\OpenAI\Codex\bin\codex.exe')
$package = $null
try { $package = Get-AppxPackage -ErrorAction Stop | Where-Object { $_.PackageFamilyName -eq 'OpenAI.Codex_2p2nqsd0c76g0' } | Select-Object -First 1 } catch { '  packages : ' + $_.Exception.Message }
if ($package) { Test-Codex ('inside the app ' + $package.Version + ', the only one that 1.10.7 tries') (Join-Path $package.InstallLocation 'app\resources\codex.exe') }
else { '  inside the app : app not installed' }

'== Voice engines'
$data = Join-Path $env:LOCALAPPDATA 'NagiDesk'
'  Japanese speech recognition : ' + ((Test-Path "$data\VoiceEngine\venv\Scripts\python.exe") -and (Test-Path "$data\VoiceEngine\worker.py"))
'  Cotton voice : ' + ((Test-Path "$data\TamaVoiceDesign\venv\Scripts\python.exe") -and (Test-Path "$data\TamaVoiceDesign\cotton.py"))

'== Tama that is running now (left alone)'
$running = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -like 'Tama*' })
if ($running.Count -eq 0) { '  none' }
foreach ($one in $running) { '  ' + $one.Path }

'== Build with the compiler of .NET Framework'
$built = Invoke-Program $shell ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $PSScriptRoot 'build.ps1') + '" -Output Tama-preview.exe') 120
Show-Text $built.Text 12
if ($built.Code -ne 0) { '  BUILD FAILED'; exit 1 }

# One script for each suite, so that a failure does not hide the rest. Four at a time.
$source = [System.IO.File]::ReadAllText((Join-Path $PSScriptRoot 'build.ps1'))
$loop = 'foreach \(\$suite in ([^)]*)\)'
function Start-Suite([string]$name, [string]$entry) {
    $script = Join-Path $PSScriptRoot "pc-check-$name.ps1"
    $text = [regex]::Replace($source, $loop, "foreach (`$suite in '$name')").Replace('NagiDesk.$suite', $entry)
    [System.IO.File]::WriteAllText($script, $text)
    $job = Start-Program $shell ('-NoProfile -ExecutionPolicy Bypass -File "' + $script + '" -Test')
    $job.Name = $name; $job.Script = $script
    return $job
}
function Test-Passed($result) { return ($result.Code -eq 0) -and ($result.Text -notmatch 'Exception') }

'== Offline tests (small test windows can appear for a moment)'
$names = @([regex]::Match($source, $loop).Groups[1].Value.Split(',') | ForEach-Object { $_.Trim().Trim("'") })
$waiting = New-Object System.Collections.Queue
foreach ($name in $names) { $waiting.Enqueue($name) }
$active = @(); $again = @(); $passed = 0
while ($waiting.Count -gt 0 -or $active.Count -gt 0) {
    while ($waiting.Count -gt 0 -and $active.Count -lt 4) { $name = $waiting.Dequeue(); $active += @(Start-Suite $name "NagiDesk.$name") }
    Start-Sleep -Milliseconds 150
    $still = @()
    foreach ($job in $active) {
        if (-not $job.Process.HasExited -and ((Get-Date) - $job.Since).TotalSeconds -lt 120) { $still += @($job); continue }
        $result = Complete-Program $job
        if (Test-Passed $result) { $passed++ } else { $again += @($result.Name) }
    }
    $active = $still
}
foreach ($name in $again) {
    $job = Start-Suite $name "NagiDesk.$name"
    $null = $job.Process.WaitForExit(120000)
    $result = Complete-Program $job
    if (Test-Passed $result) { $passed++; "  $name : failed next to others, passed alone" }
    else { "  FAILED $name (exit $($result.Code))"; Show-Text $result.Text 8 }
}
"  $passed of $($names.Count) passed"

if (-not $NoLive) {
    '== Real Codex: four short requests, the last one with a drawn picture'
    $job = Start-Suite 'CodexStreamCheck' 'CheckStream'
    $null = $job.Process.WaitForExit(240000)
    $live = Complete-Program $job
    Show-Text $live.Text 12
    "  exit $($live.Code) (0 means that it answered and recognized the blue ball)"
}
'== Done. Tama-preview.exe is in ' + $PSScriptRoot
