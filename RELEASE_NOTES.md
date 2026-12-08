## QCE 一键启动器 v6.4.3

**下载 `QCE-Launcher-v6.4.3.exe`，双击就能用。** 不用解压，不用命令行，访问令牌自动填好。

### 使用步骤
1. 双击 `QCE-Launcher-v6.4.3.exe`
2. 如果 QQ 开着，按提示让它先关掉 QQ
3. 在弹出的 QQ 窗口里登录
4. 浏览器自动打开导出页面，并且已经登录好了，直接导出

> 第一次运行时 Windows 可能提示「Windows 已保护你的电脑」，点「更多信息」→「仍要运行」。

### 相比直接使用上游包，本版本做了什么
- 一个 exe 搞定：内置官方 Framework 运行包，首次运行自动解压
- 默认使用 Framework 模式，绕开 Shell 模式在 QQ 9.9.37 上直接退出的问题（上游 #719）
- 自动查找 QQ；如果 QQ 正在运行，确认后自动关闭再重新启动（否则注入的 QQ 会卡住、服务起不来）
- 登录后自动读取访问令牌，浏览器打开时已经登录好；也可以一键复制令牌
- 图形界面显示进度，出错时给出中文提示，并记录日志

### 内含版本
- QQ Chat Exporter 6.4.3（Framework 模式）
- NapCat v4.18.42

### 测试情况
- Framework 模式已在 QQNT 9.9.37-54395（Windows 11）上手动验证可用
- 启动器的「服务已在运行 → 自动登录网页」流程已测试通过
- 从零开始的完整流程（关闭 QQ → 启动 → 登录）还在验证中，遇到问题请附上 `launcher.log` 提 issue

### 系统要求
- Windows 10 / 11（64 位）
- 已安装新版 QQ（QQNT），没有的话程序会引导你去下载

### 文件
| 文件 | 说明 |
| --- | --- |
| `QCE-Launcher-v6.4.3.exe` | 一键启动器（内置完整运行包） |
| `QCE-Launcher-v6.4.3-source.zip` | 启动器源码和构建脚本（GPL-3.0） |

导出功能来自 [shuakami/qq-chat-exporter](https://github.com/shuakami/qq-chat-exporter)，底层框架来自 [NapCatQQ](https://github.com/NapNeko/NapCatQQ)，均为 GPL-3.0。本启动器同样以 GPL-3.0 发布。

SHA-256 (`QCE-Launcher-v6.4.3.exe`): `00377667a51c32ab19b1861fbe6ddc1923e6c8079725378e062cd6280045177d`

🤖 Generated with [Claude Code](https://claude.com/claude-code)
