# Windows x64, Python 3.10, NVIDIA GPU and a CUDA 12.6-compatible driver.
param([string]$Python='python')
$ErrorActionPreference='Stop'
$q=Join-Path $env:LOCALAPPDATA 'NagiDesk\TamaVoiceDesign'
$base=Join-Path $q 'Base-0.6B'
$py=Join-Path $q 'venv\Scripts\python.exe'
$revision='5d83992436eae1d760afd27aff78a71d676296fc'
$url="https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base/resolve/$revision"
Get-Command 'nvidia-smi.exe' -ErrorAction Stop|Out-Null
New-Item -ItemType Directory -Force -Path "$base\speech_tokenizer" |Out-Null
if(!(Test-Path -LiteralPath $py)){
    & $Python -I -c "import sys;sys.exit(0 if sys.version_info[:2]==(3,10) and sys.maxsize>2**32 else 1)"
    if($LASTEXITCODE){throw 'Specify a 64-bit Python 3.10 with -Python.'}
    & $Python -I -m venv "$q\venv"
    if($LASTEXITCODE){throw 'Could not prepare Python.'}
}
$pipArgs=@('-I','-m','pip','install','--isolated','--disable-pip-version-check','--no-cache-dir','--no-deps')
if(!(Test-Path -LiteralPath "$q\venv\Lib\site-packages\torch\__init__.py")){
    & $py @pipArgs --index-url https://download.pytorch.org/whl/cu126 torch==2.7.1+cu126 torchaudio==2.7.1+cu126
    if($LASTEXITCODE){throw 'Torch install failed.'}
}
if(!(Test-Path -LiteralPath "$q\libs\transformers\__init__.py")){
    & $py @pipArgs --target "$q\libs" -r "$PSScriptRoot\cotton-requirements.txt"
    if($LASTEXITCODE){throw 'Dependency install failed.'}
}
if(!(Test-Path -LiteralPath "$q\fast\faster_qwen3_tts\model.py")){
    & $py @pipArgs --target "$q\fast" faster-qwen3-tts==0.3.2
    if($LASTEXITCODE){throw 'Faster Qwen3-TTS install failed.'}
}
foreach($row in Get-Content -LiteralPath "$PSScriptRoot\cotton-model.txt"){
    if($row -notmatch '^([0-9A-F]{64}) ((?:speech_tokenizer/)?[a-zA-Z0-9_]+\.[a-zA-Z0-9]+)$'){throw 'Invalid model manifest'}
    $hash=$Matches[1];$file=$Matches[2]
    $path=Join-Path $base $file
    if(!(Test-Path -LiteralPath $path)){
        & curl.exe -fLsS -C - --retry 4 -o "$path.part" "$url/$file"
        if($LASTEXITCODE -or (Get-FileHash -LiteralPath "$path.part").Hash -ne $hash){throw "Check download of $file"}
        if(![IO.Path]::GetFullPath($path).StartsWith("$base\")){throw 'Invalid destination'}
        Move-Item -LiteralPath "$path.part" -Destination $path
    }
    if((Get-FileHash -LiteralPath $path).Hash -ne $hash){throw "Model mismatch $file"}
}
$k=Join-Path $PSScriptRoot 'designs\K.wav'
if((Get-FileHash -LiteralPath $k).Hash -ne '208445A292CE2AF225FF3948BC42F8C48FE1360EB467F9555B90EE8EDA6BB191'){throw 'Unexpected reference'}
foreach($source in $k,"$PSScriptRoot\cotton.py"){
    $target=Join-Path $q ([IO.Path]::GetFileName($source))
    if(!(Test-Path -LiteralPath $target) -or (Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash){
        Copy-Item -LiteralPath $source -Destination $target
    }
}
& $py -I -B -c "import sys;sys.path[:0]=[r'$q\fast',r'$q\libs'];import torch,numpy,psutil,faster_qwen3_tts;sys.exit(0 if torch.cuda.is_available() else 1)"
if($LASTEXITCODE){throw 'Check the NVIDIA GPU, driver and dependencies.'}
Write-Output 'K ready. Choose K under voice settings.'
