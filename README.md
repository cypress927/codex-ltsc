# Codex LTSC Migration

[简体中文](README.zh-CN.md) · [Download v1.2.0](https://github.com/cypress927/codex-ltsc/releases/tag/v1.2.0) · [Standalone Codex Doctor](https://github.com/cypress927/codex-ltsc/releases/download/v1.2.0/CodexDoctor.exe)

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

## Run Codex Doctor on the destination PC

Accept the prompt after setup or on first portable launch, or double-click **CodexDoctor.exe** next to `Start Codex.exe` later. For a v1.0 or v1.1 export, download the standalone Doctor, compare its SHA-256 checksum with the release and use **Browse** to select the migrated folder. You can keep your existing export.

<img src="docs/doctor-en.png" width="720" alt="Codex Doctor with the Core check and Full check buttons">

| Mode | What it checks | When to use it |
| --- | --- | --- |
| **Core check** | Checks startup file hashes, x64 layout and CLI execution. Opens or reuses the desktop in this folder. Looks for the backend, checks process package identity and observes the same process for 12 seconds with a visible, responsive window. | First launch or suspected crashes. Keep the window open, then confirm the sign-in screen or workspace. |
| **Full check** | Includes Core, verifies the remaining inventory and tests terminal support, Git, PowerShell, search, plugin signatures, browser modules, SQLite, LevelDB, Python and Node.js. Uses temporary XLSX, DOCX, PPTX, PDF and image samples. Adds interactive checks. | Before using extra features. Add-on failures are listed separately, with an independent core result. |

**Run only on a trusted export.** Both buttons run Codex normally. The app may go online and use its profile. The inventory detects copy damage and cannot authenticate a malicious replacement. Quit the migrated copy first to test a cold start. A responsive window cannot establish correct rendering or long-term stability. Choose **No** for a blank screen, crash or error. Doctor leaves Codex open.

On a Windows 11 test PC, Codex 26.1215.2850.0 installed in a custom folder reached the sign-in screen. It also attempted to download tools to its user cache and reported updater errors related to missing package identity. Doctor tests components from the export inventory. The desktop may use a different cached version and consume additional bandwidth on first launch.

### Live checks after sign-in

1. Finish **Full check**. Sign in yourself in the migrated app, then choose **Live checks** in Doctor. Never enter credentials in Doctor. Sending instructions to Codex may use your model allowance.
2. Select **Computer Use**, copy the instruction and send it to the migrated Codex. The instruction omits the code. Watch Codex read the six-character code from the test window, type it and click **Verify**. A correct response records **Interaction**. Select **I verified it** only if you saw the migrated app complete it.
3. For **In-app browser**, choose **Start local page** and send the generated instruction to the same app. The form listens only on a random port on `127.0.0.1`. It stops on success, switching tests, closing the dialog or after five minutes. A browser policy may restrict access. Leave the item pending or mark an issue in that case.
4. Check model replies and chat history, file edits, terminal permissions, image attachments, generated files, connected plugins and notifications using the remaining prompts. Use synthetic data and keep your normal security settings. Availability depends on the build, account and operating system.

**Detected** means present only. Skipped and pending checks do not count as passes. Parsing Computer Use code offline does not establish desktop control. **Save report** writes a UTF-8 text file with system and component versions, results and user confirmations. It omits screenshots, challenge codes, raw logs and full paths. No report is uploaded. Review the file before sharing. Save before changing languages, folders or running another check.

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
| `CodexDoctor.exe` | `--check --core` | Core with desktop startup by default. Screen confirmation remains pending in CLI mode. |
| `CodexDoctor.exe` | `--check --full` | Full check, with live tests marked pending |
| `CodexDoctor.exe` | `--offline` | Add to either check to omit desktop startup. No sign-in or model calls. |
| `CodexDoctor.exe` | `--root "<folder>"` | Select the folder containing the launcher. Defaults to Doctor's folder. |
| `CodexDoctor.exe` | `--report "<new file.txt>"` | With `--check`, write a new report without replacing an existing file |

Use `--portable` for a folder with its own profile. The legacy `--extract` option requires a nonexistent path and retains the installed profile behavior.

Pass `--en` or `--zh` first to choose a language. Doctor exits with 0 when no executed automated check failed, 1 for failures or incomplete execution, and 2 for usage or report errors. Review skipped, optional and manual items in the report. Share the file from `--report` after reviewing it. The desktop app can print separate logs containing local paths to the terminal.

```powershell
$p = Start-Process .\CodexDoctor.exe -ArgumentList '--en --check --full --offline --report "result.txt"' -PassThru
$p.WaitForExit()
$p.ExitCode
```

```powershell
$p = Start-Process .\CodexMigration.exe -ArgumentList '--probe' -Wait -PassThru -RedirectStandardOutput .\probe.txt
Get-Content .\probe.txt -Encoding UTF8
$p.ExitCode
```

## Build

Run `./build.ps1` from the repository root in Windows PowerShell 5.1 or a newer PowerShell on Windows. It uses the .NET Framework C# compiler and writes `out/CodexMigration.exe`, `out/CodexDoctor.exe` and checksums. Developers can run `./test.ps1` for export, integrity, extraction, diagnostic reports and error handling using synthetic files and a loopback form. No installation or account is needed. For a real destination PC run `CodexDoctor.exe`.
