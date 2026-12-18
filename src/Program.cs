using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PrinterShareDoctor
{
    public static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool AllocConsole();

        [DllImport("kernel32.dll")]
        private static extern bool SetConsoleOutputCP(uint codePage);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [STAThread]
        public static int Main(string[] args)
        {
            string mode = null;
            string code = null;
            string jsonPath = null;
            string htmlPath = null;
            FixOptions options = new FixOptions();
            bool cli = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--diagnose" || a == "--fix" || a == "--repair-code" || a == "--self-test" || a == "--help" || a == "-h" || a == "--version")
                {
                    cli = true;
                    if (a == "--help" || a == "-h")
                    {
                        if (mode != null) return UsageError("一次只能指定一个命令。");
                        mode = "help";
                    }
                    else if (a == "--version")
                    {
                        if (mode != null) return UsageError("一次只能指定一个命令。");
                        mode = "version";
                    }
                    else if (a == "--self-test")
                    {
                        if (mode != null) return UsageError("一次只能指定一个命令。");
                        mode = "selftest";
                    }
                    else if (a == "--diagnose")
                    {
                        if (mode != null) return UsageError("一次只能指定一个命令。");
                        mode = "diagnose";
                    }
                    else if (a == "--fix")
                    {
                        if (mode != null) return UsageError("一次只能指定一个命令。");
                        mode = "fix";
                    }
                    else if (a == "--repair-code")
                    {
                        if (mode != null) return UsageError("一次只能指定一个命令。");
                        mode = "repair-code";
                        if (i + 1 >= args.Length) return UsageError("--repair-code 需要一个错误代码，例如 0x0000011B。");
                        code = args[++i];
                    }
                }
                else if (a == "--json" || a == "--html")
                {
                    if (i + 1 >= args.Length) return UsageError(a + " 需要一个文件路径。");
                    string path = args[++i];
                    if (a == "--json") jsonPath = path; else htmlPath = path;
                    cli = true;
                }
                else if (a == "--no-rpc-compat") { options.CompatRpc = false; cli = true; }
                else if (a == "--no-private-network") { options.SwitchToPrivate = false; cli = true; }
                else if (a == "--guest") { options.AllowGuest = true; cli = true; }
                else if (a == "--clear-queue") { options.ClearQueue = true; cli = true; }
                else if (a == "--allow-driver-install") { options.AllowDriverInstall = true; cli = true; }
                else if (a == "--no-rpc-ports") { options.AllowRpcPorts = false; cli = true; }
                else if (a == "--no-fix-default-printer") { options.FixDefaultPrinter = false; cli = true; }
                else if (a == "--legacy-compat") { options.LegacyCompat = true; cli = true; }
                else if (a == "--diagnose-only") { cli = true; }
                else
                {
                    if (a.StartsWith("--")) { cli = true; return UsageError("未知参数: " + args[i]); }
                }
            }

            if (cli)
            {
                SetupConsole();
                try
                {
                    if (mode == "help") { PrintUsage(); return 0; }
                    if (mode == "version") { Console.WriteLine(AppInfo.Name + " " + AppInfo.Version); return 0; }
                    if (mode == "selftest") return SelfTests.RunAll();
                    if (jsonPath == null && htmlPath == null && mode == null) { PrintUsage(); return 0; }
                    if (mode == "diagnose") return RunDiagnose(options, jsonPath, htmlPath);
                    if (mode == "fix") return RunFix(false, null, options, jsonPath, htmlPath);
                    if (mode == "repair-code") return RunRepairCode(code, options, jsonPath, htmlPath);
                    PrintUsage();
                    return 0;
                }
                catch (Exception ex)
                {
                    Log.Error("命令行执行失败: " + ex);
                    Console.WriteLine("执行失败: " + ex.Message);
                    return 1;
                }
            }

            // GUI mode. Request elevation once; if the user cancels UAC, continue in read-only mode.
            if (!Admin.IsAdmin() && Environment.GetEnvironmentVariable("PRINTER_SHARE_DOCTOR_NO_ELEVATE") != "1")
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = Application.ExecutablePath;
                    psi.Arguments = BuildArguments(args);
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    Process.Start(psi);
                    return 0;
                }
                catch (Exception ex)
                {
                    Log.Warn("未能启动管理员实例: " + ex.Message);
                    try
                    {
                        MessageBox.Show("未获得管理员权限，工具将以只读诊断模式打开。\n如需执行修复，请关闭后右键选择“以管理员身份运行”。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch
                    {
                    }
                }
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
                {
                    Log.Error("界面线程异常: " + e.Exception);
                    MessageBox.Show("发生未处理的错误：" + e.Exception.Message + "\n详细信息已写入日志。", AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                RepairEngine engine = new RepairEngine();
                Application.Run(new MainForm(engine));
                return 0;
            }
            catch (Exception ex)
            {
                Log.Error("程序启动失败: " + ex);
                MessageBox.Show("程序启动失败：" + ex.Message, AppInfo.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static string BuildArguments(string[] args)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string arg in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                if (arg.IndexOf(' ') >= 0 || arg.IndexOf('"') >= 0) sb.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
                else sb.Append(arg);
            }
            return sb.ToString();
        }

        private static void SetupConsole()
        {
            try
            {
                bool hasConsole = GetConsoleWindow() != IntPtr.Zero;
                if (!hasConsole)
                {
                    bool attached = AttachConsole(-1);
                    hasConsole = attached;
                    if (!attached)
                    {
                        bool redirected = false;
                        try { redirected = Console.IsOutputRedirected; } catch { }
                        if (!redirected) hasConsole = AllocConsole();
                    }
                }
                if (hasConsole) SetConsoleOutputCP(65001);
                StreamWriter writer = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                writer.AutoFlush = true;
                Console.SetOut(writer);
            }
            catch
            {
            }
        }

        private static int UsageError(string message)
        {
            SetupConsole();
            Console.WriteLine("参数错误: " + message);
            Console.WriteLine();
            PrintUsage();
            return 1;
        }

        private static void PrintUsage()
        {
            Console.WriteLine(AppInfo.Name + " " + AppInfo.Version + " - Windows 打印机共享诊断与修复工具");
            Console.WriteLine();
            Console.WriteLine("用法:");
            Console.WriteLine("  PrinterShareDoctor.exe                              打开图形界面（自动请求管理员权限）");
            Console.WriteLine("  PrinterShareDoctor.exe --diagnose [选项]             只读诊断，发现问题时退出码为 2");
            Console.WriteLine("  PrinterShareDoctor.exe --fix [选项]                  诊断并自动修复（需要管理员终端）");
            Console.WriteLine("  PrinterShareDoctor.exe --repair-code 0x0000011B      针对指定错误代码修复相关项目");
            Console.WriteLine("  PrinterShareDoctor.exe --self-test                  运行内置自检");
            Console.WriteLine("  --json <文件> / --html <文件>                        随诊断或修复结果导出 JSON / HTML 报告");
            Console.WriteLine();
            Console.WriteLine("修复选项:");
            Console.WriteLine("  --no-rpc-compat              不启用 RPC 兼容模式（默认启用）");
            Console.WriteLine("  --no-private-network         不把活动的公用网络切换为专用网络（默认切换）");
            Console.WriteLine("  --guest                      允许不安全的来宾/免密登录（默认关闭）");
            Console.WriteLine("  --clear-queue                备份并清空后台打印队列（默认不清理）");
            Console.WriteLine("  --allow-driver-install       允许非管理员安装共享打印机驱动（默认关闭）");
            Console.WriteLine("  --no-rpc-ports               不添加专用网络打印 RPC 端口规则（默认添加）");
            Console.WriteLine("  --no-fix-default-printer     不自动切换/设置默认打印机（默认启用）");
            Console.WriteLine("  --legacy-compat              显式启用旧版 RPC Named Pipes / Point and Print 提示兼容（默认关闭，会降低安全限制）");
            Console.WriteLine();
            Console.WriteLine("退出码: 0 正常/问题已解决；2 仍存在需要处理的问题；1 参数或运行错误（含缺少管理员权限）。");
            Console.WriteLine("日志与修复快照: " + AppPaths.Root);
        }

        private static void PrintResults(List<DiagnosticResult> results)
        {
            int problems = 0;
            foreach (DiagnosticResult d in results)
            {
                if (d.IsProblem) problems++;
                Console.WriteLine("[" + TextUtil.StateLabel(d.State) + "] " + d.Category + " / " + d.Title);
                Console.WriteLine("        " + d.Summary);
                if (!string.IsNullOrEmpty(d.Advice)) Console.WriteLine("        建议: " + d.Advice);
            }
            Console.WriteLine();
            Console.WriteLine("诊断完成：共 " + results.Count + " 项，发现问题 " + problems + " 项。");
        }

        private static void WriteReports(string jsonPath, string htmlPath, List<DiagnosticResult> results, FixOptions options)
        {
            if (!string.IsNullOrEmpty(jsonPath))
            {
                ReportBuilder.SaveJson(jsonPath, results, options);
                Console.WriteLine("JSON 报告: " + Path.GetFullPath(jsonPath));
            }
            if (!string.IsNullOrEmpty(htmlPath))
            {
                ReportBuilder.SaveHtml(htmlPath, results, options);
                Console.WriteLine("HTML 报告: " + Path.GetFullPath(htmlPath));
            }
        }

        private static int RunDiagnose(FixOptions options, string jsonPath, string htmlPath)
        {
            Console.WriteLine("开始诊断（" + options.Describe() + "）...");
            if (!Admin.IsAdmin()) Console.WriteLine("当前不是管理员终端，部分检查可能显示“未知”；只读诊断不会修改系统。");
            RepairEngine engine = new RepairEngine();
            List<DiagnosticResult> results = engine.Diagnose(options);
            Console.WriteLine();
            PrintResults(results);
            WriteReports(jsonPath, htmlPath, results, options);
            int problems = 0;
            foreach (DiagnosticResult d in results) if (d.IsProblem) problems++;
            return problems == 0 ? 0 : 2;
        }

        private static int RunFix(bool selected, string[] selectedIds, FixOptions options, string jsonPath, string htmlPath)
        {
            if (!Admin.IsAdmin())
            {
                Console.WriteLine("修复需要管理员权限：请以管理员身份打开终端后重新执行 --fix。");
                return 1;
            }
            Console.WriteLine("开始修复（" + options.Describe() + "）...");
            RepairEngine engine = new RepairEngine();
            FixReport report = engine.FixAll(options);
            PrintFixReport(report);
            WriteReports(jsonPath, htmlPath, report.After, options);
            return report.RemainingProblems == 0 ? 0 : 2;
        }

        private static int RunRepairCode(string codeInput, FixOptions options, string jsonPath, string htmlPath)
        {
            ErrorCodeInfo info = Catalog.Find(codeInput);
            if (info == null)
            {
                Console.WriteLine("未收录错误代码: " + (codeInput ?? ""));
                Console.WriteLine("支持: " + Catalog.Codes.Count + " 个常见代码，可用 --diagnose 全面检查。");
                return 1;
            }
            Console.WriteLine(info.Code + " " + info.Title);
            Console.WriteLine(info.Meaning);
            if (!Admin.IsAdmin())
            {
                foreach (string step in info.Steps) Console.WriteLine("  - " + step);
                Console.WriteLine();
                Console.WriteLine("修复需要管理员权限：请以管理员身份打开终端后重新执行 --repair-code " + info.Code + "。");
                return 1;
            }
            Console.WriteLine("按错误代码修复相关项目（" + options.Describe() + "）...");
            RepairEngine engine = new RepairEngine();
            FixReport report = engine.FixSelected(info.RelatedChecks, options);
            PrintFixReport(report);
            WriteReports(jsonPath, htmlPath, report.After, options);
            HashSet<string> related = new HashSet<string>(info.RelatedChecks, StringComparer.OrdinalIgnoreCase);
            int remaining = 0;
            foreach (DiagnosticResult d in report.After)
                if (related.Contains(d.Id) && d.IsProblem) remaining++;
            return remaining == 0 ? 0 : 2;
        }

        private static void PrintFixReport(FixReport report)
        {
            Console.WriteLine();
            if (!report.Admin)
            {
                Console.WriteLine("当前进程没有管理员权限，未执行任何修复。");
                return;
            }
            if (report.Items.Count == 0)
                Console.WriteLine("没有符合当前选项、可自动处理的异常项目。");
            foreach (FixItemResult item in report.Items)
            {
                string label = !item.Success ? "未解决" : (item.Changed ? "已修复" : "无需改动");
                Console.WriteLine("[" + label + "] " + item.Title);
                Console.WriteLine("        " + item.Message + " (" + TextUtil.StateLabel(item.Before) + " -> " + TextUtil.StateLabel(item.After) + ")");
            }
            Console.WriteLine();
            Console.WriteLine("修复结束：处理 " + report.Items.Count + " 项，实际改动 " + report.ChangedCount + " 项，剩余问题 " + report.RemainingProblems + " 项。");
            if (!string.IsNullOrEmpty(report.SnapshotDir))
            {
                Console.WriteLine("修复快照: " + report.SnapshotDir);
                Console.WriteLine("回滚: 打开图形界面，在“修复记录”中选择该快照撤销。" );
            }
            if (report.RemainingProblems > 0)
            {
                Console.WriteLine();
                Console.WriteLine("仍需处理的项目：");
                foreach (DiagnosticResult d in report.After)
                {
                    if (!d.IsProblem) continue;
                    Console.WriteLine("  [" + TextUtil.StateLabel(d.State) + "] " + d.Title + " - " + d.Summary);
                }
            }
        }
    }
}
