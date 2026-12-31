#define AppName "Brisa"
#define AppVersion "1.0.0"
#define AppPublisher "Brisa-Windows"
#define AppExeName "Brisa.exe"

[Setup]
AppId={{9E5C5F3B-9A5D-4F42-8F5C-2A90F1C2B781}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\Brisa
DefaultGroupName=Brisa
OutputDir=..\dist
OutputBaseFilename=Brisa-Windows-Setup-{#AppVersion}
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
UninstallDisplayIcon={app}\{#AppExeName}

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\Brisa"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\Brisa"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na área de trabalho"; GroupDescription: "Atalhos adicionais:"

[Run]
Filename: "{app}\MicrosoftEdgeWebView2Setup.exe"; Parameters: "/silent /install"; StatusMsg: "Instalando o Microsoft Edge WebView2 Runtime..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExeName}"; Description: "Abrir Brisa"; Flags: postinstall nowait skipifsilent
