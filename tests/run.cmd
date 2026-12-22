@echo off
cd /d "%~dp0.."
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /nowarn:0649 /r:NAudio.dll /out:BufferTests.exe tests\BufferTests.cs src\Engine.cs src\Track.cs src\CameraEditor.cs
if errorlevel 1 exit /b 1
BufferTests.exe
