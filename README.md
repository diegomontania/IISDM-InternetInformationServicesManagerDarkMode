# Internet Information Services (IIS) Manager - Dark Mode

[![CI](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/actions/workflows/ci.yml/badge.svg)](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/actions/workflows/ci.yml)

**English** | [Português (Brasil)](README.pt-BR.md)

An open source (MIT) project that applies a dark theme to IIS Manager 10 (`InetMgr.exe`) without modifying or redistributing IIS binaries.

**Current release: 0.1.6**, with the limitations listed below.

## Screenshots

![IIS Manager Home in dark theme](docs/images/readme-home.png)

![Application Pools in dark theme](docs/images/readme-application-pools.png)

![Edit Application Pool with blue CheckBox](docs/images/readme-edit-application-pool.png)

## Installation — release 0.1.6

Requirements: Windows 10 1809+ or Windows 11 x64 with **IIS Manager installed**, .NET Framework 4.8 and 64-bit PowerShell. The installer requires elevation. Close IIS Manager before installing or updating.

1. Download the files from the [0.1.6 release](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/releases/tag/v0.1.6) — use `IisDark-0.1.6.zip` (full package) and check `SHA256SUMS.txt`.
2. Extract the zip and run the following from an elevated PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
```

`install.ps1` checks the MSI SHA-256 against `SHA256SUMS.txt`, validates prerequisites, runs the Windows Installer with logging and verifies the installation. Alternatively, run `IisDark-0.1.6.msi` directly: the MSI wizard has a **Custom Setup** page with optional **Desktop shortcut** and **Start Menu shortcut** features (both checked by default). With `install.ps1`, choose the same options with `-Shortcuts Both` (default), `Desktop`, `StartMenu` or `None`; for example, `install.ps1 -Shortcuts Desktop`.

The MSI installs to `C:\Program Files\IisDark`:

- `IisDark.Launcher.exe` and its config;
- `hook\IisDark.Hook.dll` (the copy used by preflight);
- the `IisDark.Hook` assembly in the GAC, registered through Windows Installer;
- `LICENSE`, `README.md` and `README.pt-BR.md`;
- optional **Internet Information Services (IIS) Manager - Dark Mode** shortcuts in the Start Menu and/or on the Desktop (selected by default), both starting the Launcher (and therefore the themed IIS) and using the included IisDark icon;
- an “IisDark” entry in Apps & Features.

Then start IIS Manager with the theme:

```powershell
& 'C:\Program Files\IisDark\IisDark.Launcher.exe'
```

The Launcher validates architecture, runtime and that the Hook resolves from the GAC before opening IIS. `--no-theme` opens IIS without the Hook; `--help` shows the options. Exit codes: `0` started with the theme (or without it via `--no-theme`), `2` started without the theme because preflight did not allow the Hook, `1` failed before starting.

When the theme is active, the main window title becomes `Internet Information Services (IIS) Manager - Dark Mode`; dialogs keep their own titles.

## Uninstall, upgrade and rollback

From an elevated PowerShell, with IIS Manager closed:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\uninstall.ps1
```

The script finds the product in the uninstall registry, runs `msiexec /x` with logging and verifies removal of files, GAC entry, registry data and both shortcuts. You can also uninstall through **Settings → Apps → Installed apps**.

- **Upgrade:** the MSI uses a fixed `UpgradeCode` and `MajorUpgrade`: a newer MSI version replaces the previous MSI-installed version, and downgrades are blocked by default.
- **Rollback:** Windows Installer automatically rolls back a failed installation. To roll back after a successful installation, uninstall and install the previous package.
- **No automatic updates.** Updating is a manual action.
- **No Authenticode signature in 0.1.6:** the MSI is delivered with SHA-256 hashes. The signing flow is implemented and was tested with a temporary self-signed certificate; a trusted certificate is still required before signing official artifacts. See [CI and signing](docs/signing-and-ci.md). The strong-name key (`keys\IisDark.snk`) is local and never published.
- **Legacy manual installs:** if you installed the Hook outside the MSI during development, remove it (for example with `scripts\hook-gac.ps1`) before using the official package.

The MSI is built with WiX Toolset 5 (`<File Assembly=".net">`), which uses the Windows Installer assembly tables to register the Hook in the GAC — `gacutil.exe` is not used.

## Requirements

- Windows 10/11 x64 with IIS Manager 10. The theme and the installer were validated in 0.1.5 on Windows 11 Pro for Workstations 26H2 (build 26300), in a clean Hyper-V VM with Windows 11 Enterprise Evaluation 26H2 (build 26300.9457, real IIS) and in Windows Sandbox build 26100 (TestHost; the Sandbox has no IIS by default).
- .NET Framework 4.8 (runtime and targeting pack for development).
- To build: a .NET SDK capable of building `net48` (tested with 11.0.101), PowerShell 5.1+ and, optionally for the installer, WiX 5.0.2.
- IIS Manager is installed separately — IisDark does not install or modify IIS.

