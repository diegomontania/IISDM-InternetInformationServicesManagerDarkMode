# IisDark

[![CI](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/actions/workflows/ci.yml/badge.svg)](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/actions/workflows/ci.yml)

[English](README.md) | **Português (Brasil)**

Projeto open source (MIT) para aplicar um tema escuro ao IIS Manager 10 (`InetMgr.exe`) sem modificar ou redistribuir binários do IIS.

**Release atual: 0.1.6**, com as limitações listadas abaixo.

## Capturas

![Home do IIS Manager em tema escuro](docs/images/readme-home.png)

![Application Pools em tema escuro](docs/images/readme-application-pools.png)

![Edit Application Pool com CheckBox marcado em azul](docs/images/readme-edit-application-pool.png)

## Instalação — release 0.1.6

Requisitos: Windows 10 1809+ ou Windows 11 x64 com **IIS Manager instalado**, .NET Framework 4.8 e PowerShell de 64 bits. O instalador exige elevação. Feche o IIS Manager antes de instalar ou atualizar.

1. Baixe os arquivos da [release 0.1.6](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/releases/tag/v0.1.6) — use `IisDark-0.1.6.zip` (pacote completo) e confira `SHA256SUMS.txt`.
2. Extraia o zip e, em um PowerShell elevado, execute:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

O `install.ps1` confere o SHA-256 do MSI contra `SHA256SUMS.txt`, valida os pré-requisitos, executa o Windows Installer com log e verifica a instalação. Alternativamente, execute `IisDark-0.1.6.msi` diretamente: o assistente do MSI tem uma página **Custom Setup** com os recursos opcionais **Desktop shortcut** e **Start Menu shortcut** (ambos marcados por padrão). Pelo `install.ps1`, escolha o mesmo com `-Shortcuts Both` (padrão), `Desktop`, `StartMenu` ou `None`; por exemplo, `install.ps1 -Shortcuts Desktop`.

O MSI instala em `C:\Program Files\IisDark`:

- `IisDark.Launcher.exe` e config;
- `hook\IisDark.Hook.dll` (cópia usada pelo preflight);
- registro do `IisDark.Hook` no GAC via Windows Installer;
- `LICENSE`, `README.md` e `README.pt-BR.md`;
- atalhos opcionais **Internet Information Services (IIS) Manager - Dark Mode** no Menu Iniciar e/ou na Área de Trabalho (marcados por padrão), ambos iniciando o Launcher (e, portanto, o IIS com tema) e usando o ícone incluído do IisDark;
- entrada “IisDark” em Aplicativos e Recursos.

Depois, inicie o IIS Manager com tema:

```powershell
& 'C:\Program Files\IisDark\IisDark.Launcher.exe'
```

O Launcher valida arquitetura, runtime e se o Hook resolve pelo GAC antes de abrir o IIS. `--no-theme` abre o IIS sem o Hook; `--help` mostra as opções. Códigos de saída: `0` iniciado com tema (ou sem tema por `--no-theme`), `2` iniciado sem tema por fallback do preflight, `1` falha antes de iniciar.

Com o tema ativo, o título da janela principal passa a ser `Internet Information Services (IIS) Manager - Dark Mode`; os diálogos mantêm seus próprios títulos.

## Desinstalação, atualização e rollback

Em um PowerShell elevado, com o IIS Manager fechado:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\uninstall.ps1
```

O script localiza o produto no registro de desinstalação, executa `msiexec /x` com log e verifica a remoção de arquivos, GAC, registro e dos dois atalhos. Também é possível desinstalar por **Configurações → Aplicativos → Instalados**.

- **Atualização:** o MSI usa um `UpgradeCode` fixo e `MajorUpgrade`: uma versão mais nova substitui a anterior instalada via MSI, e downgrades são bloqueados por padrão.
- **Rollback:** o Windows Installer faz rollback automático se a instalação falhar. Para voltar de versão após uma instalação concluída, desinstale e instale o pacote anterior.
- **Não há atualização automática.** Instalar uma nova versão é uma ação manual.
- **Sem assinatura Authenticode na 0.1.6:** o MSI desta release é entregue com hashes SHA-256. O fluxo de assinatura está implementado e foi validado com certificado autoassinado temporário; falta um certificado confiável para assinar os artefatos oficiais. Veja [CI e assinatura](docs/signing-and-ci.md). A chave de nome forte (`keys\IisDark.snk`) é local e nunca é publicada.
- **Instalação manual antiga:** se você instalou o Hook fora do MSI durante o desenvolvimento, remova-o (por exemplo com `scripts\hook-gac.ps1`) antes de usar o pacote oficial.

O MSI é construído com WiX Toolset 5 (`<File Assembly=".net">`), que usa as tabelas de assembly do Windows Installer para registrar o Hook no GAC — não usamos `gacutil.exe`.

## Requisitos

- Windows 10/11 x64 com IIS Manager 10. O tema e o instalador foram validados na 0.1.5 em Windows 11 Pro for Workstations 26H2 (build 26300), em uma VM Hyper-V limpa com Windows 11 Enterprise Evaluation 26H2 (build 26300.9457, IIS real) e em Windows Sandbox build 26100 (TestHost; o Sandbox não tem IIS por padrão).
- .NET Framework 4.8 (runtime e targeting pack para desenvolvimento).
- Para compilar: .NET SDK capaz de compilar `net48` (testado com 11.0.101), PowerShell 5.1+ e, opcionalmente para o instalador, WiX 5.0.2.
- IIS Manager instalado separadamente — o IisDark não instala nem altera o IIS.

## Arquitetura

- **IisDark.Launcher** (x64, manifesto `requireAdministrator`): localiza `InetMgr.exe`, valida PE x64, runtime e identidade/tipo do Hook; só então define `APPDOMAIN_MANAGER_ASM`, `APPDOMAIN_MANAGER_TYPE` e `IISDARK_RUN_ID` no processo filho. Se o preflight falhar, inicia o IIS sem o tema e retorna código 2. Usa `UseShellExecute=false`.
- **IisDark.Hook**: `AppDomainManager` de nome forte. No domínio padrão inicia o `WindowMonitor` (WH_CBT por thread + `SetWinEventHook` assíncrono), a ponte de `Control` WinForms e o `ThemeEngine` (classificação, estado, reaplicação, filho adicionado depois).
- **Tema**: paleta central, tema de ListView/TreeView/DataGridView/PropertyGrid/TabControl/ComboBox/ToolStrip, barra de título DWM e diálogos nativos `#32770` (`NativeDialogTheme`).
- **Logs de diagnóstico:** `%LOCALAPPDATA%\IisDark\Logs\launcher-<pid>.log` e `hook-<pid>.log`. Em testes, `IISDARK_TEST_MODE=1` e `IISDARK_TEST_LOG_DIR` redirecionam esses logs.
- O Hook precisa estar no GAC (ou em local totalmente confiável) para ser resolvido pelo `InetMgr.exe`. O nome forte é identidade, não fronteira de segurança; a proteção operacional vem do GAC e das ACLs de `Program Files`.

