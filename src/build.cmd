@echo off
cd /d "%~dp0.."
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /resource:src\Confirm.wav,LightReplay.Confirm.wav /win32icon:src\LightReplay.ico /platform:x64 /optimize+ /r:System.Web.Extensions.dll /r:NAudio.dll /r:System.Xaml.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /out:LightReplay.exe src\Engine.cs src\App.cs src\Track.cs src\Options.cs src\Recording.cs src\Glass.cs src\Glyph.cs src\Updates.cs src\Extra.cs src\CameraEditor.cs










