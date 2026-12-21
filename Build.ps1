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
$stage=New-Item -ItemType Directory -Path (Join-Path '.cache' ([guid]::NewGuid().ToString('N')))
Copy-Item LightReplay.exe,NAudio.dll,README.txt,Gravity-UI-LICENSE.txt,NAudio-LICENSE.txt,.cache\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe,.cache\ffmpeg-9.1-essentials_build\LICENSE $stage.FullName
Copy-Item src $stage.FullName -Recurse
Copy-Item "$stage\*" $dir -Recurse -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
$payload="$stage.zip"
[IO.Compression.ZipFile]::CreateFromDirectory($stage.FullName,$payload)
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /win32icon:src\LightReplay.ico /platform:x64 /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:Microsoft.CSharp.dll "/resource:$payload,Payload" /out:dist\LightReplay-Setup.exe Setup.cs
if($LASTEXITCODE){throw 'Setup compilation failed'}
$p=Start-Process dist\LightReplay-Setup.exe -ArgumentList '--verify' -WindowStyle Hidden -Wait -PassThru
if($p.ExitCode){throw 'Setup verification failed'}
Write-Host 'Build and installer verification succeeded.'
