Unicode True
!include "MUI2.nsh"
!include "LogicLib.nsh"
Name "LightReplay"
OutFile "dist\LightReplay-Setup.exe"
RequestExecutionLevel user
InstallDir "$PROFILE\LightReplay"
Icon "LightReplay.ico"
UninstallIcon "LightReplay.ico"
SetCompressor zlib
!define MUI_ABORTWARNING
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"
Section
  SetShellVarContext current
  IfFileExists "$INSTDIR\LightReplay.install" ok
  IfFileExists "$INSTDIR\LightReplay.exe" 0 +2

  IfFileExists "$INSTDIR\ffmpeg.exe" ok
  IfFileExists "$INSTDIR\*.*" 0 ok
  MessageBox MB_OK "Выберите пустую папку для установки LightReplay." /SD IDOK
  Abort
ok:
  SetOutPath "$INSTDIR"
  FileOpen $0 "$INSTDIR\LightReplay.install" w
  FileWrite $0 "LightReplay"
  FileClose $0
  File "LightReplay.exe"
  File "Confirm.wav"
  File ".cache\ffmpeg-9.1-essentials_build\bin\ffmpeg.exe"
  File ".cache\ffmpeg-9.1-essentials_build\LICENSE"
  File "README.txt"
  Delete "$INSTDIR\NAudio.dll"
  Delete "$INSTDIR\Gravity-UI-LICENSE.txt"
  Delete "$INSTDIR\NAudio-LICENSE.txt"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  IfSilent done
  IfFileExists "$DESKTOP\LightReplay.lnk" done
  CreateShortcut "$DESKTOP\LightReplay.lnk" "$INSTDIR\LightReplay.exe"
  GetFileTime "$DESKTOP\LightReplay.lnk" $1 $2
  WriteINIStr "$INSTDIR\shortcut.ini" "link" "stamp" "$1-$2"
done:
SectionEnd
Section "Uninstall"
  SetShellVarContext current
  IfFileExists "$INSTDIR\LightReplay.install" +2
  Abort
  ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "LightReplay"
  StrCmp $0 '$\"$INSTDIR\LightReplay.exe$\"' 0 +2
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "LightReplay"
  IfFileExists "$DESKTOP\LightReplay.lnk" 0 linksDone
  GetFileTime "$DESKTOP\LightReplay.lnk" $1 $2
  ReadINIStr $0 "$INSTDIR\shortcut.ini" "link" "stamp"
  StrCmp $0 "$1-$2" 0 linksDone
  Delete "$DESKTOP\LightReplay.lnk"
linksDone:
  Delete "$INSTDIR\shortcut.ini"
  Delete "$INSTDIR\LightReplay.exe"
  Delete "$INSTDIR\Confirm.wav"
  Delete "$INSTDIR\ffmpeg.exe"
  Delete "$INSTDIR\NAudio.dll"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\Gravity-UI-LICENSE.txt"
  Delete "$INSTDIR\NAudio-LICENSE.txt"
  Delete "$INSTDIR\LightReplay.install"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd



