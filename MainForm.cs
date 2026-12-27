using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MySQLDeployUI
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public class MainForm : Form
    {
        // ===== 常量 =====
        const string MysqlVersion     = "8.0.43";
        const string ServiceName      = "MySQL80";
        const string NewPassword      = "123456";
        const string ServerDir        = @"C:\Program Files\MySQL\MySQL Server 8.0";
        const string DataDir          = @"C:\ProgramData\MySQL\MySQL Server 8.0";
        const string InstallerConsole = @"C:\Program Files (x86)\MySQL\MySQL Installer for Windows\MySQLInstallerConsole.exe";

        // ===== 路径 =====
        readonly string _baseDir, _logPath, _packages, _workRoot, _workTemp;
        readonly string _serverBin, _mysql;

        // ===== 控件 =====
        Button _btnMysql, _btnDetect, _btnCleanMysql;
        TextBox _txtLog;
        GroupBox _grpMysqlInfo;
        Label _lblMysqlStatus, _lblMysqlPath, _lblMysqlPwd;
        StatusStrip _status;
        ToolStripStatusLabel _lblStatus;
        bool _busy;

        public MainForm()
        {
            _baseDir   = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            _logPath   = Path.Combine(_baseDir, "deploy.log");
            _packages  = Path.Combine(_baseDir, "packages");
            _workRoot  = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "MySQLDeploy");
            _workTemp  = Path.Combine(_workRoot, "temp");
            _serverBin = Path.Combine(ServerDir, "bin");
            _mysql     = Path.Combine(_serverBin, "mysql.exe");

            BuildUi();
            Load += (s, e) => RefreshMysqlInfo();
        }

        // ================= 界面 =================
        void BuildUi()
        {
            Text = "MySQL 一键部署工具";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(860, 660);
            MinimumSize = new Size(800, 600);
            Font = new Font("Microsoft YaHei UI", 9F);

            var panelTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 100,
                Padding = new Padding(10, 8, 10, 8),
                BackColor = SystemColors.Control,
                WrapContents = true
            };

            _btnMysql      = MakeButton("① 一键部署 MySQL", 160);
            _btnDetect     = MakeButton("② 检测环境", 120);
            _btnCleanMysql = MakeButton("③ 清理 MySQL", 130);

            _btnMysql.Click      += async (s, e) => await RunTaskAsync("部署 MySQL", DeployMysqlAsync);
            _btnDetect.Click     += async (s, e) => await RunTaskAsync("检测环境", DetectEnvAsync);
            _btnCleanMysql.Click += async (s, e) => { if (Confirm("确定要清理 MySQL？\n将删除服务、安装目录、数据目录、注册表和 PATH 条目。")) await RunTaskAsync("清理 MySQL", CleanMysqlAsync); };

            panelTop.Controls.AddRange(new Control[] {
                _btnMysql, _btnDetect, _btnCleanMysql
            });

            _grpMysqlInfo = new GroupBox
            {
                Text = "MySQL 部署结果",
                Dock = DockStyle.Top,
                Height = 96,
                Padding = new Padding(10)
            };
            _lblMysqlStatus = new Label { Location = new Point(14, 26), AutoSize = true, Text = "状态：未部署" };
            _lblMysqlPath   = new Label { Location = new Point(14, 48), AutoSize = true, Text = "安装路径：—" };
            _lblMysqlPwd    = new Label { Location = new Point(14, 70), AutoSize = true, Text = "root 密码：—（认证插件 mysql_native_password）" };
            _grpMysqlInfo.Controls.AddRange(new Control[] { _lblMysqlStatus, _lblMysqlPath, _lblMysqlPwd });

            _txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(24, 24, 24),
                ForeColor = Color.Gainsboro,
                Font = new Font("Consolas", 9.5F),
                WordWrap = false
            };
            var panelLog = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };
            panelLog.Controls.Add(_txtLog);

            _status = new StatusStrip();
            _lblStatus = new ToolStripStatusLabel { Text = "就绪" };
            _status.Items.Add(_lblStatus);

            Controls.Add(panelLog);
            Controls.Add(_grpMysqlInfo);
            Controls.Add(panelTop);
            Controls.Add(_status);
        }

        Button MakeButton(string text, int width)
        {
            return new Button
            {
                Text = text,
                Width = width,
                Height = 36,
                FlatStyle = FlatStyle.Standard,
                Margin = new Padding(6, 2, 6, 2),
                Cursor = Cursors.Hand
            };
        }

        bool Confirm(string message)
        {
            return MessageBox.Show(this, message, "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        // ================= 任务封装 =================
        async Task RunTaskAsync(string title, Func<Task> action)
        {
            if (_busy) { Log("当前有任务正在执行，请稍候。"); return; }
            if (!EnsureAdmin()) return;

            _busy = true;
            SetButtonsEnabled(false);
            _lblStatus.Text = title + "...";
            Log("========== " + title + " 开始 ==========");
            try
            {
                await action();
                Log("========== " + title + " 完成 ==========");
                _lblStatus.Text = title + " 完成";
            }
            catch (Exception ex)
            {
                Log("失败：" + ex.Message);
                _lblStatus.Text = title + " 失败";
                MessageBox.Show(this, ex.Message, title + " 失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetButtonsEnabled(true);
                _busy = false;
            }
        }

        void SetButtonsEnabled(bool enabled)
        {
            foreach (var b in new[] { _btnMysql, _btnDetect, _btnCleanMysql })
                b.Enabled = enabled;
        }

        bool EnsureAdmin()
        {
            var p = new WindowsPrincipal(WindowsIdentity.GetCurrent());
            if (p.IsInRole(WindowsBuiltInRole.Administrator)) return true;
            MessageBox.Show(this, "请以管理员身份运行本程序。", "权限不足", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }

        // ================= 日志 =================
        void Log(string msg)
        {
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine;
            try { File.AppendAllText(_logPath, line, new UTF8Encoding(true)); } catch { }
            if (InvokeRequired) BeginInvoke(new Action(() => AppendUi(line)));
            else AppendUi(line);
        }

        void AppendUi(string text)
        {
            _txtLog.AppendText(text);
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        void SetStatusLabel(string status, string path, string pwd)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetStatusLabel(status, path, pwd)));
                return;
            }
            _lblMysqlStatus.Text = "状态：" + status;
            _lblMysqlPath.Text   = "安装路径：" + path;
            _lblMysqlPwd.Text    = "root 密码：" + pwd + "（认证插件 mysql_native_password）";
        }

        void RefreshMysqlInfo()
        {
            bool installed = File.Exists(_mysql);
            var svc = FindService(ServiceName);
            string status = installed
                ? (svc != null ? "已安装，服务 " + svc.Status : "已安装，服务未创建")
                : "未部署";
            SetStatusLabel(status,
                installed ? ServerDir : "—",
                installed ? NewPassword : "—");
        }

        // ================= ② 检测环境 =================
        Task DetectEnvAsync()
        {
            return Task.Run(() =>
            {
                Log("--- MySQL 检测 ---");
                Log(File.Exists(_mysql) ? "  mysql.exe：存在 (" + _mysql + ")" : "  mysql.exe：不存在");
                Log(Directory.Exists(ServerDir) ? "  安装目录：存在 (" + ServerDir + ")" : "  安装目录：不存在");
                Log(Directory.Exists(DataDir) ? "  数据目录：存在 (" + DataDir + ")" : "  数据目录：不存在");
                Log(File.Exists(InstallerConsole) ? "  MySQL Installer：已安装" : "  MySQL Installer：未安装");

                var svc = FindService(ServiceName);
                Log(svc != null ? "  服务 " + ServiceName + "：存在，状态 " + svc.Status : "  服务 " + ServiceName + "：不存在");

                Log("  注册表卸载项：");
                string[] mysqlRegs = {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MySQL Server 8.0",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\MySQL Server 8.0",
                    @"SOFTWARE\MySQL AB",
                    @"SOFTWARE\WOW6432Node\MySQL AB"
                };
                foreach (var r in mysqlRegs)
                    Log("    " + r + "：" + (RegistryKeyExists(Registry.LocalMachine, r) ? "存在" : "不存在"));

                var machinePath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
                Log("  PATH 包含 MySQL bin：" + (machinePath.IndexOf(_serverBin, StringComparison.OrdinalIgnoreCase) >= 0 ? "是" : "否"));
            });
        }

        // ================= ③ 清理 MySQL =================
        Task CleanMysqlAsync()
        {
            return Task.Run(() =>
            {
                var svc = FindService(ServiceName);
                if (svc != null)
                {
                    try
                    {
                        if (svc.Status != ServiceControllerStatus.Stopped)
                        {
                            svc.Stop();
                            svc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30));
                        }
                    }
                    catch (Exception ex) { Log("停止服务失败：" + ex.Message); }
                    try
                    {
                        RunProcessSync("sc.exe", "delete " + ServiceName);
                        Log("已删除服务 " + ServiceName);
                    }
                    catch (Exception ex) { Log("删除服务失败：" + ex.Message); }
                }
                else Log("服务 " + ServiceName + " 不存在，跳过");

                foreach (var p in Process.GetProcessesByName("mysqld"))
                    try { p.Kill(); } catch { }
                System.Threading.Thread.Sleep(1000);

                TryDeleteDir(ServerDir, "安装目录");
                TryDeleteDir(DataDir, "数据目录");

                string[] regs = {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\MySQL Server 8.0",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\MySQL Server 8.0",
                    @"SOFTWARE\MySQL AB",
                    @"SOFTWARE\WOW6432Node\MySQL AB"
                };
                foreach (var r in regs) TryDeleteReg(Registry.LocalMachine, r);

                var machinePath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
                var parts = machinePath.Split(';').Where(s => !string.IsNullOrEmpty(s)
                    && !s.Equals(_serverBin, StringComparison.OrdinalIgnoreCase)).ToList();
                if (parts.Count != machinePath.Split(';').Length)
                {
                    Environment.SetEnvironmentVariable("Path", string.Join(";", parts), EnvironmentVariableTarget.Machine);
                    Log("已从系统 PATH 移除 MySQL bin");
                }

                SetStatusLabel("已清理", "—", "—");
            });
        }

        // MySQLInstallerConsole parses Environment.CommandLine itself and does not
        // strip double quotes around an argument. The config contains no whitespace,
        // so it must be passed unquoted; --silent is the current option spelling.
        internal static string BuildMysqlInstallArguments(string version, string password, string serviceName)
        {
            string cfg = "server;" + version + ";x64:*:type=main;port=3306;password=" + password
                       + ";windows_service_name=" + serviceName;
            if (cfg.IndexOfAny(new[] { ' ', '\t', '\r', '\n', '"' }) >= 0)
                throw new ArgumentException("MySQL Installer 配置块不能包含空白或双引号。", "cfg");
            return "community install " + cfg + " --silent";
        }

        // ================= ① 部署 MySQL =================
        async Task DeployMysqlAsync()
        {
            Directory.CreateDirectory(_workTemp);
            Environment.SetEnvironmentVariable("TEMP", _workTemp);
            Environment.SetEnvironmentVariable("TMP",  _workTemp);

            if (!File.Exists(InstallerConsole))
            {
                string msi = Directory.Exists(_packages)
                    ? (Directory.GetFiles(_packages, "mysql-installer-community-8.0.43.0.msi").FirstOrDefault()
                       ?? Directory.GetFiles(_packages, "*.msi").FirstOrDefault())
                    : null;
                if (msi == null) throw new Exception("未找到 MySQL 安装 MSI。请按 README 将官方安装包放入 packages 文件夹后重新构建。");
                string asciiMsi = Path.Combine(_workRoot, "mysql-installer-community-8.0.43.0.msi");
                File.Copy(msi, asciiMsi, true);
                string msiLog = Path.Combine(_workRoot, "mysql-installer-msi.log");
                Log("安装 MySQL Installer，请稍候...");
                int c = await RunProcessAsync("msiexec.exe", "/i \"" + asciiMsi + "\" /qn /norestart /L*v \"" + msiLog + "\"");
                if (c != 0 && c != 3010) throw new Exception("MySQL Installer MSI 安装失败，退出码 " + c);
                await Task.Delay(2000);
                if (!File.Exists(InstallerConsole)) throw new Exception("未找到 MySQLInstallerConsole.exe");
            }
            else Log("MySQL Installer 已存在，跳过");

            if (!File.Exists(_mysql))
            {
                bool vcInstalled = false;
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64"))
                        if (k != null && Convert.ToInt32(k.GetValue("Installed", 0)) == 1) vcInstalled = true;
                }
                catch { }
                string vcRedist = Path.Combine(_packages, "vc_redist.x64.exe");
                if (!vcInstalled && File.Exists(vcRedist))
                {
                    Log("安装 VC++ 2015-2022 x64 运行库...");
                    string asciiVc = Path.Combine(_workRoot, "vc_redist.x64.exe");
                    File.Copy(vcRedist, asciiVc, true);
                    int vc = await RunProcessAsync(asciiVc, "/install /quiet /norestart");
                    if (vc != 0 && vc != 3010) throw new Exception("VC++ 运行库安装失败，退出码 " + vc);
                }

                Log("开始安装 MySQL Server " + MysqlVersion + "，通常需要几分钟...");
                string serverLog = Path.Combine(_workRoot, "mysql-server-install.log");
                var (code, output) = await RunProcessCaptureAsync(
                    InstallerConsole, BuildMysqlInstallArguments(MysqlVersion, NewPassword, ServiceName));
                try { File.WriteAllText(serverLog, output, new UTF8Encoding(true)); } catch { }
                Log("MySQL Installer 返回码：" + code + "，日志：" + serverLog);
                if (code != 0)
                {
                    foreach (var l in output.Split('\n').Where(x => !string.IsNullOrWhiteSpace(x)).Reverse().Take(20).Reverse())
                        Log("  " + l.TrimEnd());
                }
                await Task.Delay(3000);
                if (!File.Exists(_mysql)) throw new Exception("MySQL Server 未安装成功（返回码 " + code + "）");
            }
            else Log("MySQL Server 已安装，跳过");

            var svc = FindService(ServiceName);
            if (svc == null) throw new Exception("未找到服务 " + ServiceName);
            if (svc.Status != ServiceControllerStatus.Running)
            {
                try
                {
                    svc.Start();
                    svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                }
                catch
                {
                    Log("NetworkService 启动失败，切换 LocalSystem 重试...");
                    await RunProcessAsync("sc.exe", "config " + ServiceName + " obj= LocalSystem");
                    await Task.Delay(1000);
                    svc.Refresh();
                    svc.Start();
                    svc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(30));
                }
                await Task.Delay(3000);
                svc.Refresh();
            }
            if (svc.Status != ServiceControllerStatus.Running) throw new Exception("MySQL80 服务未运行");
            Log("MySQL80 服务状态：" + svc.Status);

            string current = null;
            if (InvokeMySql("", "SELECT 1") == 0) current = "";
            else if (InvokeMySql(NewPassword, "SELECT 1") == 0) current = NewPassword;
            else
            {
                var envPwd = Environment.GetEnvironmentVariable("MYSQL_ROOT_PASSWORD");
                if (!string.IsNullOrEmpty(envPwd) && InvokeMySql(envPwd, "SELECT 1") == 0) current = envPwd;
                else throw new Exception("当前 root 密码未知，无法自动配置。可先手动修改或设置环境变量 MYSQL_ROOT_PASSWORD。");
            }
            string alter = "ALTER USER 'root'@'localhost' IDENTIFIED WITH mysql_native_password BY '" + NewPassword + "'; FLUSH PRIVILEGES;";
            if (InvokeMySql(current, alter) != 0) throw new Exception("修改 root 密码/认证插件失败");
            if (InvokeMySql(NewPassword, "SELECT user,host,plugin FROM mysql.user WHERE user='root';") != 0)
                throw new Exception("使用新密码登录失败");
            Log("root@localhost 已设置为 mysql_native_password，密码 " + NewPassword);

            var machinePath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
            var parts = machinePath.Split(';').Where(s => !string.IsNullOrEmpty(s)).ToList();
            if (!parts.Any(p => p.Equals(_serverBin, StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add(_serverBin);
                Environment.SetEnvironmentVariable("Path", string.Join(";", parts), EnvironmentVariableTarget.Machine);
                Log("已加入系统 PATH：" + _serverBin);
            }
            else Log("系统 PATH 已包含 MySQL bin");

            SetStatusLabel("部署完成，服务运行中", ServerDir, NewPassword);
            Log("部署完成 → 安装路径：" + ServerDir + "，root 密码：" + NewPassword);
        }

        // ================= 辅助 =================
        bool RegistryKeyExists(RegistryKey root, string subPath)
        {
            try { using (var k = root.OpenSubKey(subPath)) return k != null; }
            catch { return false; }
        }

        void TryDeleteReg(RegistryKey root, string subPath)
        {
            try
            {
                using (var k = root.OpenSubKey(subPath, true))
                {
                    if (k != null) { root.DeleteSubKeyTree(subPath, false); Log("已删除注册表：" + subPath); }
                }
            }
            catch (Exception ex) { Log("删除注册表失败 " + subPath + "：" + ex.Message); }
        }

        void TryDeleteDir(string path, string label)
        {
            if (!Directory.Exists(path)) { Log(label + " 不存在，跳过：" + path); return; }
            try
            {
                Directory.Delete(path, true);
                Log("已删除" + label + "：" + path);
            }
            catch (Exception ex) { Log("删除" + label + "失败 " + path + "：" + ex.Message); }
        }

        int RunProcessSync(string file, string args)
        {
            var psi = new ProcessStartInfo { FileName = file, Arguments = args, UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
        }

        Task<int> RunProcessAsync(string file, string args)
        {
            return Task.Run(() =>
            {
                var psi = new ProcessStartInfo { FileName = file, Arguments = args, UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; }
            });
        }

        Task<(int code, string output)> RunProcessCaptureAsync(string file, string args)
        {
            return Task.Run(() =>
            {
                var sb = new StringBuilder();
                var psi = new ProcessStartInfo
                {
                    FileName = file, Arguments = args,
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                    p.ErrorDataReceived  += (s, e) => { if (e.Data != null) sb.AppendLine(e.Data); };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    p.WaitForExit();
                    return (p.ExitCode, sb.ToString());
                }
            });
        }

        int InvokeMySql(string password, string sql)
        {
            var psi = new ProcessStartInfo
            {
                FileName = _mysql,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            string exec = "--execute=\"" + sql.Replace("\"", "\\\"") + "\"";
            if (string.IsNullOrEmpty(password))
                psi.Arguments = "--user=root --host=127.0.0.1 --port=3306 --protocol=TCP --connect-timeout=5 --default-character-set=utf8mb4 --skip-password " + exec;
            else
            {
                psi.Arguments = "--user=root --host=127.0.0.1 --port=3306 --protocol=TCP --connect-timeout=5 --default-character-set=utf8mb4 " + exec;
                psi.EnvironmentVariables["MYSQL_PWD"] = password;
            }
            using (var p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        ServiceController FindService(string name)
        {
            try { return ServiceController.GetServices().FirstOrDefault(s => s.ServiceName.Equals(name, StringComparison.OrdinalIgnoreCase)); }
            catch { return null; }
        }
    }
}
