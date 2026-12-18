## Codex LTSC Migration v1.1.0

**Download `CodexMigration.exe` and `SHA256SUMS.txt`.** Run the exporter on the x64 PC with Codex installed. This unofficial, unsigned release contains the migration tool only.

- **Portable folder** — Pick an output location. Copy the whole versioned folder and run `Start Codex.exe` from a writable location. Keep the new `Data` folder private after login. Windows may retain caches or credentials.
- **Installer** — On the destination PC, use Browse or type a new or empty installation directory. Restore default returns to the per-user path. A custom installation keeps its tools in the selected directory.
- **Command line** — Use `--portable "<parent>"` on the exporter or `--install-dir "<path>"` on the generated installer. Existing `--export`, `--extract` and `--verify` commands remain available.

Existing installers do not gain a directory picker. Generate a fresh copy with v1.1.0. Windows 10 LTSC 2019 and 2021 x64 compatibility depends on the original Codex build. [Usage and limitations](https://github.com/cypress927/codex-ltsc/blob/v1.1.0/README.md)

## 简体中文

**下载 `CodexMigration.exe` 和 `SHA256SUMS.txt`。** 在已安装 Codex 的 x64 电脑上运行导出工具。发布附件只包含非官方迁移工具及校验文件，程序未签名。

- **便携文件夹** — 选择保存位置，复制整个带版本号的文件夹。在可写位置双击 `Start Codex.exe` 启动。登录后请妥善保管新建的 `Data` 目录。部分凭据和缓存可能留在系统中。
- **安装包** — 在旧电脑上点击“浏览”或输入新目录或空目录。“恢复默认目录”可回到当前用户的安装路径。自定义安装时随包工具也保存在所选目录中。
- **命令行** — 导出工具新增 `--portable "<父目录>"`，安装包新增 `--install-dir "<安装目录>"`。保留原有的 `--export`、`--extract` 和 `--verify`。

旧安装包不会自动增加目录选择功能，请用 v1.1.0 重新生成。Windows 10 LTSC 2019 和 2021 x64 的兼容性取决于所迁移的 Codex 版本。[中文使用说明与限制](https://github.com/cypress927/codex-ltsc/blob/v1.1.0/README.zh-CN.md)
