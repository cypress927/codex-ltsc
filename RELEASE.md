## Codex LTSC Migration v1.2.0

**New export** — Download `CodexMigration.exe`. Both the portable folder and the installer with a custom destination include Codex Doctor. After setup or on the first portable launch, accept the prompt to open Doctor.

**Already migrated** — Download `CodexDoctor.exe` alone and select the trusted folder containing `Start Codex.exe`. Check the download against `SHA256SUMS.txt`.

- **Core check** opens or reuses the migrated app. Doctor checks the files and CLI, watches the same window process for 12 seconds, and asks you to confirm the sign-in page or workspace. Quit the migrated copy first to test a cold start.
- **Full check** adds development tools, plugins, databases, office files, PDFs and images. After sign-in, choose **Live checks** for Computer Use and the in-app browser. Each has a dedicated test. Additional prompts cover chats, project edits, attachments and more.
- Both checks may launch Codex and use its normal profile and network. For offline automation use `--check --full --offline`. Review skipped and pending items in the local text report. Only send live prompts when you want to use your model allowance.

Unofficial, unsigned, Windows x64. No Codex payload or account data is included. Windows 10 LTSC 2019 and 2021 compatibility depends on your machine and Codex build. [English instructions](https://github.com/cypress927/codex-ltsc/blob/v1.2.0/README.md)

## 简体中文

**新迁移** — 下载 `CodexMigration.exe`。自选目录的安装包和便携版都内置诊断工具。安装完成或首次启动便携版时，请按提示打开诊断工具。

**已迁移** — 单独下载 `CodexDoctor.exe`，选择含 `Start Codex.exe` 的可信目录即可。请对照 `SHA256SUMS.txt` 校验下载文件。

- **核心检测**会校验启动文件、运行 CLI、打开或复用迁移版窗口，观察同一进程是否连续响应 12 秒。请亲自确认是否看到了登录页或工作区。测试冷启动时请先退出迁移版。
- **全面检测**包含核心检测，额外检查开发工具、插件、数据库、Office 文件、PDF 与图像。登录后请点击**交互实测**，用测试窗口验证 Computer Use，用本机临时网页验证内置浏览器。还提供会话、文件编辑和附件等实测指引。
- 两种检测都可能启动 Codex，使用当前副本的配置并联网。只需离线测试时可用 `--check --full --offline`。报告保存在本地，请留意跳过项与待确认项。向 Codex 发送交互测试指令可能消耗模型额度。

本项目为非官方工具，未签名，仅支持 Windows x64。公开下载不包含 Codex 本体和账号数据。Windows 10 LTSC 2019 和 2021 的实际兼容性取决于设备和 Codex 版本。[中文使用说明](https://github.com/cypress927/codex-ltsc/blob/v1.2.0/README.zh-CN.md)
