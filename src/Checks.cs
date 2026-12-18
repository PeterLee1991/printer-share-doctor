using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace PrinterShareDoctor
{
    public abstract class CheckBase
    {
        public abstract string Id { get; }
        public abstract string Category { get; }
        public abstract string Title { get; }
        public abstract DiagnosticResult Diagnose(FixOptions options);
        public abstract FixOutcome Fix(FixOptions options, BackupManager backup);

        protected DiagnosticResult R(CheckState state, string summary, string advice, bool autoFixable, FixOption option)
        {
            DiagnosticResult d = new DiagnosticResult();
            d.Id = Id;
            d.Category = Category;
            d.Title = Title;
            d.State = state;
            d.Summary = summary;
            d.Advice = advice ?? "";
            d.AutoFixable = autoFixable;
            d.Option = option;
            return d;
        }
    }

    public static class CheckSupport
    {
        public static readonly string SpoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "PRINTERS");
        public static readonly string DriversDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "drivers");
        public const string RpcKey = @"SYSTEM\CurrentControlSet\Control\Print";
        public const string RpcPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows NT\Printers\RPC";
        public const string PointAndPrintKey = @"SOFTWARE\Policies\Microsoft\Windows NT\Printers\PointAndPrint";
        public const string WorkstationParamsKey = @"SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters";
        public const string WorkstationPolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\LanmanWorkstation";

        public static string StartType(ServiceInfo info)
        {
            return info.Installed ? ServiceTools.StartTypeName(info.StartType) : "未安装";
        }

        public static string JoinServiceState(ServiceInfo info)
        {
            if (!info.Installed) return info.Name + " 未安装";
            return info.Name + "=" + info.Status + "/" + StartType(info);
        }

        public static string JoinNames(List<string> names)
        {
            return names.Count == 0 ? "无" : string.Join("、", names.ToArray());
        }

        public static List<NetworkProfileInfo> GetNetworkProfiles()
        {
            string script = @"
$map=@{}
try { Get-NetAdapter -ErrorAction SilentlyContinue | ForEach-Object { $map[[int]$_.ifIndex] = $_ } } catch { }
$profs=@(Get-NetConnectionProfile -ErrorAction Stop)
foreach($p in $profs){
  $a=$map[[int]$p.InterfaceIndex]
  $desc=''; $status=''; $virt=$false; $active=$false
  if($null -ne $a){
    $desc=[string]$a.InterfaceDescription; $status=[string]$a.Status
    $virt = ($desc -match 'Hyper-V|VirtualBox|VMware|Virtual Ethernet|TAP-Windows|Wintun|Loopback|Teredo|WireGuard|OpenVPN|SSTP|PPP|VPN')
    $active = ($status -eq 'Up' -and -not $virt -and ([string]$p.IPv4Connectivity) -ne 'Disconnected')
  } else {
    $active = (([string]$p.IPv4Connectivity) -ne 'Disconnected')
  }
  __Emit @(@([string]$p.Name,[string]$p.InterfaceIndex,[string]$p.InterfaceAlias,[string]$p.IPv4Connectivity,[string]$p.NetworkCategory,$desc,$(if($virt){'1'}else{'0'}),$(if($active){'1'}else{'0'})))
}";
            List<string[]> rows = Ps.Rows(script, 20000);
            List<NetworkProfileInfo> list = new List<NetworkProfileInfo>();
            foreach (string[] r in rows)
            {
                if (r.Length < 8) continue;
                NetworkProfileInfo p = new NetworkProfileInfo();
                p.Name = r[0];
                int idx;
                int.TryParse(r[1], out idx);
                p.InterfaceIndex = idx;
                p.Alias = r[2];
                p.Connectivity = r[3];
                p.Category = r[4];
                p.VirtualLike = r[6] == "1";
                p.Active = r[7] == "1";
                list.Add(p);
            }
            return list;
        }
    }

    public class RpcServiceCheck : CheckBase
    {
        public override string Id { get { return "rpc_service"; } }
        public override string Category { get { return "核心服务"; } }
        public override string Title { get { return "RPC 远程过程调用服务"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            ServiceInfo info = ServiceTools.GetInfo("RPCSS");
            if (!info.Installed) return R(CheckState.Error, "未安装 RPCSS 服务。", "RPC 服务缺失，打印共享与后台处理程序均依赖该服务。请使用系统文件检查或修复安装。", false, FixOption.None);
            if (info.Running && info.StartType == 2)
                return R(CheckState.Ok, "RPCSS 正在运行，启动类型为自动。", "", false, FixOption.None);
            return R(CheckState.Warning, "RPCSS 状态异常：" + CheckSupport.JoinServiceState(info) + "。", "启动 RPCSS 并设为自动启动，打印服务依赖此服务。", true, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = ServiceTools.EnsureRunning("RPCSS", "auto", backup);
            return changed ? FixOutcome.ChangedNow("已启动 RPCSS 并设置为自动启动。") : FixOutcome.NoChange("RPCSS 已处于正常状态。");
        }
    }

    public class FirewallServiceCheck : CheckBase
    {
        public override string Id { get { return "firewall_service"; } }
        public override string Category { get { return "网络与防火墙"; } }
        public override string Title { get { return "Windows 防火墙基础服务"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            bool windowsFirewallEnabled = false;
            bool profileQueryOk = false;
            try
            {
                string script = "Get-NetFirewallProfile -ErrorAction Stop | ForEach-Object { __Emit @(@([string]$_.Name, [string]$_.Enabled)) }";
                List<string[]> rows = Ps.Rows(script, 15000);
                profileQueryOk = true;
                foreach (string[] r in rows)
                {
                    if (r.Length >= 2 && r[1].Equals("True", StringComparison.OrdinalIgnoreCase)) windowsFirewallEnabled = true;
                }
            }
            catch
            {
            }
            ServiceInfo bfe = ServiceTools.GetInfo("BFE");
            ServiceInfo fw = ServiceTools.GetInfo("MpsSvc");
            if (profileQueryOk && !windowsFirewallEnabled)
                return R(CheckState.Info, "Windows 防火墙的域/专用/公用配置均未启用，可能由第三方防火墙接管。", "确认第三方防火墙放行 TCP 445、RPC 动态端口与 WSD/网络发现；共享规则在第三方防火墙中需单独放行。", false, FixOption.None);
            if (!bfe.Installed || !fw.Installed)
                return R(CheckState.Info, "未检测到完整的 Windows 防火墙组件（BFE/MpsSvc）。", "如果安装了第三方防火墙，请放行文件与打印机共享相关入站规则。", false, FixOption.None);
            if (!bfe.Running || !fw.Running)
                return R(CheckState.Warning, "防火墙服务状态异常：" + CheckSupport.JoinServiceState(bfe) + "；" + CheckSupport.JoinServiceState(fw) + "。", "启动基础筛选引擎（BFE）与 Windows 防火墙（MpsSvc），否则高级防火墙规则可能不生效。", true, FixOption.None);
            return R(CheckState.Ok, "BFE 与 Windows 防火墙服务运行正常。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = false;
            changed = ServiceTools.EnsureRunning("BFE", "auto", backup) || changed;
            changed = ServiceTools.EnsureRunning("MpsSvc", "auto", backup) || changed;
            return changed ? FixOutcome.ChangedNow("已启动 BFE 与 MpsSvc 并设置为自动启动。") : FixOutcome.NoChange("防火墙服务已经正常运行。");
        }
    }

    public class ServerServiceCheck : CheckBase
    {
        public override string Id { get { return "server_service"; } }
        public override string Category { get { return "核心服务"; } }
        public override string Title { get { return "Server 文件共享服务（LanmanServer）"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            ServiceInfo info = ServiceTools.GetInfo("LanmanServer");
            if (!info.Installed) return R(CheckState.Error, "未安装 LanmanServer 服务，本机无法作为共享打印服务器。", "在 Windows 功能中启用“SMB 1.0/CIFS 文件共享支持”的服务器组件或使用完整的 Windows 版本。", false, FixOption.None);
            if (info.Running && info.StartType == 2)
                return R(CheckState.Ok, "LanmanServer 正在运行，启动类型为自动。", "", false, FixOption.None);
            return R(CheckState.Warning, "LanmanServer 状态异常：" + CheckSupport.JoinServiceState(info) + "。", "启动 Server 服务并设为自动启动，否则客户端无法访问本机共享。", true, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = ServiceTools.EnsureRunning("LanmanServer", "auto", backup);
            return changed ? FixOutcome.ChangedNow("已启动 Server 服务并设置为自动启动。") : FixOutcome.NoChange("Server 服务已经正常运行。");
        }
    }

    public class WorkstationServiceCheck : CheckBase
    {
        public override string Id { get { return "workstation_service"; } }
        public override string Category { get { return "核心服务"; } }
        public override string Title { get { return "Workstation 网络客户端服务（LanmanWorkstation）"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            ServiceInfo info = ServiceTools.GetInfo("LanmanWorkstation");
            if (!info.Installed) return R(CheckState.Error, "未安装 LanmanWorkstation 服务，本机无法连接其他计算机上的共享打印机。", "检查系统组件完整性，或启用 SMB 客户端相关功能。", false, FixOption.None);
            if (info.Running && info.StartType == 2)
                return R(CheckState.Ok, "LanmanWorkstation 正在运行，启动类型为自动。", "", false, FixOption.None);
            return R(CheckState.Warning, "LanmanWorkstation 状态异常：" + CheckSupport.JoinServiceState(info) + "。", "启动 Workstation 服务并设为自动启动，客户端才能通过 \\\\服务器\\打印机 连接共享。", true, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = ServiceTools.EnsureRunning("LanmanWorkstation", "auto", backup);
            return changed ? FixOutcome.ChangedNow("已启动 Workstation 服务并设置为自动启动。") : FixOutcome.NoChange("Workstation 服务已经正常运行。");
        }
    }

    public class DiscoveryServicesCheck : CheckBase
    {
        private static readonly string[] Names = new string[] { "FDResPub", "fdPHost", "SSDPSRV", "upnphost" };

        public override string Id { get { return "discovery_services"; } }
        public override string Category { get { return "网络与防火墙"; } }
        public override string Title { get { return "网络发现与设备发布服务"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<string> parts = new List<string>();
            List<string> disabled = new List<string>();
            bool anyInstalled = false;
            ServiceInfo fdres = null;
            foreach (string name in Names)
            {
                ServiceInfo info = ServiceTools.GetInfo(name);
                if (!info.Installed) continue;
                anyInstalled = true;
                if (name == "FDResPub") fdres = info;
                parts.Add(CheckSupport.JoinServiceState(info));
                if (info.StartType == 4) disabled.Add(name);
            }
            if (!anyInstalled)
                return R(CheckState.Info, "系统未安装功能发现、SSDP 或 UPnP 服务。", "仍可通过 \\\\服务器\\打印机 直接添加连接；浏览网络发现打印机将不可用。", false, FixOption.None);
            bool coreDown = fdres != null && (!fdres.Running || fdres.StartType == 4);
            if (coreDown || disabled.Count > 0)
            {
                string summary = "";
                if (fdres != null && !fdres.Running) summary = "FDResPub 未运行；";
                if (disabled.Count > 0) summary += "被禁用的服务：" + CheckSupport.JoinNames(disabled) + "；";
                return R(CheckState.Warning, summary + string.Join("；", parts.ToArray()) + "。", "启动网络发现相关服务并解除禁用，否则“网络”中可能看不到共享打印机或 WSD 设备。", true, FixOption.None);
            }
            return R(CheckState.Ok, string.Join("；", parts.ToArray()) + "。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = false;
            List<string> warnings = new List<string>();
            // Start dependencies first, then publish discovery last.
            string[] order = new string[] { "fdPHost", "SSDPSRV", "upnphost", "FDResPub" };
            foreach (string name in order)
            {
                if (!ServiceTools.IsInstalled(name)) continue;
                try
                {
                    string desired = name == "FDResPub" ? "auto" : "demand";
                    bool needStart = !ServiceTools.IsRunning(name);
                    bool needType = ServiceTools.GetStartType(name) == 4;
                    if (!needStart && !needType) continue;
                    if (name == "FDResPub")
                    {
                        changed = ServiceTools.EnsureRunning(name, "auto", backup) || changed;
                    }
                    else
                    {
                        if (needType) changed = ServiceTools.SetStartType(name, desired, backup) || changed;
                        if (needStart)
                        {
                            if (backup != null) backup.RecordService(name);
                            ServiceTools.Start(name, 15);
                            changed = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    warnings.Add(name + ": " + ex.Message);
                    Log.Warn("启动发现服务 " + name + " 失败: " + ex.Message);
                }
            }
            if (!changed && warnings.Count == 0) return FixOutcome.NoChange("网络发现服务已经正常。");
            if (warnings.Count > 0)
            {
                if (changed) return FixOutcome.ChangedNow("部分网络发现服务已启动；另有问题：" + string.Join("；", warnings.ToArray()));
                return FixOutcome.NoChange("网络发现服务未能启动：" + string.Join("；", warnings.ToArray()));
            }
            return FixOutcome.ChangedNow("已启动网络发现相关服务并解除禁用。");
        }
    }

    public class SpoolerCheck : CheckBase
    {
        public override string Id { get { return "spooler"; } }
        public override string Category { get { return "核心服务"; } }
        public override string Title { get { return "Print Spooler 打印后台处理程序"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            ServiceInfo info = ServiceTools.GetInfo("Spooler");
            if (!info.Installed) return R(CheckState.Error, "未安装 Print Spooler 服务，本机无法打印或共享打印机。", "在 Windows 功能中启用“打印和文档服务”，或运行系统文件检查修复组件。", false, FixOption.None);
            if (info.Running && info.StartType == 2)
                return R(CheckState.Ok, "Print Spooler 正在运行，启动类型为自动。", "", false, FixOption.None);
            string reason = !info.Running ? "服务未运行" : "启动类型为" + CheckSupport.StartType(info) + "，重启后可能不再启动";
            return R(CheckState.Warning, "Print Spooler 异常：" + reason + "（当前 " + info.Status + "）。", "将 Print Spooler 设为自动启动并立即启动；依赖的 RPCSS 服务会先行处理。", true, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            bool changed = ServiceTools.EnsureRunning("Spooler", "auto", backup);
            return changed ? FixOutcome.ChangedNow("Print Spooler 已设为自动启动并运行。") : FixOutcome.NoChange("Print Spooler 已经正常运行。");
        }
    }

    public class SpoolFolderCheck : CheckBase
    {
        public override string Id { get { return "spool_folder"; } }
        public override string Category { get { return "打印队列"; } }
        public override string Title { get { return "后台打印目录与磁盘空间"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            if (!Directory.Exists(CheckSupport.SpoolDir))
                return R(CheckState.Warning, "后台打印目录不存在：" + CheckSupport.SpoolDir, "创建后台打印目录并恢复默认继承权限。", true, FixOption.None);
            long free = 0;
            try
            {
                DriveInfo drive = new DriveInfo(Path.GetPathRoot(CheckSupport.SpoolDir));
                free = drive.AvailableFreeSpace;
            }
            catch
            {
            }
            if (free > 0 && free < 200L * 1024L * 1024L)
                return R(CheckState.Warning, "后台打印目录所在磁盘可用空间不足 200 MB（当前 " + TextUtil.FormatBytes(free) + "）。", "清理磁盘空间，避免大型打印任务写入失败。", false, FixOption.None);
            return R(CheckState.Ok, "后台打印目录存在，所在磁盘可用 " + (free > 0 ? TextUtil.FormatBytes(free) : "空间未知") + "。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (Directory.Exists(CheckSupport.SpoolDir)) return FixOutcome.NoChange("后台打印目录已经存在。");
            Directory.CreateDirectory(CheckSupport.SpoolDir);
            Log.Action("创建后台打印目录: " + CheckSupport.SpoolDir);
            return FixOutcome.ChangedNow("已创建后台打印目录。");
        }
    }

    public class NetworkProfileCheck : CheckBase
    {
        public override string Id { get { return "network_profile"; } }
        public override string Category { get { return "网络与防火墙"; } }
        public override string Title { get { return "活动网络位置（专用/公用）"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<NetworkProfileInfo> profiles = CheckSupport.GetNetworkProfiles();
            List<NetworkProfileInfo> active = new List<NetworkProfileInfo>();
            foreach (NetworkProfileInfo p in profiles) if (p.Active) active.Add(p);
            if (active.Count == 0)
                return R(CheckState.Info, "未检测到活动的物理网络连接（未连接网络或仅有虚拟网卡）。", "连接局域网后重新诊断。", false, FixOption.None);
            List<string> publicNames = new List<string>();
            List<string> privateNames = new List<string>();
            List<string> domainNames = new List<string>();
            foreach (NetworkProfileInfo p in active)
            {
                if (p.Category == "Public") publicNames.Add(p.Name + " [" + p.Alias + "]");
                else if (p.Category == "Private") privateNames.Add(p.Name);
                else if (p.Category == "DomainAuthenticated") domainNames.Add(p.Name);
            }
            if (publicNames.Count > 0)
                return R(CheckState.Warning, "活动网络为公用网络（Public）：" + CheckSupport.JoinNames(publicNames) + "。公用配置下不会启用文件与打印机共享规则。", options.SwitchToPrivate ? "将活动公用网络切换为专用网络，再启用文件和打印机共享、网络发现防火墙规则。" : "当前未勾选“将公用网络切换为专用网络”；请勾选选项后重新诊断，或手动将网络位置改为专用。", true, FixOption.SwitchToPrivate);
            return R(CheckState.Ok, "活动网络位置正常：专用 " + privateNames.Count + " 个，域 " + domainNames.Count + " 个。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.SwitchToPrivate) return FixOutcome.Skip("未启用“将公用网络切换为专用网络”选项。");
            List<NetworkProfileInfo> profiles = CheckSupport.GetNetworkProfiles();
            bool changed = false;
            List<string> errors = new List<string>();
            foreach (NetworkProfileInfo p in profiles)
            {
                if (!p.Active || p.Category != "Public") continue;
                try
                {
                    if (backup != null) backup.RecordNetworkProfile(p.InterfaceIndex);
                    string script = "Set-NetConnectionProfile -InterfaceIndex " + p.InterfaceIndex + " -NetworkCategory Private -ErrorAction Stop";
                    Ps.RunChecked(script, 20000);
                    Log.Action("网络 " + p.Name + "（接口 " + p.InterfaceIndex + "）已从公用切换为专用");
                    changed = true;
                }
                catch (Exception ex)
                {
                    errors.Add(p.Name + ": " + ex.Message);
                }
            }
            if (changed && errors.Count == 0) return FixOutcome.ChangedNow("已将活动公用网络切换为专用网络。");
            if (changed) return FixOutcome.ChangedNow("部分网络已切换为专用；失败项：" + string.Join("；", errors.ToArray()));
            return FixOutcome.NoChange(errors.Count > 0 ? "切换网络位置失败：" + string.Join("；", errors.ToArray()) : "没有需要切换的公用网络。");
        }
    }

    public class FirewallRulesCheck : CheckBase
    {
        private const string FpsGroup = "@FirewallAPI.dll,-28502";
        private const string DiscoveryGroup = "@FirewallAPI.dll,-32752";

        public override string Id { get { return "firewall_rules"; } }
        public override string Category { get { return "网络与防火墙"; } }
        public override string Title { get { return "文件和打印机共享防火墙规则"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<NetworkProfileInfo> profiles = CheckSupport.GetNetworkProfiles();
            int privateCount = 0;
            bool hasPublic = false;
            foreach (NetworkProfileInfo p in profiles)
            {
                if (!p.Active) continue;
                if (p.Category == "Private") privateCount++;
                if (p.Category == "Public") hasPublic = true;
            }
            if (privateCount == 0)
            {
                if (hasPublic) return R(CheckState.Info, "当前活动网络为公用网络，共享防火墙规则不会在公用配置下启用。", "启用“切换专用网络”并重新诊断；本工具不会对公用网络开放共享端口。", false, FixOption.None);
                return R(CheckState.Info, "没有活动的专用网络，跳过共享防火墙规则检查。", "连接到专用网络后重新诊断。", false, FixOption.None);
            }
            string script = @"
$groups=@('@FirewallAPI.dll,-28502','@FirewallAPI.dll,-32752')
foreach($g in $groups){
  $rules=@(Get-NetFirewallRule -Group $g -ErrorAction SilentlyContinue | Where-Object { $_.Direction -eq 'Inbound' -and (([string]$_.Profile) -match 'Any|Private') })
  $enabled=@($rules | Where-Object { $_.Enabled -eq 'True' })
  __Emit @(@($g, [string]$rules.Count, [string]$enabled.Count))
}";
            List<string[]> rows = Ps.Rows(script, 20000);
            List<string> gaps = new List<string>();
            foreach (string[] r in rows)
            {
                if (r.Length < 3) continue;
                int total, enabled;
                int.TryParse(r[1], out total);
                int.TryParse(r[2], out enabled);
                string label = r[0] == FpsGroup ? "文件和打印机共享" : "网络发现";
                if (total == 0) gaps.Add(label + "规则组缺失");
                else if (enabled == 0) gaps.Add(label + "规则全部未启用");
            }
            if (gaps.Count > 0)
                return R(CheckState.Warning, "专用网络所需的入站规则缺失或未启用：" + CheckSupport.JoinNames(gaps) + "。", "仅为专用配置启用 Windows 内置的“文件和打印机共享”和“网络发现”入站规则，保持公用配置关闭。", true, FixOption.None);
            return R(CheckState.Ok, "专用网络的共享与网络发现入站规则已启用。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            // Only enable rules that already apply to Private or Any. Never widen a Public-only rule.
            string listScript = @"
$groups=@('@FirewallAPI.dll,-28502','@FirewallAPI.dll,-32752')
foreach($g in $groups){
  $rules=@(Get-NetFirewallRule -Group $g -ErrorAction SilentlyContinue | Where-Object { $_.Direction -eq 'Inbound' -and (([string]$_.Profile) -match 'Any|Private') -and $_.Enabled -ne 'True' })
  foreach($r in $rules){ __Emit @(@([string]$r.Name)) }
}";
            List<string[]> pending = Ps.Rows(listScript, 20000);
            if (backup != null)
            {
                foreach (string[] row in pending)
                    if (row.Length > 0 && !string.IsNullOrWhiteSpace(row[0])) backup.RecordFirewallRule(row[0]);
            }
            string script = @"
$groups=@('@FirewallAPI.dll,-28502','@FirewallAPI.dll,-32752')
$changed=0
foreach($g in $groups){
  $rules=@(Get-NetFirewallRule -Group $g -ErrorAction SilentlyContinue | Where-Object { $_.Direction -eq 'Inbound' -and (([string]$_.Profile) -match 'Any|Private') -and $_.Enabled -ne 'True' })
  foreach($r in $rules){ Enable-NetFirewallRule -InputObject $r -ErrorAction Stop | Out-Null; $changed++ }
}
__Emit @(@([string]$changed))";
            List<string[]> rows = Ps.Rows(script, 30000);
            string output = (rows.Count > 0 && rows[0].Length > 0) ? rows[0][0].Trim() : "";
            int count;
            if (!int.TryParse(output, out count)) throw new InvalidOperationException("无法读取已启用的规则数量");
            if (count == 0) return FixOutcome.NoChange("没有可启用的专用网络共享规则（可能当前不是专用网络或规则组缺失）。");
            Log.Action("已启用 " + count + " 条专用网络共享/发现入站规则");
            return FixOutcome.ChangedNow("已为专用网络启用 " + count + " 条文件共享和网络发现入站规则。");
        }
    }
}
