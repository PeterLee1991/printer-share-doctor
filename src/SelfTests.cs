using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PrinterShareDoctor
{
    public static class SelfTests
    {
        private static int passed;
        private static int failed;

        private static void Check(string name, Action action)
        {
            try
            {
                action();
                passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        public static int RunAll()
        {
            passed = 0;
            failed = 0;
            Console.WriteLine("PrinterShareDoctor " + AppInfo.Version + " 自检");
            Console.WriteLine("------------------------------------------------------------");

            Check("修复引擎已注册至少 23 个不重复检查项", delegate
            {
                RepairEngine engine = new RepairEngine();
                Assert(engine.Checks.Count >= 23, "检查项数量不足");
                HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (CheckBase c in engine.Checks)
                {
                    Assert(!ids.Contains(c.Id), "重复检查 ID: " + c.Id);
                    ids.Add(c.Id);
                    Assert(!string.IsNullOrEmpty(c.Title), "检查项缺少标题: " + c.Id);
                }
            });

            Check("错误代码目录完整且关联检查 ID 均存在", delegate
            {
                RepairEngine engine = new RepairEngine();
                Assert(Catalog.Codes.Count >= 8, "错误代码数量不足");
                HashSet<string> codes = new HashSet<string>();
                foreach (ErrorCodeInfo info in Catalog.Codes)
                {
                    Assert(Catalog.NormalizeCode(info.Code) == info.Code, "错误代码格式不正确: " + info.Code);
                    Assert(codes.Add(info.Code), "错误代码重复: " + info.Code);
                    Assert(info.Causes.Length > 0 && info.Steps.Length > 0, "缺少原因或步骤: " + info.Code);
                    foreach (string id in info.RelatedChecks) Assert(engine.GetCheck(id) != null, "未知关联检查: " + id);
                }
            });

            Check("错误代码归一化支持 0x/无前缀/大小写", delegate
            {
                Assert(Catalog.NormalizeCode("11b") == "0x0000011B", "11b 归一化失败");
                Assert(Catalog.NormalizeCode("0X11B") == "0x0000011B", "0X11B 归一化失败");
                Assert(Catalog.NormalizeCode(" 0x0000011b ") == "0x0000011B", "带空格小写失败");
                Assert(Catalog.NormalizeCode("zzzz") == "", "非法输入应返回空");
                Assert(Catalog.Find("11b") != null && Catalog.Find("11b").Code == "0x0000011B", "通过短代码查找失败");
                Assert(Catalog.Find("0x00000005") != null, "0x00000005 查找失败");
            });

            Check("共享名与 UNC 路径校验", delegate
            {
                Assert(PrinterService.ValidateShareName("Office_Printer 01") == null, "合法共享名被拒绝");
                Assert(PrinterService.ValidateShareName("") != null, "空共享名应被拒绝");
                Assert(PrinterService.ValidateShareName("bad/name") != null, "非法字符应被拒绝");
                Assert(PrinterService.ValidateShareName("name.") != null, "结尾句点应被拒绝");
                Assert(PrinterService.IsValidUnc(@"\\server\printer"), "合法 UNC 被拒绝");
                Assert(PrinterService.IsValidUnc(@"\\server\Office Printer"), "带空格的共享名 UNC 被拒绝");
                Assert(!PrinterService.IsValidUnc(@"\\server\printer\extra"), "多级 UNC 应被拒绝");
                Assert(!PrinterService.IsValidUnc("http://server/printer"), "HTTP 路径应被拒绝");
                Assert(PrinterService.GetUncHost(@"\\server\printer") == "server", "UNC 主机解析失败");
            });

            Check("HTML 与 JSON 转义", delegate
            {
                string html = TextUtil.HtmlEscape("<script>alert(\"x&y\")</script>");
                Assert(html == "&lt;script&gt;alert(&quot;x&amp;y&quot;)&lt;/script&gt;", "HTML 转义结果不符合预期");
                string json = TextUtil.JsonEscape("a\"b\\c\n");
                Assert(json == "a\\\"b\\\\c\\n", "JSON 转义结果不符合预期");
            });

            Check("PowerShell 行协议可传输中文、竖线与空字段", delegate
            {
                List<string[]> rows = Ps.Rows("__Emit @(@('中文打印机','a|b'),@('x',''))", 20000);
                Assert(rows.Count == 2, "行数不正确: " + rows.Count);
                Assert(rows[0][0] == "中文打印机", "中文解码失败: " + rows[0][0]);
                Assert(rows[0][1] == "a|b", "竖线字段解码失败: " + rows[0][1]);
                Assert(rows[1][0] == "x" && rows[1][1] == "", "空字段解码失败");
            });

            Check("PowerShell 附加提示与警告不会破坏行数据", delegate
            {
                string script = "Write-Warning '共享警告：仅提示'; "
                    + "Write-Host ('宿主提示 | 带竖线'); "
                    + "Write-Output '普通主机输出'; "
                    + "[Console]::Out.Write([string][char]27 + '[31m' + [string][char]0xFEFF + '彩色噪声' + [string][char]27 + '[0m'); "
                    + "[Console]::Out.Write('无换行噪声'); "
                    + "__Emit @(@('正常值','第二列'),@('中文打印机','a|b'),@('x',''),@('',''))";
                List<string> infoLines = new List<string>();
                Action<string> handler = delegate(string line)
                {
                    if (line.Contains("[INFO]") && line.Contains("PowerShell 附加输出")) infoLines.Add(line);
                };
                Log.LineAdded += handler;
                List<string[]> rows;
                try { rows = Ps.Rows(script, 20000); }
                finally { Log.LineAdded -= handler; }
                Assert(rows.Count == 4, "带噪声时行数不正确: " + rows.Count);
                Assert(infoLines.Count > 0, "附加提示未记录为 INFO 日志");
                bool keptWarning = false;
                foreach (string line in infoLines)
                {
                    Assert(!line.Contains("<Objs") && !line.Contains("#< CLIXML"), "日志保留了原始 CLIXML: " + line);
                    if (line.Contains("共享警告：仅提示")) keptWarning = true;
                }
                Assert(keptWarning, "INFO 日志未保留警告正文");
                Assert(rows[0][0] == "正常值" && rows[0][1] == "第二列", "普通行解码失败");
                Assert(rows[1][0] == "中文打印机" && rows[1][1] == "a|b", "中文或竖线字段解码失败");
                Assert(rows[2][0] == "x" && rows[2][1] == "", "空字段解码失败");
                Assert(rows[3][0] == "" && rows[3][1] == "", "整行空字段解码失败");
            });

            Check("PowerShell 仅有警告时安全返回 0 行", delegate
            {
                List<string[]> rows = Ps.Rows("Write-Warning '仅提示，没有数据行'", 20000);
                Assert(rows.Count == 0, "仅有警告时应返回 0 行，实际: " + rows.Count);
                List<string[]> empty = Ps.Rows("Write-Warning '空集合提示'; __Emit @()", 20000);
                Assert(empty.Count == 0, "空集合不应生成数据行，实际: " + empty.Count);
            });

            Check("动作脚本忽略附加输出并通过结束标记确认完成", delegate
            {
                Ps.RunChecked("Write-Warning '动作附加提示'; Write-Output '动作普通输出'; [Console]::Out.Write('无换行噪声');", 20000);
            });

            Check("PowerShell 异常时返回可读执行失败而非 Base64 错误", delegate
            {
                string message = "";
                try { Ps.Rows("throw '自检模拟失败：权限不足'", 20000); }
                catch (Exception ex) { message = ex.Message; }
                Assert(message.Length > 0, "脚本异常时未抛出错误");
                Assert(message.Contains("PowerShell 命令执行失败"), "未说明命令执行失败: " + message);
                Assert(message.Contains("自检模拟失败"), "未保留脚本错误原因: " + message);
                Assert(!message.Contains("Base-64"), "不应暴露 Base64 原始异常: " + message);
            });

            Check("PowerShell exit 导致缺少结束标记时给出明确错误", delegate
            {
                string message = "";
                try { Ps.Rows("exit 0", 20000); }
                catch (Exception ex) { message = ex.Message; }
                Assert(message.Contains("PowerShell 命令未正常完成"), "exit 0 未识别为缺少结束标记: " + message);
                Assert(!message.Contains("Base-64"), "不应暴露 Base64 原始异常: " + message);
                string exitMessage = "";
                try { Ps.Rows("exit 7", 20000); }
                catch (Exception ex) { exitMessage = ex.Message; }
                Assert(exitMessage.Contains("退出代码 7"), "非零退出码未正确报告: " + exitMessage);
            });

            Check("损坏的数据帧报告为数据帧损坏", delegate
            {
                string message = "";
                try { Ps.Rows("[Console]::Out.WriteLine($" + "__psdRowMarker + '###not-base64###')", 20000); }
                catch (Exception ex) { message = ex.Message; }
                Assert(message.Contains("返回数据帧损坏"), "损坏帧未给出明确错误: " + message);
                Assert(!message.Contains("Base-64"), "不应暴露 Base64 原始异常: " + message);
            });

            Check("备份清单格式与统计计数", delegate
            {
                string dir = Path.Combine(AppPaths.Root, "selftest-" + Guid.NewGuid().ToString("N"));
                try
                {
                    BackupSnapshot snap = new BackupSnapshot(dir);
                    snap.RecordRegistryValue(@"SOFTWARE\PrinterShareDoctorSelfTest", "MissingValue");
                    File.AppendAllText(snap.ManifestPath, "SVC|" + Ps.B64("Spooler") + "|2|1" + Environment.NewLine, new UTF8Encoding(false));
                    BackupSnapshotInfo info = BackupSnapshot.ReadInfo(dir);
                    Assert(info.RegistryCount == 1, "注册表记录计数错误: " + info.RegistryCount);
                    Assert(info.ServiceCount == 1, "服务记录计数错误: " + info.ServiceCount);
                    Assert(info.TotalCount == 2, "总数错误: " + info.TotalCount);
                    Assert(snap.LoadLines().Count == 2, "清单行数错误");
                    Assert(snap.LoadLines()[1].Split('|')[2] == "2", "清单字段错误");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            });

            Check("HTML/JSON 报告包含预期摘要并正确转义内容", delegate
            {
                List<DiagnosticResult> list = new List<DiagnosticResult>();
                DiagnosticResult d = new DiagnosticResult();
                d.Id = "rpc_compat";
                d.Category = "兼容性";
                d.Title = "RPC <测试>";
                d.State = CheckState.Warning;
                d.Summary = "存在 <script>alert('x')</script> & 风险";
                d.Advice = "设置值为 0";
                d.AutoFixable = true;
                d.Option = FixOption.CompatRpc;
                list.Add(d);
                FixOptions opt = new FixOptions();
                string html = ReportBuilder.BuildHtml(list, opt);
                Assert(html.Contains("&lt;script&gt;alert('x')&lt;/script&gt; &amp; 风险"), "HTML 报告未转义动态文本");
                Assert(!html.Contains("<script>alert('x')</script>"), "HTML 报告包含未转义脚本");
                string dir = Path.Combine(AppPaths.Root, "selftest-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    string jsonPath = Path.Combine(dir, "report.json");
                    string htmlPath = Path.Combine(dir, "report.html");
                    ReportBuilder.SaveJson(jsonPath, list, opt);
                    ReportBuilder.SaveHtml(htmlPath, list, opt);
                    string json = File.ReadAllText(jsonPath, Encoding.UTF8);
                    Assert(json.Contains("\"problems\": 1"), "JSON 摘要中的问题数不正确");
                    Assert(json.Contains("\"fixableNow\": 1"), "JSON 摘要中的可修复数不正确");
                    Assert(json.Contains("RPC <测试>"), "JSON 未正确写入中文标题");
                    Assert(json.Contains("\"allowRpcPorts\": true") && json.Contains("\"fixDefaultPrinter\": true") && json.Contains("\"legacyCompat\": false"), "JSON 未写入新增修复选项");
                    Assert(File.Exists(htmlPath) && new FileInfo(htmlPath).Length > 1000, "HTML 报告文件异常");
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch { }
                }
            });

            Check("修复选项门控按项目工作", delegate
            {
                RepairEngine engine = new RepairEngine();
                FixOptions opt = new FixOptions();
                opt.ClearQueue = false;
                DiagnosticResult d = new DiagnosticResult();
                d.Id = "queue";
                d.State = CheckState.Warning;
                d.AutoFixable = true;
                d.Option = FixOption.ClearQueue;
                Assert(!engine.IsFixableNow(d, opt), "未勾选清空队列时不应视为可自动修复");
                opt.ClearQueue = true;
                Assert(engine.IsFixableNow(d, opt), "勾选清空队列后应视为可自动修复");
                d.State = CheckState.Info;
                Assert(!engine.IsFixableNow(d, opt), "提示项不应视为可自动修复");
                d.State = CheckState.Warning;
                d.AutoFixable = false;
                Assert(!engine.IsFixableNow(d, opt), "不可自动修复项不应进入修复流程");
            });

            Check("备份管理器不会为只读检查创建快照目录", delegate
            {
                BackupManager bm = new BackupManager();
                Assert(bm.SnapshotDir == null, "新备份管理器不应立即有快照");
            });


            Check("0x00000040 目录具有专属排查路线与新增检查关联", delegate
            {
                RepairEngine engine = new RepairEngine();
                foreach (string id in new string[] { "rpc_endpoints", "rpc_ports", "default_printer", "legacy_rpc", "legacy_point_print" })
                    Assert(engine.GetCheck(id) != null, "缺少新增检查: " + id);
                ErrorCodeInfo info = Catalog.Find("0x00000040");
                Assert(info != null, "缺少 0x00000040 目录项");
                Assert(info.Meaning.Contains("ERROR_NETNAME_DELETED") && info.Meaning.Contains("64"), "0x00000040 含义未说明网络名/SMB/RPC");
                Assert(info.Causes.Length >= 5 && info.Steps.Length >= 4, "0x00000040 排查原因或步骤不足");
                foreach (string id in new string[] { "rpc_endpoints", "rpc_ports", "legacy_rpc", "legacy_point_print" })
                    Assert(Array.IndexOf(info.RelatedChecks, id) >= 0, "0x00000040 未关联: " + id);
            });

            Check("新增修复选项默认值、标签与门控正确", delegate
            {
                FixOptions opt = new FixOptions();
                Assert(opt.AllowRpcPorts && opt.FixDefaultPrinter && !opt.LegacyCompat, "新增选项默认值不符合安全预期");
                Assert(!opt.IsEnabled(FixOption.LegacyCompat), "旧版兼容默认必须关闭");
                Assert(FixOptions.OptionLabel(FixOption.FixRpcPorts).Contains("RPC") && FixOptions.OptionLabel(FixOption.LegacyCompat).Contains("旧版"), "新增选项标签缺失");
                Assert(opt.Describe().Contains("RPC端口规则=开") && opt.Describe().Contains("旧版兼容=关"), "选项描述未完整包含新选项");
                RepairEngine engine = new RepairEngine();
                DiagnosticResult d = new DiagnosticResult();
                d.State = CheckState.Warning;
                d.AutoFixable = true;
                d.Option = FixOption.FixRpcPorts;
                Assert(engine.IsFixableNow(d, opt), "默认应允许受控 RPC 规则修复");
                opt.AllowRpcPorts = false;
                Assert(!engine.IsFixableNow(d, opt), "关闭 RPC 端口规则后不应修复");
                d.Option = FixOption.FixDefaultPrinter;
                Assert(engine.IsFixableNow(d, opt), "默认应允许默认打印机候选修复");
                opt.FixDefaultPrinter = false;
                Assert(!engine.IsFixableNow(d, opt), "关闭自动默认打印机后不应修复");
                d.Option = FixOption.LegacyCompat;
                Assert(!engine.IsFixableNow(d, opt), "旧版兼容未勾选时不应自动修复");
                opt.LegacyCompat = true;
                Assert(engine.IsFixableNow(d, opt), "明确勾选旧版兼容后应允许修复");
            });

            Check("防火墙托管规则校验名称、范围且不把禁用误判为配置不符", delegate
            {
                Assert(FirewallRuleTools.IsValidManagedName(FirewallRuleTools.Rpc135RuleName), "合法托管规则名被拒绝");
                Assert(!FirewallRuleTools.IsValidManagedName("bad name") && !FirewallRuleTools.IsValidManagedName("x;y") && !FirewallRuleTools.IsValidManagedName(""), "非法防火墙规则名被接受");
                ManagedRuleInfo d = new ManagedRuleInfo();
                d.Exists = true; d.Enabled = false; d.Direction = "Inbound"; d.Action = "Allow"; d.Profile = "Private"; d.Protocol = "TCP";
                d.LocalPort = "49152-65535"; d.RemoteAddress = "LocalSubnet"; d.Program = @"C:\Windows\System32\spoolsv.exe";
                Assert(FirewallRuleTools.IsExpectedManagedRule(FirewallRuleTools.RpcDynamicRuleName, d), "配置正确但暂时禁用的规则应允许重新启用");
                d.Profile = "Public";
                Assert(!FirewallRuleTools.IsExpectedManagedRule(FirewallRuleTools.RpcDynamicRuleName, d), "公用配置不应通过托管规则校验");
                d.Profile = "Private"; d.Program = @"C:\Windows\System32\other.exe";
                Assert(!FirewallRuleTools.IsExpectedManagedRule(FirewallRuleTools.RpcDynamicRuleName, d), "动态端口规则不应允许其他程序");
                ManagedRuleInfo r = new ManagedRuleInfo();
                r.Exists = true; r.Enabled = true; r.Direction = "Inbound"; r.Action = "Allow"; r.Profile = "Private"; r.Protocol = "TCP"; r.LocalPort = "135"; r.RemoteAddress = "LocalSubnet";
                Assert(FirewallRuleTools.IsExpectedManagedRule(FirewallRuleTools.Rpc135RuleName, r), "合法 TCP 135 规则校验失败");
                r.RemoteAddress = "Any";
                Assert(!FirewallRuleTools.IsExpectedManagedRule(FirewallRuleTools.Rpc135RuleName, r), "来源 Any 不符合仅本地子网约束");
            });

            Check("默认打印机候选只选健康本地物理打印机并按队列排序", delegate
            {
                List<PrinterInfo> all = new List<PrinterInfo>();
                all.Add(new PrinterInfo { Name = "PDF", DriverName = "Microsoft Print to PDF", PortName = "PORTPROMPT:", Status = "Normal", JobCount = 0 });
                all.Add(new PrinterInfo { Name = "Zebra USB", DriverName = "ZDesigner", PortName = "USB001", Status = "Normal", JobCount = 4 });
                all.Add(new PrinterInfo { Name = "POS LPT", DriverName = "Generic / Text Only", PortName = "LPT1:", Status = "Idle", JobCount = 1 });
                all.Add(new PrinterInfo { Name = "Broken USB", DriverName = "ZDesigner", PortName = "USB002", Status = "Error", JobCount = 0 });
                all.Add(new PrinterInfo { Name = "Shared Queue", DriverName = "HP LaserJet", PortName = @"\\server\share", Status = "Normal", JobCount = 0 });
                all.Add(new PrinterInfo { Name = "Network IP", DriverName = "HP LaserJet", PortName = "IP_192.168.1.50", Status = "Normal", JobCount = 0 });
                all.Add(new PrinterInfo { Name = "Old Default", DriverName = "HP LaserJet", PortName = "USB003", Status = "Normal", JobCount = 0, IsDefault = true });
                List<PrinterInfo> c = PrinterService.GetDefaultCandidates(all);
                Assert(c.Count == 2, "默认候选数量不正确: " + c.Count);
                Assert(c[0].Name == "POS LPT" && c[1].Name == "Zebra USB", "默认候选排序或过滤错误: " + c[0].Name + "," + c[1].Name);
                Assert(!PrinterService.IsLocalPhysical(null), "空打印机不应为本地物理候选");
            });

            Check("注册表路径支持 HKLM 与 HKCU 且快照计数含防火墙规则", delegate
            {
                Microsoft.Win32.RegistryHive hive;
                string sub;
                Reg.SplitKeyPath(PrinterService.UserWindowsKey, out hive, out sub);
                Assert(hive == Microsoft.Win32.RegistryHive.CurrentUser && sub == @"Software\Microsoft\Windows NT\CurrentVersion\Windows", "HKCU 路径拆分失败: " + sub);
                Reg.SplitKeyPath(@"HKLM\SOFTWARE\Policies\Microsoft\Windows NT\Printers\RPC", out hive, out sub);
                Assert(hive == Microsoft.Win32.RegistryHive.LocalMachine && sub.StartsWith(@"SOFTWARE\"), "HKLM 路径拆分失败: " + sub);
                Assert(Reg.DisplayPath(PrinterService.UserWindowsKey).StartsWith(@"HKCU\"), "HKCU 展示路径不正确");
                string dir = Path.Combine(AppPaths.Root, "selftest-" + Guid.NewGuid().ToString("N"));
                try
                {
                    BackupSnapshot snap = new BackupSnapshot(dir);
                    string probeRule = "PrinterShareDoctor-SelfTest-" + Guid.NewGuid().ToString("N");
                    snap.RecordFirewallRule(probeRule);
                    List<string> lines = snap.LoadLines();
                    Assert(lines.Count == 1 && lines[0].StartsWith("FW|"), "防火墙规则快照行未写入");
                    string[] fields = lines[0].Split('|');
                    Assert(fields.Length == 4 && Ps.DecodeB64(fields[1]) == probeRule && fields[2] == "0" && fields[3] == "0", "不存在的规则未按原状态 0|0 备份");
                    BackupSnapshotInfo info = BackupSnapshot.ReadInfo(dir);
                    Assert(info.FirewallCount == 1 && info.TotalCount == 1, "防火墙规则未计入快照统计");
                    Assert(info.Summary.Contains("防火墙规则 1"), "快照摘要缺少防火墙规则");
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            });
            Console.WriteLine("------------------------------------------------------------");
            Console.WriteLine("自检完成：通过 " + passed + " 项，失败 " + failed + " 项。");
            return failed == 0 ? 0 : 1;
        }
    }
}
