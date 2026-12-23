$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir='dist\LightReplay'
New-Item -ItemType Directory -Force .cache,$dir | Out-Null
function Get-Dependency($url,$file,$hash){
 if(!(Test-Path $file)){curl.exe -fsSL $url -o $file}
 if((Get-FileHash $file).Hash -ne $hash){throw "Invalid SHA-256 for $file"}
}
Get-Dependency 'https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip' '.cache\ff.zip' 'B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD'
tar.exe -xf .cache\ff.zip -C .cache
if($LASTEXITCODE){throw 'FFmpeg extraction failed'}
Copy-Item .cache\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe . -Force
if(!$env:CARGO_TARGET_DIR){$env:CARGO_TARGET_DIR=Join-Path $PWD 'target'}
cargo build --release --locked
if($LASTEXITCODE){throw 'Rust build failed'}
Copy-Item "$env:CARGO_TARGET_DIR\release\LightReplay.exe" . -Force
rustc --edition 2021 icon.rs -o .cache\icon.exe
if($LASTEXITCODE){throw 'Icon tool build failed'}
& .\.cache\icon.exe LightReplay.exe
if($LASTEXITCODE){throw 'Icon embedding failed'}
Copy-Item LightReplay.exe,Confirm.wav,README.txt,ffmpeg.exe,.cache\ffmpeg-9.1-essentials_build\LICENSE $dir -Force
Get-Dependency 'https://downloads.sourceforge.net/project/nsis/NSIS%203/3.11/nsis-3.11.zip' '.cache\nsis.zip' 'C7D27F780DDB6CFFB4730138CD1591E841F4B7EDB155856901CDF5F214394FA1'
tar.exe -xf .cache\nsis.zip -C .cache
if($LASTEXITCODE){throw 'NSIS extraction failed'}
& .\.cache\nsis-3.11\makensis.exe /V2 Setup.nsi
if($LASTEXITCODE){throw 'Installer compilation failed'}

