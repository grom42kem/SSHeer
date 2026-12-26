; SSHeer for Windows — installer (NSIS 3.x, Unicode).
;
; Build with:
;   makensis.exe /INPUTCHARSET UTF8 /DVERSION=1.0.0 SSHeer.nsi
;
; The script is per-user: it installs under %LOCALAPPDATA%\Programs\SSHeer and
; does not require administrator rights.

Unicode true

!include "MUI2.nsh"

!ifndef VERSION
  !define VERSION "1.0.0"
!endif
!ifndef VERSION4
  !define VERSION4 "1.0.0.1"
!endif

!define APPNAME "SSHeer"
!define COMPANY "SSHeer authors"
!define PROJECTURL "https://github.com/grom42kem/SSHeer"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SSHeer"

Name "${APPNAME} ${VERSION}"
Caption "${APPNAME} ${VERSION} Setup"
OutFile "..\dist\SSHeer-${VERSION}-win-x64-setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APPNAME}"
InstallDirRegKey HKCU "Software\SSHeer" "InstallDir"
RequestExecutionLevel user
BrandingText "${APPNAME} ${VERSION}"

Icon "..\src\SSHeer\Assets\app.ico"
UninstallIcon "..\src\SSHeer\Assets\app.ico"

ShowInstDetails nevershow
ShowUninstDetails nevershow
SetCompressor /SOLID lzma
SetCompressorDictSize 64
CRCCheck on

VIProductVersion "${VERSION4}"
VIAddVersionKey /LANG=1033 "ProductName" "${APPNAME}"
VIAddVersionKey /LANG=1033 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION4}"
VIAddVersionKey /LANG=1033 "FileDescription" "${APPNAME} Setup"
VIAddVersionKey /LANG=1033 "CompanyName" "${COMPANY}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "Copyright (c) 2026 ${COMPANY}"
VIAddVersionKey /LANG=1033 "Comments" "SSH tunnel for selected Windows applications"

;-----------------------------------------------------------------------------
; Pages

!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_LICENSEPAGE_CHECKBOX

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "LICENSE.txt"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES

!define MUI_FINISHPAGE_RUN "$INSTDIR\SSHeer.exe"
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

;-----------------------------------------------------------------------------
; Languages

!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Russian"

;-----------------------------------------------------------------------------
; Localized text

LangString SEC_MAIN ${LANG_ENGLISH} "SSHeer"
LangString SEC_MAIN ${LANG_RUSSIAN} "SSHeer"

LangString SEC_DESKTOP ${LANG_ENGLISH} "Desktop shortcut"
LangString SEC_DESKTOP ${LANG_RUSSIAN} "Ярлык на рабочем столе"

LangString UNINST_SHORTCUT ${LANG_ENGLISH} "Uninstall SSHeer"
LangString UNINST_SHORTCUT ${LANG_RUSSIAN} "Удалить SSHeer"

LangString DESC_MAIN ${LANG_ENGLISH} "The SSHeer application, license and documentation."
LangString DESC_MAIN ${LANG_RUSSIAN} "Приложение SSHeer, лицензия и документация."

LangString DESC_DESKTOP ${LANG_ENGLISH} "Create a shortcut to SSHeer on the desktop."
LangString DESC_DESKTOP ${LANG_RUSSIAN} "Создать ярлык SSHeer на рабочем столе."

;-----------------------------------------------------------------------------
; Installer

Section "$(SEC_MAIN)" SecMain
  SectionIn RO
  SetShellVarContext current
  SetOutPath "$INSTDIR"

  File "..\dist\SSHeer-win-x64\SSHeer.exe"
  File "LICENSE.txt"
  File /oname=README.txt "..\README_DISTRIBUTION.txt"

  WriteUninstaller "$INSTDIR\uninstall.exe"

  WriteRegStr HKCU "Software\SSHeer" "InstallDir" "$INSTDIR"

  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME} ${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "${COMPANY}"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\SSHeer.exe,0"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\uninstall.exe" /S'
  WriteRegStr HKCU "${UNINSTKEY}" "URLInfoAbout" "${PROJECTURL}"
  WriteRegStr HKCU "${UNINSTKEY}" "URLUpdateInfo" "${PROJECTURL}/releases"
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1

  CreateDirectory "$SMPROGRAMS\SSHeer"
  CreateShortcut "$SMPROGRAMS\SSHeer\SSHeer.lnk" "$INSTDIR\SSHeer.exe"
  CreateShortcut "$SMPROGRAMS\SSHeer\$(UNINST_SHORTCUT).lnk" "$INSTDIR\uninstall.exe"
SectionEnd

Section /o "$(SEC_DESKTOP)" SecDesktop
  SetShellVarContext current
  CreateShortcut "$DESKTOP\SSHeer.lnk" "$INSTDIR\SSHeer.exe"
SectionEnd

;-----------------------------------------------------------------------------
; Component descriptions

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} $(DESC_MAIN)
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} $(DESC_DESKTOP)
!insertmacro MUI_FUNCTION_DESCRIPTION_END

;-----------------------------------------------------------------------------
; Installer initialization

Function .onInit
  ; Use Russian automatically on Russian Windows; English otherwise.
  System::Call 'kernel32::GetUserDefaultUILanguage()i .r0'
  StrCmp $0 "1049" 0 +2
    StrCpy $LANGUAGE 1049
FunctionEnd

;-----------------------------------------------------------------------------
; Uninstaller

Section "Uninstall"
  SetShellVarContext current

  Delete "$DESKTOP\SSHeer.lnk"
  Delete "$SMPROGRAMS\SSHeer\SSHeer.lnk"
  Delete "$SMPROGRAMS\SSHeer\$(UNINST_SHORTCUT).lnk"
  RMDir "$SMPROGRAMS\SSHeer"

  Delete "$INSTDIR\SSHeer.exe"
  Delete "$INSTDIR\LICENSE.txt"
  Delete "$INSTDIR\README.txt"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"

  DeleteRegKey HKCU "Software\SSHeer"
  DeleteRegKey HKCU "${UNINSTKEY}"
SectionEnd

Function un.onInit
  System::Call 'kernel32::GetUserDefaultUILanguage()i .r0'
  StrCmp $0 "1049" 0 +2
    StrCpy $LANGUAGE 1049
FunctionEnd