Detalhes do carregamento: [ADR 0001](docs/adr/0001-carregamento-por-appdomainmanager.md).

## Compilar e testar

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

O script gera uma chave de nome forte local em `keys\IisDark.snk` quando ela não existe, compila a solução em Release e executa a suíte console (**45 testes**). `*.snk` está no `.gitignore`; não publique a chave de desenvolvimento. A suíte não depende de VSTest nem de pacotes NuGet.

Para construir o MSI 0.1.6 (o WiX 5 fica em `.tools\wix5`, pasta ignorada; o script de build instala a extensão UI do WiX quando necessário):

```powershell
dotnet tool install --tool-path .tools\wix5 wix --version 5.0.2
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
# MSI em artifacts\release\0.1.6\IisDark-0.1.6.msi
```

Para gerar todos os artefatos de release (roda build/testes, MSI, zip, source zip e hashes; exige árvore Git limpa):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

O [workflow de CI](.github/workflows/ci.yml) roda em push na `main`, pull requests e `workflow_dispatch`: compila, executa os 45 testes, gera MSI/pacote/hashes e guarda os artefatos por 14 dias. Para assinar, use `-CodeSigningCertificatePath` com `-RequireValidSignature` e a variável `IISDARK_CODESIGN_PASSWORD`; os artefatos da 0.1.6 estão sem Authenticode porque o certificado confiável ainda está pendente. Detalhes em [docs/signing-and-ci.md](docs/signing-and-ci.md).

A instalação de desenvolvimento manual continua possível com [`scripts/hook-gac.ps1`](scripts/hook-gac.ps1) e o Launcher de `src\IisDark.Launcher\bin\Release\net48`. O Launcher define automaticamente os valores validados `IISDARK_CONTROL_BRIDGE=visual` e `IISDARK_VISUAL_TRIGGER=combined` no processo filho com tema; a suíte também usa esses valores no TestHost. `build.ps1` exige GAC sem `IisDark.Hook` e nenhum `InetMgr` aberto.

## Limitações conhecidas

- **Scrollbars nativas** continuam claras; `SetWindowTheme`/`AllowDarkModeForWindow` não surtiram efeito nesta build. FontDialog é parcial (listas e amostra claras).
- **OpenFileDialog:** a área DirectUI segue `AppsUseLightTheme` do Windows. No host escuro fica escuro; em Windows Sandbox build 26100 com tema claro, a moldura e os botões ficam escuros mas a lista fica clara. É uma limitação conhecida do diálogo nativo.
- **Exceção de shutdown do IIS:** o bridge captura (sem propagar e sem travar) uma `InvalidOperationException` de `ManagementFrame.UpdateUI` durante o fechamento após diálogos.
- **Cobertura parcial:** SaveFileDialog/FolderBrowserDialog/TaskDialog, menus/tooltips nativos, outros Common Controls, CheckBox/RadioButton/GroupBox em diálogos `#32770` e estados hover/pressionado/foco dos botões push próprios não estão cobertos.
- **Escopo de ambiente:** apenas um servidor esteve disponível para navegação ao vivo.

## Problemas e contribuição

- Reporte bugs e limitações em [GitHub Issues](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/issues) com versão do Windows, passos e captura de tela quando possível.
- Rode `build.ps1` antes de abrir um PR. Mudanças de tema devem vir com teste no TestHost e atualização das limitações.
- Não envie `keys\IisDark.snk` nem dados pessoais dos logs (`%LOCALAPPDATA%\IisDark\Logs`).

## Documentação

- [CI e assinatura Authenticode](docs/signing-and-ci.md)
- [Decisão de arquitetura: carregamento do Hook](docs/adr/0001-carregamento-por-appdomainmanager.md)
- [Histórico de versões](CHANGELOG.md) (em inglês)

## Licença

MIT. Veja [LICENSE](LICENSE).
