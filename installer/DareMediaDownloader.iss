; Dare Media Downloader 4.2 — Inno Setup 6 Script
; Author: Darko Tadić (dare.tadija@gmail.com | https://t.me/Dare988)
; License: GNU GPL-3.0-only
; Accessible installer with "I &Agree" (Alt+A) on the License page and silent auto-update support.

#define MyAppName "Dare Media Downloader"
#define MyAppVersion "4.5"
#define MyAppPublisher "Darko Tadić"
#define MyAppURL "https://github.com/daretadija-code/Dare-Media-Downloader"
#define MyAppContact "dare.tadija@gmail.com"
#define MyAppExeName "Dare Media Downloader.exe"

[Setup]
AppId={{C9F4E821-7D3A-4B20-9A14-2026DMD04000}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppContact={#MyAppContact}
AppCopyright=Copyright © 2026 Darko Tadić (GNU GPL-3.0-only)
LicenseFile=..\LICENSE
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
UsePreviousAppDir=yes
UsePreviousGroup=yes
UsePreviousTasks=yes
DisableWelcomePage=no
DisableDirPage=no
DirExistsWarning=no
DisableProgramGroupPage=no
AllowNoIcons=yes
OutputDir=..\portable
OutputBaseFilename=Dare Media Downloader {#MyAppVersion} Setup
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName},0
UninstallDisplayName={#MyAppName} {#MyAppVersion}
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
MinVersion=10.0
CloseApplications=force
CloseApplicationsFilter=*.exe,*.dll
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\portable\Dare Media Downloader 4.5\Dare Media Downloader.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\portable\Dare Media Downloader 4.5\tools\*"; DestDir: "{app}\tools"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure InitializeWizard;
begin
  // Accessible License page (modeled after Dare World Radio):
  // Hide radio buttons so screen-reader users accept directly via "I &Agree" (Alt+A)
  WizardForm.LicenseAcceptedRadio.Visible := False;
  WizardForm.LicenseAcceptedRadio.TabStop := False;
  WizardForm.LicenseNotAcceptedRadio.Visible := False;
  WizardForm.LicenseNotAcceptedRadio.TabStop := False;
  WizardForm.LicenseAcceptedRadio.Checked := True;
  WizardForm.LicenseMemo.Height :=
    WizardForm.LicenseNotAcceptedRadio.Top + WizardForm.LicenseNotAcceptedRadio.Height - WizardForm.LicenseMemo.Top;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if WizardSilent then
    Exit;

  if CurPageID = wpLicense then
  begin
    WizardForm.LicenseAcceptedRadio.Checked := True;
    WizardForm.NextButton.Enabled := True;
    WizardForm.NextButton.Caption := 'I &Agree';
  end
  else if CurPageID <> wpReady then
  begin
    WizardForm.NextButton.Caption := SetupMessage(msgButtonNext);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    // Record that user accepted license via "I Agree" (Alt+A) during installation
    SaveStringToFile(ExpandConstant('{app}\license_accepted.flag'), 'accepted', False);
  end;
end;
