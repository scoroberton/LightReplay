$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir='dist\LightReplay'
New-Item -ItemType Directory -Force .cache,$dir | Out-Null
function Get-Dependency($url,$file,$hash){
 if(!(Test-Path $file)){curl.exe -fsSL $url -o $file}
 if((Get-FileHash $file).Hash -ne $hash){throw "Invalid SHA-256 for $file"}
}
Get-Dependency 'https://api.nuget.org/v3-flatcontainer/naudio/1.10.0/naudio.1.10.0.nupkg' '.cache\na.zip' 'E4A80EED41DAD794695F9C114432DE4667D20BDFA80825AA94D159708CF29217'
Get-Dependency 'https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip' '.cache\ff.zip' 'B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD'
tar.exe -xf .cache\na.zip -C .cache lib/net35/NAudio.dll
if($LASTEXITCODE){throw 'NAudio extraction failed'}
tar.exe -xf .cache\ff.zip -C .cache
if($LASTEXITCODE){throw 'FFmpeg extraction failed'}
Copy-Item .cache\lib\net35\NAudio.dll . -Force
.\src\build.cmd
if($LASTEXITCODE){throw 'Compilation failed'}
Copy-Item LightReplay.exe,NAudio.dll,README.txt,Gravity-UI-LICENSE.txt,NAudio-LICENSE.txt,.cache\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe,.cache\ffmpeg-9.1-essentials_build\LICENSE $dir -Force
Copy-Item src $dir -Recurse -Force
Get-Dependency 'https://downloads.sourceforge.net/project/nsis/NSIS%203/3.11/nsis-3.11.zip' '.cache\nsis.zip' 'C7D27F780DDB6CFFB4730138CD1591E841F4B7EDB155856901CDF5F214394FA1'
tar.exe -xf .cache\nsis.zip -C .cache
if($LASTEXITCODE){throw 'NSIS extraction failed'}
& .\.cache\nsis-3.11\makensis.exe /V2 Setup.nsi
if($LASTEXITCODE){throw 'Installer compilation failed'}
