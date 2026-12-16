# GPTLaunch

Windows x64 上的 ChatGPT 代理启动器。目标环境为带 chatgpt-desktop.exe 执行别名的 OpenAI.Codex 应用包和 .NET Framework 4.8。程序使用 C# 和 WinForms，自绘纸飞机、控件及多尺寸图标。依赖系统自带的框架程序集。

[使用与测试](tools/使用与测试.txt) · [更新日志](CHANGELOG.md)

## 实现

通过已注册的 Windows 应用执行别名启动。优先查找包专用别名，其次查找当前用户 WindowsApps 目录下的公共别名。仅使用绝对路径，不扫描 PATH。启动前只探测配置的 TCP 端口，单击「测试连接」或确认切换代理时请求到 chatgpt.com:443 的 HTTP CONNECT 隧道。兼容 HTTP 和 Mixed 端口，不处理密码，不提供 SOCKS 转换。

给新进程的启动参数传入 Chromium 代理地址和本地绕过列表。通过 ProcessStartInfo.EnvironmentVariables 设置 HTTP_PROXY、HTTPS_PROXY、ALL_PROXY、WS_PROXY、WSS_PROXY、NODE_USE_ENV_PROXY 和 NO_PROXY。不会修改当前用户环境、系统代理或 TUN。客户端和子进程是否采用这些选项要在真实版本中验证，未使用驱动强制转发。仅点击测试成功、出现新窗口或看到 TCP 连接均不能保证每一项功能使用代理。

## 运行中的 ChatGPT

按应用包路径、登录会话和主进程识别当前实例。读取启动参数中的 --proxy-server，过滤 Chromium 辅助进程，区分匹配、未指定、代理不同和无法确认。面板还会异步读取当前实例及其子进程到指定代理的 TCP 连接数。空闲时不根据零连接判定断网。IP 和 localhost 支持连接统计，主机名只核对参数。

未指定代理或代理不一致时，面板保留「返回 ChatGPT」并显示「使用代理重新启动」。快速启动遇到不一致时也会打开面板。重启前须单独确认，默认选择「否」。确认后检查别名、代理隧道和进程身份，再请求原实例正常关闭。若留在托盘，可以在 60 秒内手动退出。启动器会等原进程退出再启动并检查新实例的代理参数。不会强制结束客户端或其他后台。若期间出现其他实例，本次重启取消。

## 构建与测试

使用 Windows x64、.NET 10 SDK 和 .NET Framework 4.8。PowerShell 在项目根目录执行 .\Build.ps1，可用 -Dotnet 指定 SDK 的 dotnet.exe。首次还原需要 NuGet 的框架引用包。SDK 和构建缓存不随发布版分发。

脚本运行锁定依赖还原、Release 构建、自动测试和多 DPI 预览，输出到 dist 和 previews。Icon.ps1 用于重新绘制 src/GPTLaunch.ico，正常构建使用已提供的图标。

测试使用本地临时 TCP 监听器、同一测试 EXE 的子进程和模拟的客户端窗口接口。测试不会启动或关闭真实的 ChatGPT，不修改实际配置。只读检测别名、包版本、进程和代理参数。诊断入口为 GPTLaunch.exe --inspect，强制打开设置可用 --settings。

## 发布到 GitHub Releases

平时把用户能感知的变化写在 [CHANGELOG.md](CHANGELOG.md) 的 `## [Unreleased]` 下。准备发布时，在它下面插入版本标题，将本次内容移到标题下。下面的示例使用不带 `v` 的版本号，日期可省略。

~~~markdown
## [Unreleased]

## [1.2.0] - 2026-12-16

### 修复

- 修复从托盘退出后无法重新打开客户端的问题。
~~~

提交代码和更新日志后，给同一个提交打标签并推送。下面以已经写好日志的 `v1.1.0` 为例。

~~~powershell
git tag -a v1.1.0 -m "GPTLaunch v1.1.0"
git push origin main
git push origin v1.1.0
~~~

[发布工作流](.github/workflows/release.yml) 在推送版本标签时运行，忽略标签删除事件。它从对应的二级标题提取正文，遇到下一个二级标题停止。缺失、重复或空白的版本说明会使发布失败。标签注释只需简短标识版本。发布版 EXE 的版本号取自标签。

- `v1.2.0` 发布正式版。`v1.2.0-alpha.1`、`v1.2.0-beta.1` 和 `v1.2.0-rc.1` 发布预览版，不标记为最新版。预览版也要有完全匹配的标题，例如 `## [1.2.0-rc.1]`。
- Windows 构建和测试通过后，上传单文件 EXE、包含 EXE 和两个辅助文件的 ZIP，以及 `SHA256SUMS.txt`。工作流使用内置 `GITHUB_TOKEN` 的 `contents: write` 权限。
- GitHub Release 文案由 `CHANGELOG.md` 生成。若发布后在网页上修正文案，请把修改同步回日志，方便下次查阅。

在 PowerShell 7 中可以先预览文案，或在本地完整构建。两条命令都不会创建标签或发布到 GitHub。

~~~powershell
./scripts/Prepare-Release.ps1 -Tag v1.1.0 -NotesOnly
./scripts/Prepare-Release.ps1 -Tag v1.1.0
~~~

## 目录

- src 包含主程序、界面、代理检测和只读连接检查。
- tests 包含离线验证和界面预览。
- tools 包含可选的检查快捷入口及使用说明。
- dist 中 GPTLaunch.exe 是唯一必需的运行文件。

实现参考 [Launch Deck 的基础代理思路](https://github.com/gaopengbin/codex-launch-deck) 和 [Microsoft 进程环境变量接口](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.processstartinfo.environmentvariables?view=netframework-4.8.1)。
