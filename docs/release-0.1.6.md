# IisDark 0.1.6

Dark theme for IIS Manager (Internet Information Services) on Windows 10 and 11.

This version has leaner documentation in the packages. The theme, the Launcher and the installer behave as in 0.1.5.

## Files

- `IisDark-0.1.6.zip` — full package: MSI, `install.ps1`, `uninstall.ps1`, READMEs, license, these notes and checksums.
- `IisDark-0.1.6.msi` — the installer alone.
- `IisDark-0.1.6-source.zip` — source code of this version.
- `SHA256SUMS.txt` — SHA-256 hashes of the files above.

## Requirements

- Windows 10 1809+ or Windows 11 x64 with **IIS Manager** installed.
- .NET Framework 4.8.
- Administrator rights. Close IIS Manager before installing, upgrading or removing.

## Install

Run `IisDark-0.1.6.msi`, or extract the zip and run `install.ps1` in an elevated 64-bit PowerShell. Installing over an earlier version replaces it.

Then open IIS through the **Internet Information Services (IIS) Manager - Dark Mode** shortcut.

## Known limitations

- The MSI is **not Authenticode-signed**, so Windows may show a warning. Check the file against `SHA256SUMS.txt`.
- Native scrollbars stay light, and some native dialogs are only partially covered. See the README.
