# Codex LTSC Migration

[简体中文](README.zh-CN.md) · [Download v1.1.0](https://github.com/cypress927/codex-ltsc/releases/tag/v1.1.0)

Export Codex from a PC with a Microsoft Store installation. Choose a **portable folder** or a **single Win32 installer** with a customizable destination. Neither requires Microsoft Store, winget, MSIX registration or administrator privileges on the destination PC when using a writable folder.

**Unofficial, unsigned and x64 only.** The download contains the migration tool. You supply the installed app. Keep your exports private and out of source control.

<img src="docs/export-en.png" width="580" alt="English exporter showing app and runtime versions, target compatibility and save folder">

## Move Codex to another PC

1. **On the source PC**, download `CodexMigration.exe` and `SHA256SUMS.txt`. Compare `(Get-FileHash .\CodexMigration.exe -Algorithm SHA256).Hash` in PowerShell with the published checksum.
2. Open `CodexMigration.exe` as the user who installed Codex. Confirm the detected version. You can switch between English and Simplified Chinese.
3. Choose a format and a save location. The exporter adds a number to existing names. Copy the output to the older PC, launch it as described below and sign in online.

| Format | What to copy | On the destination PC |
| --- | --- | --- |
| Portable folder | The entire `Codex-Portable-<version>-x64` folder | Put it in a writable location and double-click `Start Codex.exe`. |
| Installer | `Codex-Transfer-<version>-x64.exe` | Open the installer, choose a new or empty folder and select **Install and launch**. |

The exporter checks the installed program files against their package block maps and includes the latest compatible registered Codex Primary Runtime when available. It leaves credentials, settings, chat history and projects on the source PC.

### Portable folder

Keep `portable.flag`, the launcher, the app and bundled tools together. The launcher sets `CODEX_HOME` to `Data\CodexHome` for both desktop and CLI. The desktop profile goes in `Data\Desktop`. **Keep Data private after signing in.** Windows credentials and caches can still be machine-specific. Quit Codex before moving the whole folder. You may need to sign in again. The launcher creates no shortcut.

### Installer

<img src="docs/install-en.png" width="580" alt="Setup with an editable destination and a Restore default button">

Choose the exact folder for the program, for example `D:\Apps\Codex`. Custom installations keep bundled tools in the local `runtime` subfolder. **Restore default** selects `%LOCALAPPDATA%\CodexWin32\<version>-<hash>` and allows setup to populate an absent user tool cache. Existing caches are preserved. Open **Codex Win32** on the desktop or run `Start Codex.exe` in the installation folder. Setup refuses unrelated nonempty folders and verifies a matching installation before reuse.

To update, export again after updating the source PC. Install a different build into a new folder. Before removing a copy, quit Codex and back up any personal data you need.

## Compatibility

The targets are [Windows 10 Enterprise LTSC 2019 and 2021](https://learn.microsoft.com/en-us/windows/release-health/supported-versions-windows-client) on x64. Their respective builds, 17763 and 19044, include [.NET Framework 4.7.2 and 4.8](https://learn.microsoft.com/en-us/dotnet/framework/install/on-windows-and-server). The tool does not support 32-bit Windows or ARM.

The exporter warns when the source manifest minimum exceeds the LTSC 2019 build (17763). It keeps the original binaries, so missing Windows APIs can prevent startup. A user reported success on LTSC 2019 with an earlier repack of Codex 26.1212.5555.0, which declared a minimum of 19041. This release has not been independently tested there.

For that build the installer is about 1.3 GB. Allow at least 4 GB free on the destination in addition to the installer. Sizes vary by version. For manual extraction use a short, writable path to stay within the Windows path limit.

Store updates and shell integrations may be unavailable. [OpenAI's Windows sandbox guide](https://developers.openai.com/codex/windows/) describes Windows 10 support as best effort. Sandbox setup may separately require administrator approval.

## Command line

| Executable | Arguments | Action |
| --- | --- | --- |
| `CodexMigration.exe` | `--probe` | Show detected packages without exporting |
| `CodexMigration.exe` | `--export "<folder>"` | Write a transfer installer |
| `CodexMigration.exe` | `--portable "<parent folder>"` | Create a new versioned portable folder inside the chosen parent |
| Generated installer | `--verify` | Check the embedded archive without installing |
| Generated installer | `--install-dir "<folder>"` | Install directly into this folder without creating a shortcut or launching |
| Generated installer | `--extract "<new folder>"` | Extract without launching or creating a shortcut |

Use `--portable` for a folder with its own profile. The legacy `--extract` option requires a nonexistent path and retains the installed profile behavior.

Pass `--en` or `--zh` first to override the exporter or installer's language. These are GUI executables. In PowerShell, wait for completion and check the exit code. Zero means success.

```powershell
$p = Start-Process .\CodexMigration.exe -ArgumentList '--probe' -Wait -PassThru -RedirectStandardOutput .\probe.txt
Get-Content .\probe.txt -Encoding UTF8
$p.ExitCode
```

## Build

Run `./build.ps1` from the repository root in Windows PowerShell 5.1 or a newer PowerShell on Windows. It uses the .NET Framework C# compiler and writes `out/CodexMigration.exe`. Then run `./test.ps1` to check export, integrity, extraction and error handling with synthetic files. Tests require no Codex installation or account.
