# QCE 一键启动器

把 [QQ Chat Exporter](https://github.com/shuakami/qq-chat-exporter)（QCE）打包成**一个 exe**，下载后双击就能导出 QQ 聊天记录，不需要解压、不需要命令行、不需要自己找令牌。

## 怎么用

1. 到 [Releases](https://github.com/AlbertAlchemist/qce-launcher/releases/latest) 下载 `QCE-Launcher-v6.4.3.exe`，双击运行
2. 如果 QQ 正在运行，程序会问你能不能先关掉 QQ，点「确定」
3. 在弹出的 QQ 窗口里登录（扫码或快捷登录）
4. 登录成功后，浏览器会自动打开导出页面并**自动填好访问令牌**，直接开始导出

以后每次要导出，再双击这个 exe 就行。

> 需要电脑上装有新版 QQ（QQNT），没有的话程序会引导你去 [im.qq.com](https://im.qq.com) 下载。

## 本项目的贡献

QCE 本身的导出能力完全来自上游项目。本仓库做的是**把它变成普通人也能用的东西**，具体包括：

1. **单文件 exe 分发**：把官方 Framework 运行包内置进一个 exe，首次运行自动解压，用户不再需要处理 zip、目录和 bat 脚本。
2. **兼容新版 QQ**：默认改用 Framework 模式，绕开 Shell 模式在 QQNT 9.9.37 上启动后直接退出的问题（上游 [#719](https://github.com/shuakami/qq-chat-exporter/issues/719)、[#730](https://github.com/shuakami/qq-chat-exporter/issues/730)）。
3. **自动处理正在运行的 QQ**：已有 QQ 实例会占住单实例锁，导致注入的 QQ 卡住、服务起不来，而且没有任何提示。启动器会检测到这种情况，经用户确认后关闭 QQ 再启动。
4. **自动查找 QQ**：从注册表（Uninstall / App Paths）和常见安装目录查找 QQNT，排除旧版 QQ；找不到时用图形界面引导用户下载或手动选择。
5. **令牌免手动**：服务启动后自动读取 `accessToken`，通过 QCE 自带的一键登录链接（`/qce/auth?token=…`）打开浏览器，用户不用再去翻 `security.json`；另外提供「复制访问令牌」按钮。
6. **图形化进度和中文报错**：五个步骤的进度显示、可操作的中文错误提示，以及 `launcher.log` 方便排查问题；提供「退出 QQ 并停止」按钮。
7. **可复现的干净构建**：`build.ps1` 只用 Windows 自带的 csc 编译，从官方包重新生成运行包，并剔除日志和本机 QQ 账号配置，避免把个人信息打进发布文件。

作者：[AlbertAlchemist](https://github.com/AlbertAlchemist)，与 [Claude Code](https://claude.com/claude-code) 协作完成。

## 它做了什么

| 步骤 | 原来需要用户自己做 | 现在 |
| --- | --- | --- |
| 解压运行包 | 手动解压 zip 到固定目录 | 首次运行自动解压到 `%LOCALAPPDATA%\QCE-Launcher` |
| 找 QQ 路径 | 运行 bat，失败时手动输入路径 | 自动从注册表、常见目录查找；找不到时弹窗引导 |
| 关闭已运行的 QQ | 手动退出 QQ | 弹窗确认后自动关闭 |
| 启动注入 | 运行 `napiLoader.bat` | 自动以 NapCat Framework 方式启动 QQ（不弹黑窗口） |
| 访问令牌 | 去 `%USERPROFILE%\.qq-chat-exporter\security.json` 里找 `accessToken` | 自动读取，并用一键登录链接打开浏览器；也可一键复制 |

使用 **Framework 模式**而不是 Shell 模式，是因为 Shell 模式在 QQ 9.9.37 上会直接退出（上游 issue [#719](https://github.com/shuakami/qq-chat-exporter/issues/719)），Framework 模式在新版 QQ 上可以正常使用。

## 常见问题

**Windows 提示「Windows 已保护你的电脑」？**
这个 exe 没有数字签名，所以 SmartScreen 会拦一下。点「更多信息」→「仍要运行」即可。

**杀毒软件报毒？**
QCE 需要把导出插件注入到 QQ 进程里才能读取聊天记录，这种行为容易被杀毒软件误报。如有顾虑，可以对照本仓库源码自行编译。

**QQ 提示「文件已损坏」或者启动后马上退出？**
先到 [im.qq.com](https://im.qq.com) 把 QQ 更新到最新版再试。还是不行就点启动器右下角的「查看日志」，把 `launcher.log` 附在 issue 里。

**导出的文件在哪？**
在导出页面里可以看到和打开导出目录。QCE 的配置和导出数据在 `%USERPROFILE%\.qq-chat-exporter`。

**怎么停止？**
点启动器上的「退出 QQ 并停止」，或者直接退出 QQ。只关掉启动器窗口不会停止导出服务。

**怎么卸载？**
删除 exe，以及 `%LOCALAPPDATA%\QCE-Launcher` 文件夹。要连导出数据一起删，再删除 `%USERPROFILE%\.qq-chat-exporter`。

## 自己编译

只需要 Windows 自带的 .NET Framework 4.x，不用装 Visual Studio：

```powershell
# 先从上游 Releases 下载 NapCat-Framework-QCE-v6.4.3.zip
powershell -ExecutionPolicy Bypass -File build.ps1 -FrameworkZip .\NapCat-Framework-QCE-v6.4.3.zip
# 产物在 release\QCE-Launcher-v6.4.3.exe
```

内置的运行包来自上游官方发布的 `NapCat-Framework-QCE-v6.4.3.zip`，未做任何修改（构建时只会去掉其中的日志和本机配置文件，如果有的话）。

## 许可证与致谢

- 本启动器以 [GPL-3.0](LICENSE) 发布
- 导出功能全部来自 [shuakami/qq-chat-exporter](https://github.com/shuakami/qq-chat-exporter)（GPL-3.0）
- 底层框架来自 [NapNeko/NapCatQQ](https://github.com/NapNeko/NapCatQQ)

本工具仅用于导出**你自己账号**的聊天记录，请遵守相关法律法规和 QQ 用户协议。
