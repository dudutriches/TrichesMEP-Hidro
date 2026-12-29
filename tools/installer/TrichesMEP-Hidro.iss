[Setup]
AppId=TrichesMEP.Hidro-Revit2023
AppName=TrichesMEP Hidro
AppVersion={#VERSAO}
AppVerName=TrichesMEP Hidro {#VERSAO} para Revit 2023
AppPublisher=Triches Engenharia
AppPublisherURL=https://github.com/dudutriches/TrichesMEP-Hidro
AppCopyright=Triches Engenharia
VersionInfoVersion={#VERSAO_PE}
VersionInfoProductName=TrichesMEP Hidro
VersionInfoProductVersion={#VERSAO}
VersionInfoProductTextVersion={#VERSAO}
VersionInfoDescription=Instalador do TrichesMEP Hidro para Revit 2023
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultDirName={code:PastaManutencao}
UsePreviousAppDir=no
CreateUninstallRegKey=not EmTeste
UninstallDisplayIcon={uninstallexe}
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
AllowCancelDuringInstall=no
CloseApplications=no
RestartApplications=no
WizardStyle=modern
WizardSizePercent=100
SetupIconFile={#PASTA}\Hidro.ico
WizardImageFile={#PASTA}\lateral.png
WizardSmallImageFile={#PASTA}\cabecalho.png
WizardImageStretch=yes
Compression=lzma2/ultra64
SolidCompression=yes
OutputDir={#PASTA}
OutputBaseFilename=TrichesMEP-Hidro-{#VERSAO}-Revit2023-x64

[Languages]
Name: "portuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Messages]
SetupAppTitle=TrichesMEP Hidro {#VERSAO} para Revit 2023
SetupWindowTitle=TrichesMEP Hidro {#VERSAO} para Revit 2023
WelcomeLabel1=Instalar TrichesMEP Hidro {#VERSAO}
WelcomeLabel2=Modelagem hidrossanitária, análise de shafts e estudos preliminares para o Autodesk Revit 2023.%n%nSalve os projetos e feche o Revit. A instalação vale para sua conta do Windows e dispensa permissão de administrador. Se faltar o Microsoft Edge WebView2, será necessário acesso à internet.%n%nClique em Instalar para continuar.
ButtonNext=&Instalar
InstallingLabel=Aguarde enquanto o TrichesMEP Hidro {#VERSAO} é configurado para o Revit 2023.
FinishedHeadingLabel=TrichesMEP Hidro {#VERSAO} instalado
FinishedLabelNoIcons=Abra o Revit 2023 e procure a aba TrichesMEP Hidro. O comando Analisar Shafts fica no painel Estudos Preliminares.
FinishedLabel=Abra o Revit 2023 e procure a aba TrichesMEP Hidro.
ConfirmUninstall=Remover o TrichesMEP Hidro {#VERSAO} do Revit 2023 nesta conta?%n%nSuas configurações, estudos e outras versões serão preservados. Se outra versão estiver em uso, ela continua no Revit.

[Files]
Source: "{#PASTA}\Manutencao.exe"; DestDir: "{app}"; Flags: ignoreversion

[Code]
var
  Perfil: string;

function EmTeste: Boolean;
begin
  Result := Perfil <> '';
end;

function PastaManutencao(Param: string): string;
begin
  if EmTeste then
    Result := AddBackslash(Perfil) + 'Instalador-Revit2023'
  else
    Result := ExpandConstant('{localappdata}\TrichesMEP.Hidro\Instalador-Revit2023');
end;

function InitializeSetup: Boolean;
var
  I: Integer;
  Arg: string;
begin
  Result := False;
  for I := 1 to ParamCount do begin
    Arg := ParamStr(I);
    if CompareText(Copy(Arg, 1, 6), '/TESTE') = 0 then begin
      if EmTeste or (Copy(Arg, 7, 1) <> '=') then Exit;
      Perfil := RemoveQuotes(Copy(Arg, 8, MaxInt));
      if (Copy(Perfil, 2, 2) <> ':\') or (not DirExists(Perfil)) then Exit;
      Perfil := RemoveBackslashUnlessRoot(ExpandFileName(Perfil));
      if CompareText(Perfil, ExpandConstant('{localappdata}\TrichesMEP.Hidro')) = 0 then Exit;
    end;
  end;
  Result := True;
end;

function Manutencao(Pasta, Operacao: string): string;
var
  Codigo: Integer;
  Relato: string;
  Texto: TArrayOfString;
begin
  Relato := Pasta + '\resultado.txt';
  Result := '';
  if not Exec(Pasta + '\Manutencao.exe', Operacao, Pasta, SW_HIDE, ewWaitUntilTerminated, Codigo) then
    Result := SysErrorMessage(Codigo)
  else if Codigo <> 0 then begin
    Result := 'Não foi possível concluir a operação. Confira a instalação do Revit 2023 e do .NET Framework 4.8.';
    if LoadStringsFromFile(Relato, Texto) then begin
      if GetArrayLength(Texto) > 0 then Result := StringJoin(#13#10, Texto);
      DeleteFile(Relato);
    end;
  end;
end;

// Se o motor recusar o pacote, o Inno ainda não gravou a manutenção nem o registro.
function PrepareToInstall(var NeedsRestart: Boolean): string;
var
  Operacao: string;
begin
  Result := 'Não é possível alterar a pasta de manutenção do suplemento.';
  if CompareText(ExpandConstant('{app}'), PastaManutencao('')) <> 0 then Exit;
  if EmTeste then Operacao := '/teste "' + Perfil + '"' else Operacao := '/instalar';
  ExtractTemporaryFile('Manutencao.exe');
  Result := Manutencao(ExpandConstant('{tmp}'), Operacao);
end;

function InitializeUninstall: Boolean;
var
  Erro: string;
begin
  Erro := Manutencao(ExpandConstant('{app}'), '/conferir');
  Result := Erro = '';
  if not Result then SuppressibleMsgBox(Erro, mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Etapa: TUninstallStep);
var
  Erro: string;
begin
  if Etapa = usUninstall then begin
    Erro := Manutencao(ExpandConstant('{app}'), '/remover');
    if Erro <> '' then begin
      SuppressibleMsgBox(Erro, mbError, MB_OK, IDOK);
      Abort;
    end;
  end;
end;
