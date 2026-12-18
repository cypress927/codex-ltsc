## Codex LTSC Migration v1.0.0

**Download `CodexMigration.exe` and `SHA256SUMS.txt`.** Compare the SHA-256 checksum before running the tool on the x64 PC where Codex is installed. This unofficial, unsigned release contains the exporter only.

- Switch between English and Simplified Chinese. The tool detects the current user's Store installation and the latest compatible registered Primary Runtime.
- Export one `Codex-Transfer-<version>-x64.exe`, then copy it privately to the older PC and double-click it. The installer runs per user without Store, winget or MSIX registration.
- Credentials, settings, chats and projects stay on the source PC. Sign in again on the destination PC.

Targets include Windows 10 LTSC 2019 and 2021 x64. The manifest minimum may exceed the destination build. A user reported that an earlier repack of Codex 26.1212.5555.0 worked on LTSC 2019. This release has not been independently verified there. [Usage and limitations](https://github.com/cypress927/codex-ltsc/blob/v1.0.0/README.md)

## 简体中文

**下载 `CodexMigration.exe` 和 `SHA256SUMS.txt`。** 核对 SHA-256 后，在已安装 Codex 的 x64 电脑上运行工具。本次发布仅提供非官方迁移工具，程序未签名。

- 界面可切换简体中文和英文。工具自动识别当前用户安装的商店版 Codex，以及已注册的最新兼容版 Primary Runtime。
- 导出单个 `Codex-Transfer-<版本号>-x64.exe`，自行复制到旧电脑并双击安装。安装仅针对当前用户，无需商店、winget 或 MSIX 注册。
- 登录凭据、设置、聊天记录和项目保留在原电脑上。在旧电脑上重新登录即可。

目标系统包括 Windows 10 LTSC 2019 和 2021 x64。原软件包声明的最低系统版本可能高于目标系统。已有用户反馈，早期手工打包的 Codex 26.1212.5555.0 能在 LTSC 2019 上运行，本次发布尚未在该系统上独立验证。[使用说明与限制](https://github.com/cypress927/codex-ltsc/blob/v1.0.0/README.zh-CN.md)