## Architecture

- **IisDark.Launcher** (x64, `requireAdministrator` manifest): locates `InetMgr.exe`, validates PE x64, runtime and Hook identity/type; only then sets `APPDOMAIN_MANAGER_ASM`, `APPDOMAIN_MANAGER_TYPE` and `IISDARK_RUN_ID` in the child process. If preflight fails, it starts IIS without the theme and returns exit code 2. Uses `UseShellExecute=false`.
- **IisDark.Hook**: a strong-named `AppDomainManager`. In the default domain it starts the `WindowMonitor` (per-thread WH_CBT + asynchronous `SetWinEventHook`), the WinForms `Control` bridge and the `ThemeEngine` (classification, state, reapplication, controls added later).
- **Theme**: central palette, theming for ListView/TreeView/DataGridView/PropertyGrid/TabControl/ComboBox/ToolStrip, DWM title bar and native `#32770` dialogs (`NativeDialogTheme`).
- **Diagnostic logs:** `%LOCALAPPDATA%\IisDark\Logs\launcher-<pid>.log` and `hook-<pid>.log`. In tests, `IISDARK_TEST_MODE=1` and `IISDARK_TEST_LOG_DIR` redirect these logs.
- The Hook must be in the GAC (or in a fully trusted location) to be resolved by `InetMgr.exe`. Strong naming is identity, not a security boundary; operational protection comes from the GAC and the `Program Files` ACLs.

Loading details: [ADR 0001](docs/adr/0001-carregamento-por-appdomainmanager.md) (in Portuguese).

## Build and test

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The script creates a local strong-name key at `keys\IisDark.snk` when it does not exist, builds the solution in Release and runs the console suite (**45 tests**). `*.snk` is in `.gitignore`; do not publish the development key. The suite does not depend on VSTest or NuGet packages.

To build the 0.1.6 MSI (WiX 5 lives in `.tools\wix5`, an ignored folder; the build script installs the WiX UI extension when needed):

```powershell
dotnet tool install --tool-path .tools\wix5 wix --version 5.0.2
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
# MSI at artifacts\release\0.1.6\IisDark-0.1.6.msi
```

To generate all release artifacts (runs build/tests, MSI, package zip, source zip and hashes; requires a clean Git tree):

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-release.ps1
```

The [CI workflow](.github/workflows/ci.yml) runs on pushes to `main`, pull requests and `workflow_dispatch`: it builds, runs the 45 tests, generates the MSI/package/hashes and stores the artifacts for 14 days. To sign, use `-CodeSigningCertificatePath` with `-RequireValidSignature` and the `IISDARK_CODESIGN_PASSWORD` variable; the 0.1.6 artifacts are unsigned because a trusted certificate is still pending. Details in [docs/signing-and-ci.md](docs/signing-and-ci.md).

Manual development installation remains possible with [`scripts/hook-gac.ps1`](scripts/hook-gac.ps1) and the Launcher in `src\IisDark.Launcher\bin\Release\net48`. The Launcher automatically sets the validated `IISDARK_CONTROL_BRIDGE=visual` and `IISDARK_VISUAL_TRIGGER=combined` values for the themed child process; the suite also uses these values in TestHost. `build.ps1` requires an empty IisDark GAC entry and no running `InetMgr`.

## Known limitations

- **Native scrollbars** stay light; `SetWindowTheme`/`AllowDarkModeForWindow` had no effect on this build. FontDialog is partial (light lists and preview).
- **OpenFileDialog:** the DirectUI area follows Windows `AppsUseLightTheme`. On a dark host it is dark; in Windows Sandbox build 26100 with a light theme, the frame and buttons are dark but the list is light. This is a known limitation of the native dialog.
- **IIS shutdown exception:** the bridge catches (does not propagate or hang on) an `InvalidOperationException` from `ManagementFrame.UpdateUI` during shutdown after dialogs.
- **Partial coverage:** SaveFileDialog/FolderBrowserDialog/TaskDialog, native menus/tooltips, other Common Controls, CheckBox/RadioButton/GroupBox in `#32770` dialogs, and hover/pressed/focus states of our own push buttons are not covered.
- **Environment scope:** only one server was available for live navigation.

## Issues and contributing

- Report bugs and limitations at [GitHub Issues](https://github.com/diegomontania/IISDM-InternetInformationServicesManagerDarkMode/issues) with the Windows version, steps and a screenshot when possible.
- Run `build.ps1` before opening a PR. Theme changes should include a TestHost test and updates to the limitations.
- Do not commit `keys\IisDark.snk` or personal data from logs (`%LOCALAPPDATA%\IisDark\Logs`).

## Documentation

- [CI and Authenticode signing](docs/signing-and-ci.md) (in Portuguese)
- [Architecture decision: loading the Hook](docs/adr/0001-carregamento-por-appdomainmanager.md) (in Portuguese)
- [Changelog](CHANGELOG.md)

## License

MIT. See [LICENSE](LICENSE).
