using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace PrinterShareDoctor
{
    public class FirewallRuleState
    {
        public bool Exists;
        public bool Enabled;
        public bool QueryFailed;
    }

    public class ManagedRuleInfo
    {
        public bool Exists;
        public bool Enabled;
        public string Direction = "";
        public string Action = "";
        public string Profile = "";
        public string Protocol = "";
        public string LocalPort = "";
        public string RemoteAddress = "";
        public string Program = "";
    }

    public static class FirewallRuleTools
    {
        public const string Rpc135RuleName = "PrinterShareDoctor-PrintRpc-135";
        public const string RpcDynamicRuleName = "PrinterShareDoctor-PrintRpc-Dynamic";

        public static bool IsValidManagedName(string name)
        {
            return !string.IsNullOrEmpty(name) && name.Length <= 80 && Regex.IsMatch(name, "^[A-Za-z0-9_.-]+$");
        }

        private static string NameExpr(string ruleName)
        {
            return "[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(ruleName) + "'))";
        }

        public static FirewallRuleState GetRuleState(string ruleName)
        {
            FirewallRuleState state = new FirewallRuleState();
            if (string.IsNullOrWhiteSpace(ruleName)) { state.QueryFailed = true; return state; }
            try
            {
                string script = "$n=" + NameExpr(ruleName) + "; "
                    + "$r=@(Get-NetFirewallRule -Name $n -ErrorAction SilentlyContinue); "
                    + "if($r.Count -eq 0){ __Emit @(@('0','0')) } else { "
                    + "$on=if([string]$r[0].Enabled -eq 'True'){'1'}else{'0'}; __Emit @(@('1',$on)) }";
                List<string[]> rows = Ps.Rows(script, 15000);
                if (rows.Count == 0 || rows[0].Length < 2) { state.QueryFailed = true; return state; }
                state.Exists = rows[0][0] == "1";
                state.Enabled = rows[0][1] == "1";
                return state;
            }
            catch
            {
                state.QueryFailed = true;
                return state;
            }
        }

        public static ManagedRuleInfo GetManagedRule(string ruleName)
        {
            if (!IsValidManagedName(ruleName)) throw new InvalidOperationException("防火墙规则名称不合法");
            string script = "$n=" + NameExpr(ruleName) + "; "
                + "$r=@(Get-NetFirewallRule -Name $n -ErrorAction SilentlyContinue); "
                + "if($r.Count -eq 0){ __Emit @(@('0')) } else { "
                + "$one=$r[0]; "
                + "$pf=@(Get-NetFirewallPortFilter -AssociatedNetFirewallRule $one -ErrorAction Stop)[0]; "
                + "$af=@(Get-NetFirewallAddressFilter -AssociatedNetFirewallRule $one -ErrorAction Stop)[0]; "
                + "$ap=@(Get-NetFirewallApplicationFilter -AssociatedNetFirewallRule $one -ErrorAction Stop)[0]; "
                + "__Emit @(@('1',[string]$one.Enabled,[string]$one.Direction,[string]$one.Action,[string]$one.Profile,[string]$pf.Protocol,[string]$pf.LocalPort,[string]$af.RemoteAddress,[string]$ap.Program)) }";
            List<string[]> rows = Ps.Rows(script, 20000);
            ManagedRuleInfo info = new ManagedRuleInfo();
            if (rows.Count == 0 || rows[0][0] != "1") return info;
            string[] r = rows[0];
            if (r.Length < 9) throw new InvalidOperationException("无法读取防火墙规则详情：" + ruleName);
            info.Exists = true;
            info.Enabled = r[1] == "True";
            info.Direction = r[2];
            info.Action = r[3];
            info.Profile = r[4];
            info.Protocol = r[5];
            info.LocalPort = r[6];
            info.RemoteAddress = r[7];
            info.Program = r[8];
            return info;
        }

        public static bool IsExpectedManagedRule(string ruleName, ManagedRuleInfo info)
        {
            if (info == null || !info.Exists) return false;
            if (!info.Direction.Equals("Inbound", StringComparison.OrdinalIgnoreCase)) return false;
            if (!info.Action.Equals("Allow", StringComparison.OrdinalIgnoreCase)) return false;
            if (!info.Profile.Equals("Private", StringComparison.OrdinalIgnoreCase)) return false;
            if (!info.Protocol.Equals("TCP", StringComparison.OrdinalIgnoreCase)) return false;
            if (!info.RemoteAddress.Equals("LocalSubnet", StringComparison.OrdinalIgnoreCase)) return false;
            if (ruleName == Rpc135RuleName) return info.LocalPort == "135";
            if (ruleName == RpcDynamicRuleName)
            {
                if (info.LocalPort != "49152-65535") return false;
                string p = (info.Program ?? "").Trim();
                return p.EndsWith("\\spoolsv.exe", StringComparison.OrdinalIgnoreCase) || p.Equals("%SystemRoot%\\System32\\spoolsv.exe", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }

        public static string CreateRuleScript(string ruleName)
        {
            string n = NameExpr(ruleName);
            string common = "New-NetFirewallRule -Name $n -Group 'PrinterShareDoctor' -Direction Inbound -Action Allow -Profile Private -Protocol TCP -RemoteAddress LocalSubnet -Enabled True -ErrorAction Stop | Out-Null";
            if (ruleName == Rpc135RuleName)
                return "$n=" + n + "; " + common.Replace("New-NetFirewallRule", "New-NetFirewallRule -DisplayName '打印共享医生 - RPC 端点映射 TCP 135（仅专用网络）' -LocalPort 135");
            if (ruleName == RpcDynamicRuleName)
                return "$n=" + n + "; $spool=Join-Path $env:SystemRoot 'System32\\spoolsv.exe'; if(-not (Test-Path -LiteralPath $spool)){ throw ('未找到打印后台处理程序: ' + $spool) }; "
                    + "New-NetFirewallRule -DisplayName '打印共享医生 - RPC 动态端口（仅 Spooler、专用网络）' -Name $n -Group 'PrinterShareDoctor' -Direction Inbound -Action Allow -Profile Private -Protocol TCP -LocalPort '49152-65535' -RemoteAddress LocalSubnet -Program $spool -Enabled True -ErrorAction Stop | Out-Null";
            throw new InvalidOperationException("未知的托管防火墙规则");
        }

        public static void RestoreRule(string ruleName, bool existed, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(ruleName)) throw new InvalidOperationException("快照中的防火墙规则名称为空");
            string n = NameExpr(ruleName);
            string script;
            if (!existed)
            {
                script = "$n=" + n + "; $r=@(Get-NetFirewallRule -Name $n -ErrorAction SilentlyContinue); if($r.Count -gt 0){ Remove-NetFirewallRule -Name $n -ErrorAction Stop }";
            }
            else
            {
                script = "$n=" + n + "; $r=@(Get-NetFirewallRule -Name $n -ErrorAction SilentlyContinue); if($r.Count -eq 0){ throw ('要恢复的防火墙规则已不存在: ' + $n) }; "
                    + (enabled ? "Enable-NetFirewallRule -Name $n -ErrorAction Stop | Out-Null" : "Disable-NetFirewallRule -Name $n -ErrorAction Stop | Out-Null");
            }
            Ps.RunChecked(script, 20000);
        }
    }

    public class RpcEndpointsCheck : CheckBase
    {
        public override string Id { get { return "rpc_endpoints"; } }
        public override string Category { get { return "核心服务"; } }
        public override string Title { get { return "RPC 端点映射与 TCP 135 监听"; } }

        private static readonly string[] Required = new string[] { "RpcEptMapper", "DcomLaunch" };

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<string> bad = new List<string>();
            bool missing = false;
            bool disabled = false;
            foreach (string name in Required)
            {
                ServiceInfo info = ServiceTools.GetInfo(name);
                if (!info.Installed) { missing = true; bad.Add(name + " 未安装"); }
                else if (!info.Running || info.StartType != 2)
                {
                    bad.Add(CheckSupport.JoinServiceState(info));
                    if (info.StartType == 4) disabled = true;
                }
            }
            bool listening = false;
            long listenCount = -1;
            try
            {
                long count = 0;
                foreach (System.Net.IPEndPoint ep in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                    if (ep.Port == 135) count++;
                listenCount = count;
                listening = count > 0;
            }
            catch (Exception ex)
            {
                return R(CheckState.Unknown, "无法读取 TCP 135 监听状态：" + TextUtil.Truncate(ex.Message, 120), "手动运行 netstat -ano | findstr :135 确认 RPC 端点映射是否监听。", false, FixOption.None);
            }
            if (bad.Count > 0)
            {
                if (missing)
                    return R(CheckState.Error, "RPC 打印依赖的系统服务缺失：" + string.Join("、", bad.ToArray()) + "。", "RpcEptMapper 或 DCOM 启动服务缺失，需用 SFC /scannow 或 DISM 修复系统组件；本工具不会伪造系统服务。", false, FixOption.None);
                return R(CheckState.Warning, "RPC 依赖服务状态异常：" + string.Join("、", bad.ToArray()) + "；本机 TCP 135 " + (listening ? "在监听" : "未监听") + "。", "将 RpcEptMapper 和 DcomLaunch 恢复为自动并启动；Windows 11 22H2+ 的打印 RPC 默认走 TCP，135 端口是端点映射入口，不能用关闭 RPC 的方式“修复”。", !disabled, FixOption.None);
            }
            if (!listening)
                return R(CheckState.Warning, "RPC 依赖服务在运行，但本机没有进程监听 TCP 135；其他电脑可能无法建立共享打印机的 RPC over TCP 连接。", "以管理员运行 netstat -ano | findstr :135 检查；确认没有策略禁用 RPC over TCP。随后运行 sfc /scannow、DISM /Online /Cleanup-Image /RestoreHealth，仍无效再重启电脑或修复安装系统组件。本项不自动重启 RPC 服务。", false, FixOption.None);
            return R(CheckState.Ok, "RpcEptMapper、DcomLaunch 状态正常，TCP 135 有 " + listenCount + " 个本地监听。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = false;
            List<string> errors = new List<string>();
            foreach (string name in Required)
            {
                try
                {
                    ServiceInfo info = ServiceTools.GetInfo(name);
                    if (!info.Installed) { errors.Add(name + " 未安装，无法修复"); continue; }
                    if (!info.Running || info.StartType != 2)
                        changed = ServiceTools.EnsureRunning(name, "auto", backup) || changed;
                }
                catch (Exception ex) { errors.Add(name + ": " + ex.Message); }
            }
            if (changed && errors.Count == 0) return FixOutcome.ChangedNow("已恢复 RpcEptMapper / DcomLaunch 为自动并启动；请复检 TCP 135 与共享连接。");
            if (errors.Count > 0) throw new InvalidOperationException("部分服务恢复失败：" + string.Join("；", errors.ToArray()));
            return FixOutcome.NoChange("RPC 依赖服务已处于自动并运行状态，无需更改。");
        }
    }

    public class RpcPortsCheck : CheckBase
    {
        public override string Id { get { return "rpc_ports"; } }
        public override string Category { get { return "网络与防火墙"; } }
        public override string Title { get { return "打印共享 RPC 端口规则（TCP 135 / 49152–65535）"; } }

        private static readonly string[] Rules = new string[] { FirewallRuleTools.Rpc135RuleName, FirewallRuleTools.RpcDynamicRuleName };

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<NetworkProfileInfo> profiles = CheckSupport.GetNetworkProfiles();
            int privateCount = 0;
            foreach (NetworkProfileInfo p in profiles) if (p.Active && p.Category == "Private") privateCount++;
            if (privateCount == 0)
                return R(CheckState.Info, "没有活动的专用网络，不会添加打印 RPC 端口规则。", "本工具绝不在公用网络配置上开放 RPC 端口；请先连接受信任的专用网络。", false, FixOption.FixRpcPorts);
            DiagnosticResult baseRules = new FirewallRulesCheck().Diagnose(options);
            if (baseRules.IsProblem || baseRules.State == CheckState.Unknown)
                return R(CheckState.Info, "专用网络的文件和打印机共享内置规则尚未就绪，暂不添加 RPC 端口规则。", "先修复“文件和打印机共享防火墙规则”，再重新诊断；全部自动修复时会分轮完成。", false, FixOption.FixRpcPorts);
            List<string> missing = new List<string>();
            List<string> disabled = new List<string>();
            List<string> invalid = new List<string>();
            foreach (string name in Rules)
            {
                ManagedRuleInfo info = FirewallRuleTools.GetManagedRule(name);
                string label = name == FirewallRuleTools.Rpc135RuleName ? "TCP 135" : "TCP 49152–65535（仅 spoolsv.exe）";
                if (!info.Exists) missing.Add(label);
                else if (!FirewallRuleTools.IsExpectedManagedRule(name, info)) invalid.Add(label);
                else if (!info.Enabled) disabled.Add(label);
            }
            if (invalid.Count > 0)
                return R(CheckState.Warning, "存在同名 RPC 端口规则但配置不符合安全范围：" + string.Join("、", invalid.ToArray()) + "。", "预期为入站、允许、TCP、仅 Private 配置、仅 LocalSubnet 来源；动态端口规则还必须限定为 System32\\spoolsv.exe。请手动检查或删除同名规则后重试；本工具不会擅自覆盖配置不同的同名规则。", false, FixOption.FixRpcPorts);
            if (missing.Count > 0 || disabled.Count > 0)
            {
                List<string> issues = new List<string>();
                if (missing.Count > 0) issues.Add("缺少 " + string.Join("、", missing.ToArray()));
                if (disabled.Count > 0) issues.Add("未启用 " + string.Join("、", disabled.ToArray()));
                string advice = options.AllowRpcPorts
                    ? "仅对活动专用网络的本地子网添加/启用受控入站规则：TCP 135 为 RPC 端点映射；TCP 49152–65535 仅允许 spoolsv.exe。RPC over Named Pipes 在现代 Windows 默认禁用；若是 Win11 22H2+ 且服务端异常，请在服务器端检查并使用两端相同策略。修改前备份规则，回滚会删除本工具新建的规则或恢复原有启用状态。"
                    : "当前已关闭“添加专用网络 RPC 端口规则”。仅在确认服务器端需要 RPC over TCP 且处于受信任专用网络时，才勾选该选项。";
                return R(CheckState.Warning, "专用网络打印 RPC 端口规则不完整：" + string.Join("；", issues.ToArray()) + "。", advice, true, FixOption.FixRpcPorts);
            }
            return R(CheckState.Ok, "专用网络的 TCP 135 与受限动态端口规则均已就绪（仅 LocalSubnet，动态端口仅 spoolsv.exe）。", "", false, FixOption.FixRpcPorts);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.AllowRpcPorts) return FixOutcome.Skip("未启用“添加专用网络 RPC 端口规则”选项。");
            int changed = 0;
            List<string> warnings = new List<string>();
            foreach (string name in Rules)
            {
                ManagedRuleInfo info = FirewallRuleTools.GetManagedRule(name);
                if (!info.Exists)
                {
                    backup.RecordFirewallRule(name);
                    Ps.RunChecked(FirewallRuleTools.CreateRuleScript(name), 30000);
                    changed++;
                    Log.Action("已创建防火墙规则: " + name);
                }
                else if (!FirewallRuleTools.IsExpectedManagedRule(name, info))
                {
                    warnings.Add("同名规则配置不符，未覆盖：" + name);
                }
                else if (!info.Enabled)
                {
                    backup.RecordFirewallRule(name);
                    string script = "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(name) + "')); Enable-NetFirewallRule -Name $n -ErrorAction Stop | Out-Null";
                    Ps.RunChecked(script, 20000);
                    changed++;
                    Log.Action("已启用打印 RPC 防火墙规则: " + name);
                }
            }
            if (changed > 0)
                return FixOutcome.ChangedNow("已新增/启用 " + changed + " 条专用网络打印 RPC 规则（来源仅本地子网；动态端口仅 spoolsv.exe）。" + (warnings.Count > 0 ? " 注意：" + string.Join("；", warnings.ToArray()) : ""));
            if (warnings.Count > 0) throw new InvalidOperationException(string.Join("；", warnings.ToArray()));
            return FixOutcome.NoChange("所需的打印 RPC 端口规则已存在并启用。");
        }
    }

    public class DefaultPrinterCheck : CheckBase
    {
        public override string Id { get { return "default_printer"; } }
        public override string Category { get { return "打印机设置"; } }
        public override string Title { get { return "默认打印机是否可用"; } }

        private static bool StatusAcceptable(string status)
        {
            string s = (status ?? "").Trim();
            return s.Length == 0 || s.Equals("Normal", StringComparison.OrdinalIgnoreCase) || s.Equals("Idle", StringComparison.OrdinalIgnoreCase) || s.Equals("Unknown", StringComparison.OrdinalIgnoreCase);
        }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<PrinterInfo> printers = PrinterService.GetPrinters();
            if (printers.Count == 0)
                return R(CheckState.Info, "本机没有打印机，无法设置默认打印机。", "先安装或连接目标打印机；若本机只是共享服务器，可忽略此项。", false, FixOption.FixDefaultPrinter);
            PrinterInfo current = null;
            foreach (PrinterInfo p in printers) if (p.IsDefault) { current = p; break; }
            List<PrinterInfo> candidates = PrinterService.GetDefaultCandidates(printers);
            if (current != null)
            {
                if (StatusAcceptable(current.Status))
                    return R(CheckState.Ok, "默认打印机为“" + current.Name + "”，状态 " + (string.IsNullOrEmpty(current.Status) ? "未上报" : current.Status) + "。", "", false, FixOption.FixDefaultPrinter);
                if (candidates.Count == 0)
                    return R(CheckState.Warning, "默认打印机“" + current.Name + "”状态异常（" + current.Status + "），且没有其他状态正常的本地物理打印机可切换。", "检查默认打印机电源、连接和驱动；或在系统设置中手动选择可用打印机为默认。未安装驱动的虚拟/网络队列不会被自动选作默认。", false, FixOption.FixDefaultPrinter);
                string advice = options.FixDefaultPrinter
                    ? "默认打印机状态异常。备份当前默认注册表值后，将默认打印机切换为状态正常的本地物理打印机“" + candidates[0].Name + "”（端口 " + candidates[0].PortName + "）。"
                    : "当前未勾选“自动选择默认打印机”。勾选后才会备份并切换到健康的本地物理打印机；不会选择 PDF/XPS/OneNote/Fax 或网络共享队列。";
                return R(CheckState.Warning, "默认打印机“" + current.Name + "”状态异常（" + current.Status + "），可能导致打印失败或 0x00000709。可切换候选：" + candidates[0].Name + "。", advice, true, FixOption.FixDefaultPrinter);
            }
            if (candidates.Count == 0)
                return R(CheckState.Warning, "系统没有默认打印机，也没有状态正常的本地物理打印机可作为候选。", "在 Windows 设置中手动添加/选择默认打印机；本工具不会将 PDF、XPS、OneNote、Fax、网络队列或状态未知的虚拟打印机设为默认。", false, FixOption.FixDefaultPrinter);
            string setAdvice = options.FixDefaultPrinter
                ? "备份 HKCU 默认打印机 Device 值后，将“" + candidates[0].Name + "”设为默认。仅使用状态正常的本地物理打印机（USB/LPT/COM/DOT4/IEEE1284 端口）。"
                : "当前未勾选“自动选择默认打印机”。勾选后才会备份并设置；仅选择状态正常的本地物理打印机，不选择虚拟或网络队列。";
            return R(CheckState.Warning, "系统没有默认打印机，可能导致打印时提示选择设备或应用报错。可用候选：" + candidates[0].Name + "（" + candidates[0].PortName + "）。", setAdvice, true, FixOption.FixDefaultPrinter);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.FixDefaultPrinter) return FixOutcome.Skip("未启用“自动选择默认打印机”选项。");
            List<PrinterInfo> printers = PrinterService.GetPrinters();
            List<PrinterInfo> candidates = PrinterService.GetDefaultCandidates(printers);
            if (candidates.Count == 0) throw new InvalidOperationException("没有状态正常的本地物理打印机候选，未修改默认打印机。");
            PrinterInfo chosen = candidates[0];
            if (backup != null) backup.RecordRegistryValue(PrinterService.UserWindowsKey, "Device");
            string message = PrinterService.SetDefault(chosen.Name, backup);
            return FixOutcome.ChangedNow(message + "（原默认设置已记入快照）。");
        }
    }

    public class LegacyRpcCheck : CheckBase
    {
        public override string Id { get { return "legacy_rpc"; } }
        public override string Category { get { return "旧版兼容（显式启用）"; } }
        public override string Title { get { return "旧版 RPC over Named Pipes 兼容策略"; } }

        private static int? ReadInt(string name) { return Reg.ReadDword(CheckSupport.RpcPolicyKey, name); }

        private static bool IsFullyEnabled()
        {
            int? pipe = ReadInt("RpcUseNamedPipeProtocol");
            int? proto = ReadInt("RpcProtocols");
            int? kerb = ReadInt("ForceKerberosForRpc");
            return pipe.HasValue && pipe.Value == 1 && proto.HasValue && proto.Value == 7 && (!kerb.HasValue || kerb.Value == 0);
        }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            int? pipe = ReadInt("RpcUseNamedPipeProtocol");
            int? proto = ReadInt("RpcProtocols");
            int? kerb = ReadInt("ForceKerberosForRpc");
            string state = "RpcUseNamedPipeProtocol=" + (pipe.HasValue ? pipe.Value.ToString() : "未设置") + "，RpcProtocols=" + (proto.HasValue ? proto.Value.ToString() : "未设置") + "，ForceKerberosForRpc=" + (kerb.HasValue ? kerb.Value.ToString() : "未设置");
            bool full = IsFullyEnabled();
            if (!options.LegacyCompat)
            {
                string s = full ? "检测到已启用旧版 RPC Named Pipes 策略（" + state + "）。" : "未启用旧版 RPC Named Pipes 兼容（" + state + "）。现代 Windows 默认优先 RPC over TCP，通常无需启用。";
                return R(CheckState.Info, s, "仅在旧打印机/旧系统客户端明确不支持 RPC over TCP、且已确认两端兼容性时才勾选“旧版兼容”。启用会扩大攻击面；本工具不会因此关闭防火墙或启用 SMB1。", false, FixOption.LegacyCompat);
            }
            if (full)
                return R(CheckState.Ok, "已按旧版兼容要求配置 RPC 策略：" + state + "。", "请确保只在受信任的专用网络使用，并在确认问题消失后优先恢复现代默认设置。", false, FixOption.LegacyCompat);
            return R(CheckState.Warning, "已选择旧版兼容，但 RPC 策略尚未完整配置：" + state + "。", "写入策略 RpcUseNamedPipeProtocol=1、RpcProtocols=7；若 ForceKerberosForRpc 已存在则设为 0，并重启 Print Spooler。该改动会降低 RPC 传输限制，仅应用于受控专用网络。", true, FixOption.LegacyCompat);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.LegacyCompat) return FixOutcome.Skip("未启用“旧版兼容（降低安全限制）”选项。");
            bool changed = false;
            changed = Reg.SetDword(CheckSupport.RpcPolicyKey, "RpcUseNamedPipeProtocol", 1, backup) || changed;
            changed = Reg.SetDword(CheckSupport.RpcPolicyKey, "RpcProtocols", 7, backup) || changed;
            int? kerb = Reg.ReadDword(CheckSupport.RpcPolicyKey, "ForceKerberosForRpc");
            if (kerb.HasValue && kerb.Value != 0) changed = Reg.SetDword(CheckSupport.RpcPolicyKey, "ForceKerberosForRpc", 0, backup) || changed;
            if (changed)
            {
                if (ServiceTools.IsInstalled("Spooler")) ServiceTools.Restart("Spooler", 20, true, backup);
                return FixOutcome.ChangedNow("已写入旧版 RPC Named Pipes/TCP 兼容策略并重启 Print Spooler；客户端和打印服务器两端可能需要分别配置。");
            }
            return FixOutcome.NoChange("旧版 RPC 兼容策略已经生效。");
        }
    }

    public class LegacyPointPrintCheck : CheckBase
    {
        public override string Id { get { return "legacy_point_print"; } }
        public override string Category { get { return "旧版兼容（显式启用）"; } }
        public override string Title { get { return "旧版 Point and Print 驱动安装提示兼容"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            int? warn = Reg.ReadDword(CheckSupport.PointAndPrintKey, "NoWarningNoElevationOnInstall");
            int? prompt = Reg.ReadDword(CheckSupport.PointAndPrintKey, "UpdatePromptSettings");
            bool full = warn.HasValue && warn.Value == 1 && prompt.HasValue && prompt.Value == 2;
            string state = "NoWarningNoElevationOnInstall=" + (warn.HasValue ? warn.Value.ToString() : "未设置") + "，UpdatePromptSettings=" + (prompt.HasValue ? prompt.Value.ToString() : "未设置");
            if (!options.LegacyCompat)
                return R(CheckState.Info, (full ? "检测到旧版 Point and Print 宽松安装提示策略。" : "未启用旧版 Point and Print 驱动安装提示兼容。") + state + "。", "现代 Windows 推荐保留驱动安装警告和管理员审批。仅在旧驱动/旧打印服务器明确要求兼容、且已确认驱动来源可信时，勾选“旧版兼容”；本项不等同于允许普通用户安装驱动，后者由“允许安装打印驱动”单独控制。", false, FixOption.LegacyCompat);
            if (full)
                return R(CheckState.Ok, "已按旧版兼容要求配置 Point and Print 提示策略：" + state + "。", "此兼容会减少驱动安装警告；仅在受信任专用网络和可信号驱动来源下使用。", false, FixOption.LegacyCompat);
            return R(CheckState.Warning, "已选择旧版兼容，但 Point and Print 旧提示策略未完整配置：" + state + "。", "写入 NoWarningNoElevationOnInstall=1、UpdatePromptSettings=2 并重启 Print Spooler，使旧驱动安装流程可继续。该改动会降低安装提示和更新检查，请确认驱动可信。", true, FixOption.LegacyCompat);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.LegacyCompat) return FixOutcome.Skip("未启用“旧版兼容（降低安全限制）”选项。");
            bool changed = false;
            changed = Reg.SetDword(CheckSupport.PointAndPrintKey, "NoWarningNoElevationOnInstall", 1, backup) || changed;
            changed = Reg.SetDword(CheckSupport.PointAndPrintKey, "UpdatePromptSettings", 2, backup) || changed;
            if (changed)
            {
                if (ServiceTools.IsInstalled("Spooler")) ServiceTools.Restart("Spooler", 20, true, backup);
                return FixOutcome.ChangedNow("已写入旧版 Point and Print 提示兼容策略并重启 Print Spooler；驱动仍需来源可信，且可能需要管理员权限。");
            }
            return FixOutcome.NoChange("旧版 Point and Print 提示兼容策略已经生效。");
        }
    }
}
