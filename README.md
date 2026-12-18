# Codex LTSC Migration

[简体中文](README.zh-CN.md) · [Download v1.0.0](https://github.com/cypress927/codex-ltsc/releases/tag/v1.0.0)

Create a single Win32 installer for an older Windows PC from an existing Microsoft Store installation of Codex. The destination PC can install the app for the current user without Microsoft Store, winget, MSIX registration or administrator privileges.

**Unofficial, unsigned and x64 only.** The download contains the migration tool. You supply the installed app. Keep the generated installer private and out of source control.

<img src="docs/export-en.png" width="580" alt="English exporter showing app and runtime versions, target compatibility and save folder">

## Move Codex to another PC

1. **On the source PC**, download `CodexMigration.exe` and `SHA256SUMS.txt`. Compare `(Get-FileHash .\CodexMigration.exe -Algorithm SHA256).Hash` in PowerShell with the published checksum.
2. Run `CodexMigration.exe` as the user who installed Codex. The interface follows the Windows display language and lets you switch between English and Simplified Chinese. Check the detected version, choose an output folder and export.
3. **Copy `Codex-Transfer-<version>-x64.exe` to the destination PC.** If the name already exists, the exporter adds a number. Double-click this file and sign in with your own account. Internet access is required to use the service.

The exporter checks the installed program files against their package block maps and includes the latest compatible registered Codex Primary Runtime when available. It leaves credentials, settings, chat history and projects on the source PC.

Use the **Codex Win32** desktop shortcut to reopen the app. If shortcut creation is unavailable, open `Start Codex.exe` under `%LOCALAPPDATA%\CodexWin32\<version>-<hash>`. Setup preserves existing runtime caches. To update, export again after updating Codex on the source PC. To remove a copy, close it and delete its version folder and shortcut.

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
| Generated installer | `--verify` | Check the embedded archive without installing |
| Generated installer | `--extract "<new folder>"` | Extract without launching or creating a shortcut |

Pass `--en` or `--zh` first to override the exporter or installer's language. These are GUI executables. In PowerShell, wait for completion and check the exit code. Zero means success.

```powershell
$p = Start-Process .\CodexMigration.exe -ArgumentList '--probe' -Wait -PassThru -RedirectStandardOutput .\probe.txt
Get-Content .\probe.txt -Encoding UTF8
$p.ExitCode
```

## Build

Run `./build.ps1` from the repository root in Windows PowerShell 5.1 or a newer PowerShell on Windows. It uses the .NET Framework C# compiler and writes `out/CodexMigration.exe`. Then run `./test.ps1` to check export, integrity, extraction and error handling with synthetic files. Tests require no Codex installation or account.
