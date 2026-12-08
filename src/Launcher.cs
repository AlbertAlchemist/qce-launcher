// QCE 一键启动器
// 把 QQ Chat Exporter (Framework 模式) 打包成一个双击即用的 exe：
//   1. 首次运行时把内置的运行包解压到 %LOCALAPPDATA%\QCE-Launcher
//   2. 自动查找本机 QQNT
//   3. 必要时关闭正在运行的 QQ，用 NapCat Framework 注入方式重新启动 QQ
//   4. 等待用户在 QQ 里登录、QCE 服务启动
//   5. 自动读取访问令牌，用一键登录链接打开浏览器
//
// 上游项目: https://github.com/shuakami/qq-chat-exporter (GPL-3.0)
// 编译: 见 build.ps1（使用 .NET Framework 4.x 自带的 csc.exe，C# 5 语法）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("QCE 一键启动")]
[assembly: AssemblyProduct("QQ Chat Exporter Launcher")]
[assembly: AssemblyDescription("一键启动 QQ Chat Exporter")]
[assembly: AssemblyVersion("6.4.3.0")]
[assembly: AssemblyFileVersion("6.4.3.0")]

namespace QceLauncher
{
    static class Config
    {
        public const string QceVersion = "6.4.3";
        public const int QcePort = 40653;
        public const string RuntimeResource = "runtime.zip";

