Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"

Name "MoleWorld Reloaded"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\MoleWorld"
InstallDirRegKey HKCU "Software\MoleWorld Reloaded" "InstallLocation"
OutFile "${OUTPUT_FILE}"
SetCompressor /SOLID lzma

!define APP_KEY "Software\MoleWorld Reloaded"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\MoleWorldReloaded"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\MoleWorld.exe"
!define MUI_FINISHPAGE_RUN_TEXT "$(LaunchGame)"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!define MUI_LANGDLL_REGISTRY_ROOT "HKCU"
!define MUI_LANGDLL_REGISTRY_KEY "${APP_KEY}"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "English"

LangString LaunchGame ${LANG_SIMPCHINESE} "运行摩尔庄园"
LangString LaunchGame ${LANG_ENGLISH} "Run MoleWorld"
LangString ShortcutName ${LANG_SIMPCHINESE} "摩尔庄园"
LangString ShortcutName ${LANG_ENGLISH} "MoleWorld Reloaded"
LangString Requires64Bit ${LANG_SIMPCHINESE} "此安装包需要 64 位 Windows。"
LangString Requires64Bit ${LANG_ENGLISH} "This installer requires 64-bit Windows."

Function .onInit
    SetShellVarContext current
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONSTOP "$(Requires64Bit)"
        Abort
    ${EndIf}
    !insertmacro MUI_LANGDLL_DISPLAY
FunctionEnd

Section
    SetOutPath "$INSTDIR"
    File "${PLAYER_DIR}\MoleWorld.exe"
    File "${PLAYER_DIR}\Game.content"
    WriteUninstaller "$INSTDIR\Uninstall.exe"

    CreateShortCut "$SMPROGRAMS\$(ShortcutName).lnk" "$INSTDIR\MoleWorld.exe"
    CreateShortCut "$DESKTOP\$(ShortcutName).lnk" "$INSTDIR\MoleWorld.exe"
    WriteRegStr HKCU "${APP_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "MoleWorld Reloaded"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${PRODUCT_VERSION}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\MoleWorld.exe"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Function un.onInit
    SetShellVarContext current
    !insertmacro MUI_UNGETLANGUAGE
FunctionEnd

Section "Uninstall"
    Delete "$SMPROGRAMS\摩尔庄园.lnk"
    Delete "$SMPROGRAMS\MoleWorld Reloaded.lnk"
    Delete "$DESKTOP\摩尔庄园.lnk"
    Delete "$DESKTOP\MoleWorld Reloaded.lnk"
    DeleteRegKey HKCU "${UNINSTALL_KEY}"
    DeleteRegKey HKCU "${APP_KEY}"
    Delete "$INSTDIR\MoleWorld.exe"
    Delete "$INSTDIR\Game.content"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
