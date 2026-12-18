# Codex LTSC Migration

[English](README.md) · [下载 v1.0.0](https://github.com/cypress927/codex-ltsc/releases/tag/v1.0.0)

在已通过 Microsoft Store 安装 Codex 的电脑上，生成一个可带到旧电脑使用的 Win32 安装包。旧电脑可以直接为当前用户安装，无需 Microsoft Store、winget、MSIX 注册或管理员权限。

**本工具为非官方项目，未签名，仅支持 x64。** 发布页提供迁移工具，Codex 程序来自你自己的安装。请妥善保管生成的迁移包，不要上传到公开网站或代码仓库。

<img src="docs/export-zh.png" width="580" alt="中文导出界面，显示程序和工具包版本、兼容性提示、保存位置">

## 迁移步骤

1. **在新电脑上**下载 `CodexMigration.exe` 和 `SHA256SUMS.txt`。在 PowerShell 中运行 `(Get-FileHash .\CodexMigration.exe -Algorithm SHA256).Hash`，对照文件中的校验值。
2. 使用安装 Codex 时的 Windows 账户打开 `CodexMigration.exe`。界面默认跟随系统语言，也可以手动切换简体中文和英文。确认识别出的版本，选择保存目录，开始导出。
3. **将 `Codex-Transfer-<版本号>-x64.exe` 复制到旧电脑。** 如果导出目录中有同名文件，工具会自动追加序号。双击迁移包完成安装，联网登录自己的账户即可使用。

导出时，工具会对照原软件包的分块哈希校验程序文件。如果当前用户已安装兼容的 Codex Primary Runtime，工具会一并导出最新的兼容版本。登录凭据、个人设置、聊天记录和项目文件都留在原电脑上。

以后可通过桌面的 **Codex Win32** 快捷方式启动。如果无法创建快捷方式，请打开 `%LOCALAPPDATA%\CodexWin32\<版本号>-<哈希值>` 中的 `Start Codex.exe`。安装时会保留旧电脑已有的运行时缓存。需要更新时，在新电脑上更新 Codex 后重新导出。需要移除某个版本时，退出程序，删除对应的版本目录和快捷方式即可。

## 兼容性

目标系统为 [Windows 10 企业版 LTSC 2019 和 2021](https://learn.microsoft.com/zh-cn/windows/release-health/supported-versions-windows-client) x64。两版系统的内部版本号分别为 17763 和 19044，预装的 [.NET Framework 分别为 4.7.2 和 4.8](https://learn.microsoft.com/zh-cn/dotnet/framework/install/on-windows-and-server)。不支持 32 位 Windows 或 ARM。

源包声明的最低系统版本高于 LTSC 2019 的 17763 时，导出界面会提醒你。迁移会保留原版 Codex，旧系统如果缺少所需的 API，程序仍可能无法启动。已有用户反馈，之前打包的 Codex 26.1212.5555.0 能在 LTSC 2019 上运行，尽管源包声明的最低版本为 19041。本次发布的工具尚未在该系统上独立验证。

这个版本生成的迁移包约为 1.3 GB。建议旧电脑存放迁移包后再预留至少 4 GB 空间。实际大小随版本变化。手动解压请选择较短且可写的新目录，避免超出 Windows 路径长度限制。

商店自动更新和部分系统集成功能可能不可用。[OpenAI 的 Windows 沙盒说明](https://developers.openai.com/codex/windows/)指出，Windows 10 的支持有限，配置沙盒时可能需要管理员单独授权。

## 命令行

| 程序 | 参数 | 用途 |
| --- | --- | --- |
| `CodexMigration.exe` | `--probe` | 仅查看识别到的安装信息 |
| `CodexMigration.exe` | `--export "<目录>"` | 导出迁移包 |
| 生成的迁移包 | `--verify` | 仅校验内嵌压缩包 |
| 生成的迁移包 | `--extract "<新目录>"` | 仅解压，不启动程序或创建快捷方式 |

将 `--zh` 或 `--en` 作为第一个参数传给导出工具或安装器，即可指定中文或英文。两个程序都是图形界面应用。在 PowerShell 中可等待程序结束后读取退出码，返回 0 表示成功。

```powershell
$p = Start-Process .\CodexMigration.exe -ArgumentList '--probe' -Wait -PassThru -RedirectStandardOutput .\probe.txt
Get-Content .\probe.txt -Encoding UTF8
$p.ExitCode
```

## 从源码构建

在 Windows 上使用 Windows PowerShell 5.1 或新版 PowerShell，进入仓库根目录运行 `./build.ps1`。脚本使用 .NET Framework 自带的 C# 编译器，生成 `out/CodexMigration.exe`。然后可运行 `./test.ps1`，用模拟文件测试导出、校验、解压和异常处理，无需安装 Codex 或登录账号。