        public static string AppDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QCE-Launcher");
            }
        }

        public static string RuntimeDir
        {
            get { return Path.Combine(AppDir, "runtime-" + QceVersion); }
        }

        public static string QqPathFile
        {
            get { return Path.Combine(AppDir, "qq_path.txt"); }
        }

        public static string LogFile
        {
            get { return Path.Combine(AppDir, "launcher.log"); }
        }

        public static string SecurityFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".qq-chat-exporter", "security.json");
            }
        }
    }

    static class Log
    {
        static readonly object Gate = new object();

        public static void Write(string msg)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Config.AppDir);
                    File.AppendAllText(Config.LogFile,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    enum StepState { Pending, Running, Done, Failed }

    class MainForm : Form
    {
        static readonly string[] StepNames = new string[]
        {
            "准备运行环境",
            "找到电脑上的 QQ",
            "启动 QQ（带导出插件）",
            "等待你在 QQ 里登录",
            "打开导出页面"
        };

        readonly Label[] stepIcons = new Label[StepNames.Length];
        readonly Label[] stepLabels = new Label[StepNames.Length];
        readonly Label hintLabel;
        readonly Button openButton;
        readonly Button copyButton;
        readonly Button stopButton;
        readonly LinkLabel logLink;

        string accessToken;
        volatile int currentStep;

        public MainForm()
        {
            Text = "QQ 聊天记录导出 · 一键启动  v" + Config.QceVersion;
            Font = new Font("Microsoft YaHei UI", 10F);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(520, 430);
            BackColor = Color.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var title = new Label();
            title.Text = "QQ 聊天记录导出";
            title.Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(24, 18);
            Controls.Add(title);

            var subtitle = new Label();
            subtitle.Text = "所有数据只保存在你自己的电脑上，不会上传。";
            subtitle.ForeColor = Color.DimGray;
            subtitle.AutoSize = true;
            subtitle.Location = new Point(26, 56);
            Controls.Add(subtitle);

            for (int i = 0; i < StepNames.Length; i++)
            {
                var icon = new Label();
                icon.AutoSize = false;
                icon.Size = new Size(28, 26);
                icon.Location = new Point(28, 94 + i * 32);
                icon.Font = new Font("Segoe UI Symbol", 11F);
                icon.TextAlign = ContentAlignment.MiddleCenter;
                Controls.Add(icon);
                stepIcons[i] = icon;

                var lbl = new Label();
                lbl.AutoSize = true;
                lbl.Location = new Point(60, 96 + i * 32);
                lbl.Text = StepNames[i];
                Controls.Add(lbl);
                stepLabels[i] = lbl;

                SetStep(i, StepState.Pending);
            }

            hintLabel = new Label();
            hintLabel.AutoSize = false;
            hintLabel.Location = new Point(26, 262);
            hintLabel.Size = new Size(470, 72);
            hintLabel.ForeColor = Color.FromArgb(30, 90, 200);
            hintLabel.Text = "正在准备……";
            Controls.Add(hintLabel);

            openButton = new Button();
            openButton.Text = "打开导出页面";
            openButton.Size = new Size(150, 38);
            openButton.Location = new Point(26, 342);
            openButton.Enabled = false;
            openButton.Click += delegate { OpenBrowser(); };
            Controls.Add(openButton);

            copyButton = new Button();
            copyButton.Text = "复制访问令牌";
            copyButton.Size = new Size(150, 38);
            copyButton.Location = new Point(186, 342);
            copyButton.Enabled = false;
            copyButton.Click += delegate
            {
                if (!string.IsNullOrEmpty(accessToken))
                {
                    try
                    {
                        Clipboard.SetText(accessToken);
                        MessageBox.Show(this, "访问令牌已复制，到网页里粘贴即可。", "已复制", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "复制失败：" + ex.Message, "出错了", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            Controls.Add(copyButton);

            stopButton = new Button();
            stopButton.Text = "退出 QQ 并停止";
            stopButton.Size = new Size(150, 38);
            stopButton.Location = new Point(346, 342);
            stopButton.Click += delegate { StopAll(); };
            Controls.Add(stopButton);

            var footer = new Label();
            footer.Text = "关掉这个窗口不会停止导出服务；退出 QQ 后服务才会停止。";
            footer.ForeColor = Color.Gray;
            footer.Font = new Font("Microsoft YaHei UI", 8.5F);
            footer.AutoSize = true;
            footer.Location = new Point(26, 396);
            Controls.Add(footer);

            logLink = new LinkLabel();
            logLink.Text = "查看日志";
            logLink.Font = new Font("Microsoft YaHei UI", 8.5F);
            logLink.AutoSize = true;
            logLink.Location = new Point(440, 396);
            logLink.LinkClicked += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Config.AppDir + "\""); } catch { }
            };
            Controls.Add(logLink);

            Shown += delegate
            {
                var t = new Thread(Run);
                t.IsBackground = true;
                t.Start();
            };
        }

        // ---------- UI helpers (thread-safe) ----------

        void Ui(Action a)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(a); } catch { }
            }
            else a();
        }

        void SetStep(int i, StepState s)
        {
            if (s == StepState.Running) currentStep = i;
            Ui(delegate
            {
                var icon = stepIcons[i];
                var lbl = stepLabels[i];
                switch (s)
                {
                    case StepState.Pending:
                        icon.Text = "○"; icon.ForeColor = Color.Silver; lbl.ForeColor = Color.Gray; lbl.Font = Font; break;
                    case StepState.Running:
                        icon.Text = "▶"; icon.ForeColor = Color.FromArgb(30, 90, 200); lbl.ForeColor = Color.Black; lbl.Font = new Font(Font, FontStyle.Bold); break;
                    case StepState.Done:
                        icon.Text = "✔"; icon.ForeColor = Color.SeaGreen; lbl.ForeColor = Color.Black; lbl.Font = Font; break;
                    case StepState.Failed:
                        icon.Text = "✖"; icon.ForeColor = Color.Firebrick; lbl.ForeColor = Color.Firebrick; lbl.Font = new Font(Font, FontStyle.Bold); break;
                }
            });
        }

        void Hint(string text)
        {
            Log.Write("[hint] " + text.Replace("\n", " "));
            Ui(delegate { hintLabel.ForeColor = Color.FromArgb(30, 90, 200); hintLabel.Text = text; });
        }

        void Fail(int step, string text)
        {
            Log.Write("[fail] step " + step + ": " + text.Replace("\n", " "));
            SetStep(step, StepState.Failed);
            Ui(delegate { hintLabel.ForeColor = Color.Firebrick; hintLabel.Text = text; });
        }

        T AskOnUi<T>(Func<T> f)
        {
            if (!InvokeRequired) return f();
            return (T)Invoke(f);
        }

        // ---------- Main flow (worker thread) ----------

        void Run()
        {
            Log.Write("==== launcher start, v" + Config.QceVersion + " ====");
            try
            {
                // 已经在运行就直接打开
                if (IsQceUp())
                {
                    for (int i = 0; i < 4; i++) SetStep(i, StepState.Done);
                    Hint("导出服务已经在运行了，正在打开页面……");
                    FinishAndOpen();
                    return;
                }

                // 1. 运行环境
                SetStep(0, StepState.Running);
                Hint("第一次运行需要解压文件，大约十几秒，请稍等……");
                EnsureRuntime();
                SetStep(0, StepState.Done);

                // 2. 找 QQ
                SetStep(1, StepState.Running);
                Hint("正在查找电脑上的 QQ……");
                string qq = FindQq();
                if (qq == null)
                {
                    qq = AskOnUi<string>(AskForQq);
                    if (qq == null)
                    {
                        Fail(1, "没有找到 QQ。请先到 https://im.qq.com 下载安装最新版 QQ，然后重新打开本程序。");
                        return;
                    }
                }
                Log.Write("QQ path: " + qq);
                SaveQqPath(qq);
                SetStep(1, StepState.Done);

                // 3. 关闭已运行的 QQ 并带插件启动
                SetStep(2, StepState.Running);
                if (QqRunning())
                {
                    Hint("检测到 QQ 正在运行，需要先把它关掉再重新打开。");
                    bool ok = AskOnUi<bool>(delegate
                    {
                        return MessageBox.Show(this,
                            "需要先关闭正在运行的 QQ，然后自动重新打开（带上导出插件）。\n\n" +
                            "关闭后请在新弹出的 QQ 窗口里重新登录。\n\n现在关闭 QQ 吗？",
                            "需要重启 QQ", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
                    });
                    if (!ok)
                    {
                        Fail(2, "已取消。需要导出时，重新打开本程序即可。");
                        return;
                    }
                    Hint("正在关闭 QQ……");
                    KillQq();
                    if (QqRunning())
                    {
                        Fail(2, "QQ 没能完全关闭。请右键任务栏右下角的 QQ 图标选择“退出”，然后重新打开本程序。");
                        return;
                    }
                }
                Hint("正在启动 QQ……");
                LaunchQq(qq);
                SetStep(2, StepState.Done);

                // 4. 等待登录
                SetStep(3, StepState.Running);
                Hint("请在弹出的 QQ 窗口里登录（扫码或快捷登录都可以）。\n登录成功后会自动打开导出页面。");
                if (!WaitForQce())
                {
                    return; // WaitForQce 已经报错
                }
                SetStep(3, StepState.Done);

                FinishAndOpen();
            }
            catch (Exception ex)
            {
                Log.Write("[exception] " + ex);
                Fail(currentStep, "出错了：" + ex.Message + "\n点右下角“查看日志”可以看到详细信息。");
            }
        }

        void FinishAndOpen()
        {
            SetStep(4, StepState.Running);
            Hint("正在读取访问令牌……");
            accessToken = ReadToken();
            if (string.IsNullOrEmpty(accessToken))
            {
                Fail(4, "服务已启动，但没读到访问令牌。可以手动打开 http://localhost:" + Config.QcePort + "/qce ，\n令牌在 " + Config.SecurityFile + " 的 accessToken 里。");
                Ui(delegate { openButton.Enabled = true; });
                return;
            }
            OpenBrowser();
            SetStep(4, StepState.Done);
            Ui(delegate
            {
                openButton.Enabled = true;
                copyButton.Enabled = true;
                hintLabel.ForeColor = Color.SeaGreen;
                hintLabel.Text = "一切就绪！已在浏览器中打开导出页面并自动登录。\n如果浏览器没有自动打开，点下面的“打开导出页面”。";
            });
            Log.Write("ready");
        }

        // ---------- Runtime extraction ----------

        void EnsureRuntime()
        {
            string dir = Config.RuntimeDir;
            string marker = Path.Combine(dir, ".extracted");
            if (File.Exists(marker) && File.Exists(Path.Combine(dir, "napimain.exe")))
            {
                Log.Write("runtime already extracted: " + dir);
                return;
            }

            Directory.CreateDirectory(Config.AppDir);
            string tmp = dir + ".tmp";
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);

            string zipPath = Path.Combine(Config.AppDir, "runtime-" + Config.QceVersion + ".zip");
            using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream(Config.RuntimeResource))
            {
                if (res == null) throw new Exception("程序文件不完整（缺少内置运行包），请重新下载。");
                using (FileStream fs = File.Create(zipPath))
                {
                    res.CopyTo(fs);
                }
            }
            ZipFile.ExtractToDirectory(zipPath, tmp);
            File.Delete(zipPath);
            File.WriteAllText(Path.Combine(tmp, ".extracted"), DateTime.Now.ToString("o"));
            Directory.Move(tmp, dir);
            Log.Write("runtime extracted to " + dir);
        }

        // ---------- Finding QQ ----------

        static bool IsValidQq(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            p = p.Trim().Trim('"');
            if (!File.Exists(p)) return false;
            if (!Path.GetFileName(p).Equals("QQ.exe", StringComparison.OrdinalIgnoreCase)) return false;
            // 旧版 QQ (非 QQNT) 的路径形如 ...\Bin\QQ.exe，不支持
            if (p.IndexOf("\\Bin\\QQ.exe", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            return true;
        }

        static string FindQq()
        {
            var candidates = new List<string>();

            try
            {
                if (File.Exists(Config.QqPathFile)) candidates.Add(File.ReadAllText(Config.QqPathFile).Trim());
            }
            catch { }

            string[] uninstallKeys = new string[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\QQ",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\QQ"
            };
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.CurrentUser };
            foreach (RegistryKey root in roots)
            {
                foreach (string k in uninstallKeys)
                {
                    try
                    {
                        using (RegistryKey key = root.OpenSubKey(k))
                        {
                            if (key == null) continue;
                            string icon = key.GetValue("DisplayIcon") as string;
                            if (!string.IsNullOrEmpty(icon))
                            {
                                int comma = icon.LastIndexOf(',');
                                if (comma > 0) icon = icon.Substring(0, comma);
                                candidates.Add(icon.Trim('"'));
                            }
                            string un = key.GetValue("UninstallString") as string;
                            if (!string.IsNullOrEmpty(un))
                            {
                                string d = Path.GetDirectoryName(un.Trim('"'));
                                if (d != null) candidates.Add(Path.Combine(d, "QQ.exe"));
                            }
                            string loc = key.GetValue("InstallLocation") as string;
                            if (!string.IsNullOrEmpty(loc)) candidates.Add(Path.Combine(loc.Trim('"'), "QQ.exe"));
                        }
                    }
                    catch { }
                }
                try
                {
                    using (RegistryKey key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\QQ.exe"))
                    {
                        if (key != null)
                        {
                            string v = key.GetValue("") as string;
                            if (!string.IsNullOrEmpty(v)) candidates.Add(v.Trim('"'));
                        }
                    }
                }
                catch { }
            }

            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pfx86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            candidates.Add(Path.Combine(pf, @"Tencent\QQNT\QQ.exe"));
            if (!string.IsNullOrEmpty(pfx86)) candidates.Add(Path.Combine(pfx86, @"Tencent\QQNT\QQ.exe"));
            candidates.Add(Path.Combine(local, @"Programs\Tencent\QQNT\QQ.exe"));
            foreach (string drive in new string[] { "C", "D", "E", "F" })
            {
                candidates.Add(drive + @":\Program Files\Tencent\QQNT\QQ.exe");
                candidates.Add(drive + @":\Tencent\QQNT\QQ.exe");
                candidates.Add(drive + @":\QQNT\QQ.exe");
            }

            foreach (string c in candidates)
            {
                if (IsValidQq(c)) return c.Trim().Trim('"');
            }
            return null;
        }

        string AskForQq()
        {
            while (true)
            {
                var r = MessageBox.Show(this,
                    "没有在电脑上找到 QQ（需要新版 QQ，也叫 QQNT）。\n\n" +
                    "· 点“是”：打开 QQ 官网下载安装\n" +
                    "· 点“否”：我已经装了，手动选择 QQ.exe\n" +
                    "· 点“取消”：退出",
                    "找不到 QQ", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Warning);
                if (r == DialogResult.Yes)
                {
                    try { Process.Start("https://im.qq.com/pcqq/index.shtml"); } catch { }
                    return null;
                }
                if (r != DialogResult.No) return null;

                using (var dlg = new OpenFileDialog())
                {
                    dlg.Title = "请选择 QQ.exe";
                    dlg.Filter = "QQ 主程序 (QQ.exe)|QQ.exe|所有程序 (*.exe)|*.exe";
                    dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        if (IsValidQq(dlg.FileName)) return dlg.FileName;
                        MessageBox.Show(this, "选择的不是新版 QQ（QQNT）的 QQ.exe。\n新版 QQ 一般在 C:\\Program Files\\Tencent\\QQNT\\QQ.exe。",
                            "选择有误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        static void SaveQqPath(string qq)
        {
            try
            {
                Directory.CreateDirectory(Config.AppDir);
                File.WriteAllText(Config.QqPathFile, qq);
            }
            catch { }
        }

        // ---------- QQ process control ----------

        static bool QqRunning()
        {
            return Process.GetProcessesByName("QQ").Length > 0;
        }

        static void KillQq()
        {
            foreach (string name in new string[] { "QQ", "QQEX" })
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try { p.Kill(); } catch (Exception ex) { Log.Write("kill " + name + " " + p.Id + " failed: " + ex.Message); }
                }
            }
            for (int i = 0; i < 40 && QqRunning(); i++) Thread.Sleep(250);
            Thread.Sleep(1000); // 给 QQ 释放单实例锁一点时间
        }

        static void LaunchQq(string qq)
        {
            string rt = Config.RuntimeDir;
            string launcher = Path.Combine(rt, "napimain.exe");
            string dll = Path.Combine(rt, "napiloader.dll");
            string main = Path.Combine(rt, "nativeLoader.cjs").Replace('\\', '/');
            string logDir = Path.Combine(rt, "logs");
            Directory.CreateDirectory(logDir);

            var psi = new ProcessStartInfo(launcher, "\"" + qq + "\" \"" + dll + "\" \"" + main + "\"");
            psi.WorkingDirectory = rt;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.EnvironmentVariables["NAPCAT_INJECT_PATH"] = dll;
            psi.EnvironmentVariables["NAPCAT_LAUNCHER_PATH"] = launcher;
            psi.EnvironmentVariables["NAPCAT_MAIN_PATH"] = main;
            psi.EnvironmentVariables["QCE_LOG_DIR"] = logDir;
            psi.EnvironmentVariables["QCE_LOG_FILE"] = Path.Combine(logDir, "qce-runtime.log");
            Log.Write("launch: " + launcher + " " + psi.Arguments);
            Process.Start(psi);
        }

        void StopAll()
        {
            if (!QqRunning())
            {
                MessageBox.Show(this, "QQ 没有在运行，导出服务已经是停止状态。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, "这会退出 QQ，导出服务也会停止。\n正在进行的导出任务会中断。确定吗？", "退出 QQ",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            KillQq();
            Close();
        }

        // ---------- Waiting for QCE ----------

        static bool IsQceUp()
        {
            try
            {
                using (var c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", Config.QcePort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(800)) return false;
                    c.EndConnect(ar);
                }
            }
            catch { return false; }

            try
            {
                var req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + Config.QcePort + "/qce");
                req.Timeout = 3000;
                req.Proxy = null;
                using (var resp = (HttpWebResponse)req.GetResponse()) { return true; }
            }
            catch (WebException ex)
            {
                return ex.Response != null; // 有 HTTP 响应（例如 401）也算服务已启动
            }
            catch { return false; }
        }

        bool WaitForQce()
        {
            DateTime start = DateTime.Now;
            DateTime? qqGoneSince = null;
            while (true)
            {
                if (IsQceUp()) return true;

                double elapsed = (DateTime.Now - start).TotalSeconds;
                if (QqRunning())
                {
                    qqGoneSince = null;
                }
                else if (elapsed > 10)
                {
                    if (qqGoneSince == null) qqGoneSince = DateTime.Now;
                    else if ((DateTime.Now - qqGoneSince.Value).TotalSeconds > 6)
                    {
                        Fail(3, "QQ 已经退出了，导出服务没有启动。\n" +
                                "如果刚才 QQ 提示“文件已损坏”，请到 im.qq.com 更新 QQ 后再试；也可以点“查看日志”把日志发给开发者。");
                        return false;
                    }
                }

                if (elapsed > 20 * 60)
                {
                    Fail(3, "等了 20 分钟还没有登录成功。登录 QQ 后重新打开本程序即可。");
                    return false;
                }
                Thread.Sleep(1000);
            }
        }

        // ---------- Token & browser ----------

        static string ReadToken()
        {
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    if (File.Exists(Config.SecurityFile))
                    {
                        string json = File.ReadAllText(Config.SecurityFile, Encoding.UTF8);
                        var ser = new JavaScriptSerializer();
                        var d = ser.Deserialize<Dictionary<string, object>>(json);
                        object t;
                        if (d != null && d.TryGetValue("accessToken", out t) && t is string && ((string)t).Length > 0)
                            return (string)t;
                    }
                }
                catch (Exception ex) { Log.Write("read token: " + ex.Message); }
                Thread.Sleep(500);
            }
            return null;
        }

        void OpenBrowser()
        {
            string url = "http://127.0.0.1:" + Config.QcePort + "/qce";
            if (!string.IsNullOrEmpty(accessToken))
                url = "http://127.0.0.1:" + Config.QcePort + "/qce/auth?token=" + Uri.EscapeDataString(accessToken);
            try { Process.Start(url); }
            catch (Exception ex)
            {
                Log.Write("open browser failed: " + ex.Message);
                Ui(delegate
                {
                    MessageBox.Show(this, "没能自动打开浏览器。请手动在浏览器打开：\nhttp://localhost:" + Config.QcePort + "/qce\n然后点“复制访问令牌”粘贴进去。",
                        "请手动打开", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ServicePointManager.Expect100Continue = false;
            Application.Run(new MainForm());
        }
    }
}
