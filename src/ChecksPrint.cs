using System;
using System.Collections.Generic;
using System.IO;

namespace PrinterShareDoctor
{
    public class PrintShareCheck : CheckBase
    {
        public override string Id { get { return "print_share"; } }
        public override string Category { get { return "共享配置"; } }
        public override string Title { get { return "print$ 打印驱动共享"; } }

        private static List<string[]> QueryShare()
        {
            string script = "$s = Get-SmbShare -Name 'print$' -ErrorAction SilentlyContinue; "
                + "if ($null -eq $s) { __Emit @(@('0','','')) } else { __Emit @(@('1',[string]$s.Path,[string]$s.Description)) }";
            return Ps.Rows(script, 20000);
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Path.GetFullPath(path).TrimEnd('\\'); }
            catch { return path.TrimEnd('\\'); }
        }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<string[]> rows = QueryShare();
            bool exists = rows.Count > 0 && rows[0].Length >= 2 && rows[0][0] == "1";
            if (!exists)
                return R(CheckState.Warning, "缺少 print$ 隐藏共享，客户端连接共享打印机时可能无法自动下载驱动。", "创建指向系统驱动目录的 print$ 共享，并授予 Everyone 只读访问。", true, FixOption.None);
            string path = rows[0][1];
            if (!string.Equals(NormalizePath(path), NormalizePath(CheckSupport.DriversDir), StringComparison.OrdinalIgnoreCase))
                return R(CheckState.Warning, "print$ 共享指向了非默认目录：" + path + "（预期：" + CheckSupport.DriversDir + "）。", "已保留该自定义共享不做改动。建议核对驱动目录是否正确，或手动将 print$ 指向系统 spool\\drivers。", false, FixOption.None);
            return R(CheckState.Ok, "print$ 共享存在，路径正确：" + path + "。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            List<string[]> rows = QueryShare();
            bool exists = rows.Count > 0 && rows[0].Length >= 2 && rows[0][0] == "1";
            if (exists)
                return FixOutcome.NoChange("print$ 共享已经存在，未改写现有共享。");
            string script = @"
$drv = [IO.Path]::Combine($env:WINDIR, 'System32', 'spool', 'drivers')
New-Item -ItemType Directory -Force -Path $drv -ErrorAction Stop | Out-Null
$ev = [System.Security.Principal.SecurityIdentifier]::new('S-1-1-0').Translate([System.Security.Principal.NTAccount]).Value
New-SmbShare -Name 'print$' -Path $drv -ReadAccess $ev -Description 'Printer Drivers' -ErrorAction Stop | Out-Null";
            Ps.RunChecked(script, 30000);
            Log.Action("已创建 print$ 打印驱动共享，授予 Everyone 只读访问");
            return FixOutcome.ChangedNow("已创建 print$ 隐藏共享并授予 Everyone 只读访问。");
        }
    }

    public class PrintShareAclCheck : CheckBase
    {
        public override string Id { get { return "print_share_acl"; } }
        public override string Category { get { return "共享配置"; } }
        public override string Title { get { return "print$ 共享读取权限"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            string script = @"
$s = Get-SmbShare -Name 'print$' -ErrorAction SilentlyContinue
if ($null -eq $s) { __Emit @(@('missing','','','','')) }
else {
  $accs = @(Get-SmbShareAccess -Name 'print$' -ErrorAction Stop)
  foreach($a in $accs){
    $sid=''
    try { $sid = [System.Security.Principal.NTAccount]::new([string]$a.AccountName).Translate([System.Security.Principal.SecurityIdentifier]).Value } catch { }
    __Emit @(@('ok',[string]$a.AccountName,[string]$a.AccessRight,[string]$a.AccessControlType,$sid))
  }
}";
            List<string[]> rows = Ps.Rows(script, 20000);
            if (rows.Count == 0 || rows[0][0] == "missing")
                return R(CheckState.Info, "print$ 共享尚不存在，权限由“print$ 打印驱动共享”项一并创建。", "", false, FixOption.None);
            bool allowed = false;
            List<string> entries = new List<string>();
            foreach (string[] r in rows)
            {
                if (r.Length < 5) continue;
                string account = r[1];
                string right = r[2];
                string type = r[3];
                string sid = r[4];
                entries.Add(account + "/" + type + "/" + right);
                if (type.Equals("Allow", StringComparison.OrdinalIgnoreCase)
                    && (sid == "S-1-1-0" || sid == "S-1-5-11")
                    && (right.Equals("Read", StringComparison.OrdinalIgnoreCase) || right.Equals("Change", StringComparison.OrdinalIgnoreCase) || right.Equals("Full", StringComparison.OrdinalIgnoreCase)))
                    allowed = true;
            }
            if (allowed)
                return R(CheckState.Ok, "print$ 已允许 Everyone 或 Authenticated Users 读取：" + string.Join("；", entries.ToArray()) + "。", "", false, FixOption.None);
            return R(CheckState.Warning, "print$ 缺少 Everyone/Authenticated Users 的允许读取权限：" + (entries.Count == 0 ? "无访问项" : string.Join("；", entries.ToArray())) + "。", "为 Everyone 授予 print$ 只读权限，避免客户端下载驱动时报拒绝访问（0x00000005/0x00000BC4）。", true, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            string script = @"
$s = Get-SmbShare -Name 'print$' -ErrorAction SilentlyContinue
if ($null -eq $s) { throw 'print$ 共享不存在' }
$ev = [System.Security.Principal.SecurityIdentifier]::new('S-1-1-0').Translate([System.Security.Principal.NTAccount]).Value
Grant-SmbShareAccess -Name 'print$' -AccountName $ev -AccessRight Read -Force -ErrorAction Stop | Out-Null";
            Ps.RunChecked(script, 20000);
            Log.Action("已为 Everyone 授予 print$ 共享只读权限");
            return FixOutcome.ChangedNow("已为 Everyone 授予 print$ 读取权限。");
        }
    }

    public class RpcCompatCheck : CheckBase
    {
        public override string Id { get { return "rpc_compat"; } }
        public override string Category { get { return "兼容性"; } }
        public override string Title { get { return "RPC 认证级别兼容（0x0000011B/0x00000709）"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            int? sys = Reg.ReadDword(CheckSupport.RpcKey, "RpcAuthnLevelPrivacyEnabled");
            int? pol = Reg.ReadDword(CheckSupport.RpcPolicyKey, "RpcAuthnLevelPrivacyEnabled");
            bool bad = !sys.HasValue || sys.Value != 0 || (pol.HasValue && pol.Value != 0);
            string sysText = sys.HasValue ? sys.Value.ToString() : "未设置";
            string polText = pol.HasValue ? pol.Value.ToString() : "无";
            if (!bad)
                return R(CheckState.Ok, "RPC 认证隐私级别已为兼容值 0（系统值 " + sysText + "，策略值 " + polText + "）。", "", false, FixOption.None);
            if (!options.CompatRpc)
                return R(CheckState.Info, "RPC 兼容模式未启用（系统值 " + sysText + "，策略值 " + polText + "）。较新的 Windows 客户端连接共享打印机时可能报 0x0000011B 或 0x00000709。", "确认存在连接错误后，勾选“RPC 兼容模式”并重新修复；共享打印机服务器与客户端两端都需要设置。", false, FixOption.CompatRpc);
            return R(CheckState.Warning, "RPC 隐私认证仍然生效（系统值 " + sysText + "，策略值 " + polText + "），这是 0x0000011B / 0x00000709 的常见原因。", "将打印 RPC 兼容值写为 0 并重启 Print Spooler。共享打印机服务器与客户端两端都需要设置，修复后可能需要重启目标电脑。", true, FixOption.CompatRpc);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.CompatRpc) return FixOutcome.Skip("未启用“RPC 兼容模式”选项。");
            bool changed = false;
            changed = Reg.SetDword(CheckSupport.RpcKey, "RpcAuthnLevelPrivacyEnabled", 0, backup) || changed;
            int? pol = Reg.ReadDword(CheckSupport.RpcPolicyKey, "RpcAuthnLevelPrivacyEnabled");
            if (pol.HasValue)
                changed = Reg.SetDword(CheckSupport.RpcPolicyKey, "RpcAuthnLevelPrivacyEnabled", 0, backup) || changed;
            if (changed)
            {
                if (ServiceTools.IsInstalled("Spooler")) ServiceTools.Restart("Spooler", 20, true, backup);
                return FixOutcome.ChangedNow("已将 RPC 认证隐私级别设为 0 并重启 Print Spooler；共享打印机服务器与客户端两端都需要执行。");
            }
            return FixOutcome.NoChange("RPC 兼容设置已经生效，无需改动。");
        }
    }

    public class PointPrintPolicyCheck : CheckBase
    {
        public override string Id { get { return "point_print_policy"; } }
        public override string Category { get { return "兼容性"; } }
        public override string Title { get { return "Point and Print 驱动安装策略（0x00000BC4/0x000007D1）"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            int? value = Reg.ReadDword(CheckSupport.PointAndPrintKey, "RestrictDriverInstallationToAdministrators");
            if (value.HasValue && value.Value == 1)
            {
                if (!options.AllowDriverInstall)
                    return R(CheckState.Info, "策略 RestrictDriverInstallationToAdministrators=1，普通用户连接共享打印机时不能自行安装驱动，可能报 0x00000BC4 或 0x000007D1。", "管理员账户连接通常不受影响；仅在需要允许普通用户安装共享打印机驱动时，勾选“允许安装打印驱动”。", false, FixOption.AllowDriverInstall);
                return R(CheckState.Warning, "策略 RestrictDriverInstallationToAdministrators=1，非管理员客户端安装共享打印机驱动会失败。", "将该策略值改为 0 并重启 Print Spooler；这会让普通用户能安装打印驱动，请按组织策略决定。", true, FixOption.AllowDriverInstall);
            }
            return R(CheckState.Ok, value.HasValue ? "驱动安装限制策略值为 0。" : "未设置限制非管理员安装打印驱动的策略。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.AllowDriverInstall) return FixOutcome.Skip("未启用“允许安装打印驱动”选项。");
            bool changed = Reg.SetDword(CheckSupport.PointAndPrintKey, "RestrictDriverInstallationToAdministrators", 0, backup);
            if (changed)
            {
                if (ServiceTools.IsInstalled("Spooler")) ServiceTools.Restart("Spooler", 20, true, backup);
                return FixOutcome.ChangedNow("已将 RestrictDriverInstallationToAdministrators 设为 0 并重启 Print Spooler。");
            }
            return FixOutcome.NoChange("驱动安装限制策略已经为 0。");
        }
    }

    public class GuestAuthCheck : CheckBase
    {
        public override string Id { get { return "guest_auth"; } }
        public override string Category { get { return "兼容性"; } }
        public override string Title { get { return "来宾/免密共享登录兼容"; } }

        private static bool EffectiveGuestEnabled(int? sys, int? pol)
        {
            if (pol.HasValue) return pol.Value == 1;
            return sys.HasValue && sys.Value == 1;
        }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            int? sys = Reg.ReadDword(CheckSupport.WorkstationParamsKey, "AllowInsecureGuestAuth");
            int? pol = Reg.ReadDword(CheckSupport.WorkstationPolicyKey, "AllowInsecureGuestAuth");
            bool enabled = EffectiveGuestEnabled(sys, pol);
            string state = "系统值 " + (sys.HasValue ? sys.Value.ToString() : "未设置") + "，策略值 " + (pol.HasValue ? pol.Value.ToString() : "无");
            if (enabled)
                return R(CheckState.Ok, "已允许不安全的来宾登录（" + state + "）。", "来宾兼容已开启；仅适用于无需账号密码的受控局域网共享。", false, FixOption.None);
            if (options.AllowGuest)
                return R(CheckState.Warning, "当前禁止不安全的来宾登录（" + state + "），免密访问共享打印机可能被拒绝（0x00000005/0x80070005）。", "将工作站和策略的 AllowInsecureGuestAuth 设为 1 并重启 Workstation 服务，使无密码共享可被访问。", true, FixOption.AllowGuest);
            return R(CheckState.Ok, "未开启不安全的来宾登录（" + state + "）；使用账号密码访问共享不受影响。", "仅当共享端没有密码且确认处于受控局域网时，才勾选“允许来宾访问”。", false, FixOption.AllowGuest);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.AllowGuest) return FixOutcome.Skip("未启用“允许来宾访问”选项。");
            bool changed = false;
            changed = Reg.SetDword(CheckSupport.WorkstationParamsKey, "AllowInsecureGuestAuth", 1, backup) || changed;
            changed = Reg.SetDword(CheckSupport.WorkstationPolicyKey, "AllowInsecureGuestAuth", 1, backup) || changed;
            if (!changed) return FixOutcome.NoChange("来宾登录兼容设置已经生效。");
            string note = "";
            if (ServiceTools.IsInstalled("LanmanWorkstation"))
            {
                try
                {
                    ServiceTools.Restart("LanmanWorkstation", 15, false, backup);
                }
                catch (Exception ex)
                {
                    note = "；Workstation 服务未能立即重启（" + ex.Message + "），请重新连接共享或重启电脑使设置生效";
                    Log.Warn("重启 Workstation 服务失败: " + ex.Message);
                }
            }
            return FixOutcome.ChangedNow("已允许不安全的来宾登录，并重启 Workstation 服务" + note + "。");
        }
    }

    public class QueueCheck : CheckBase
    {
        public override string Id { get { return "queue"; } }
        public override string Category { get { return "打印队列"; } }
        public override string Title { get { return "后台打印队列积压"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            if (!Directory.Exists(CheckSupport.SpoolDir))
                return R(CheckState.Info, "后台打印目录不存在，队列检查跳过。", "", false, FixOption.None);
            string[] files;
            try { files = Directory.GetFiles(CheckSupport.SpoolDir); }
            catch (Exception ex)
            {
                return R(CheckState.Unknown, "无法读取后台打印目录：" + ex.Message, "以管理员身份运行，或检查 spool\\PRINTERS 目录权限。", false, FixOption.ClearQueue);
            }
            if (files.Length == 0)
                return R(CheckState.Ok, "后台打印目录没有积压的作业文件。", "", false, FixOption.ClearQueue);
            List<string> names = new List<string>();
            for (int i = 0; i < files.Length && i < 5; i++) names.Add(Path.GetFileName(files[i]));
            string preview = string.Join("、", names.ToArray());
            string advice = options.ClearQueue
                ? "停止 Print Spooler，先把队列文件备份到修复快照，再清空目录并重启服务。"
                : "当前未勾选“清空打印队列”。确认这些作业已卡住后，勾选该选项再执行修复；工具会先备份文件。";
            return R(CheckState.Warning, "发现 " + files.Length + " 个队列文件（" + preview + (files.Length > 5 ? " 等" : "") + "），可能是卡住的打印作业。", advice, true, FixOption.ClearQueue);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            if (!options.ClearQueue) return FixOutcome.Skip("未启用“清空打印队列”选项。");
            if (!Directory.Exists(CheckSupport.SpoolDir)) return FixOutcome.NoChange("后台打印目录不存在，无需清空。");
            string[] files = Directory.GetFiles(CheckSupport.SpoolDir);
            if (files.Length == 0) return FixOutcome.NoChange("打印队列已经为空。");
            if (backup != null) backup.RecordService("Spooler");
            bool wasRunning = ServiceTools.IsRunning("Spooler");
            if (wasRunning) ServiceTools.Stop("Spooler", 20, true);
            int deleted = 0;
            try
            {
                if (backup != null) backup.BackupSpoolFiles(CheckSupport.SpoolDir);
                foreach (string file in files)
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                        deleted++;
                    }
                }
            }
            finally
            {
                if (wasRunning && !ServiceTools.IsRunning("Spooler")) ServiceTools.Start("Spooler", 20);
            }
            Log.Action("已备份并删除后台打印队列文件 " + deleted + " 个");
            return FixOutcome.ChangedNow("已备份并清空 " + deleted + " 个卡住的队列文件，Print Spooler 已重新启动。");
        }
    }

    public class SharedPrintersCheck : CheckBase
    {
        public override string Id { get { return "shared_printers"; } }
        public override string Category { get { return "共享配置"; } }
        public override string Title { get { return "本机共享打印机"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<PrinterInfo> printers;
            try { printers = PrinterService.GetPrinters(); }
            catch (Exception ex)
            {
                return R(CheckState.Info, "无法枚举本机打印机（打印服务可能未运行）：" + TextUtil.Truncate(ex.Message, 160), "先处理 Print Spooler 服务问题后重新诊断。", false, FixOption.None);
            }
            if (printers.Count == 0)
                return R(CheckState.Info, "本机没有安装打印机。若本机是客户端，可继续修复连接；若作为共享服务器，请先安装并共享打印机。", "在“打印机与共享”页安装/共享打印机，或到服务器端检查共享设置。", false, FixOption.None);
            List<string> shared = new List<string>();
            foreach (PrinterInfo p in printers) if (p.Shared) shared.Add(p.Name + "（" + (string.IsNullOrEmpty(p.ShareName) ? "未命名" : p.ShareName) + "）");
            if (shared.Count == 0)
                return R(CheckState.Info, "本机已安装 " + printers.Count + " 台打印机，但没有共享打印机。", "若本机作为打印服务器，请在“打印机与共享”页选择打印机并启用共享；客户端可忽略此项。", false, FixOption.None);
            return R(CheckState.Ok, "已共享 " + shared.Count + " 台打印机：" + string.Join("；", shared.ToArray()) + "。", "客户端使用 \\\\本机计算机名\\共享名 连接。", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            return FixOutcome.NoChange("共享哪台打印机需要人工选择，本项不做自动改动。");
        }
    }

    public class PrinterStatusCheck : CheckBase
    {
        public override string Id { get { return "printer_status"; } }
        public override string Category { get { return "设备状态"; } }
        public override string Title { get { return "打印机设备状态"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            List<PrinterInfo> printers;
            try { printers = PrinterService.GetPrinters(); }
            catch (Exception ex)
            {
                return R(CheckState.Info, "无法读取打印机状态：" + TextUtil.Truncate(ex.Message, 160), "先处理 Print Spooler 服务问题后重新诊断。", false, FixOption.None);
            }
            if (printers.Count == 0)
                return R(CheckState.Info, "没有可检查的打印机。", "", false, FixOption.None);
            List<string> bad = new List<string>();
            foreach (PrinterInfo p in printers)
            {
                string status = (p.Status ?? "").Trim();
                if (status.Length == 0) continue;
                if (status.Equals("Normal", StringComparison.OrdinalIgnoreCase) || status.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) continue;
                bad.Add(p.Name + "=" + status);
            }
            if (bad.Count > 0)
                return R(CheckState.Warning, "打印机报告非正常状态：" + string.Join("；", bad.ToArray()) + "。", "检查打印机电源、纸张、耗材、网线/USB 与 IP 地址；驱动异常时更新或重装厂商驱动，再清空卡住的队列。", false, FixOption.None);
            return R(CheckState.Ok, "已检查 " + printers.Count + " 台打印机的状态，均未报告错误（Unknown 视为驱动未上报）。", "", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            return FixOutcome.NoChange("设备离线、缺纸、卡纸、耗材或驱动故障需要人工检查，本项不做自动改动。");
        }
    }

    public class RecentErrorsCheck : CheckBase
    {
        public override string Id { get { return "recent_errors"; } }
        public override string Category { get { return "事件日志"; } }
        public override string Title { get { return "近期打印服务错误记录"; } }

        public override DiagnosticResult Diagnose(FixOptions options)
        {
            string script = @"
try {
  $events = @(Get-WinEvent -FilterHashtable @{LogName='Microsoft-Windows-PrintService/Admin'; Level=2; StartTime=(Get-Date).AddDays(-7)} -ErrorAction SilentlyContinue | Select-Object -First 3)
  foreach($e in $events){ __Emit @(@('PrintService', $e.TimeCreated.ToString('MM-dd HH:mm'), [string]$e.Id)) }
} catch { }
try {
  $events = @(Get-WinEvent -FilterHashtable @{LogName='Application'; ProviderName='Application Error'; StartTime=(Get-Date).AddDays(-7)} -ErrorAction SilentlyContinue | Where-Object { $_.Message -match 'spoolsv\.exe' } | Select-Object -First 3)
  foreach($e in $events){ __Emit @(@('spoolsv.exe 崩溃', $e.TimeCreated.ToString('MM-dd HH:mm'), [string]$e.Id)) }
} catch { }";
            List<string[]> rows;
            try { rows = Ps.Rows(script, 25000); }
            catch (Exception ex)
            {
                return R(CheckState.Info, "无法读取近期打印事件：" + TextUtil.Truncate(ex.Message, 160), "", false, FixOption.None);
            }
            if (rows.Count == 0)
                return R(CheckState.Ok, "最近 7 天未发现 PrintService 错误或 spoolsv.exe 崩溃记录。", "", false, FixOption.None);
            List<string> items = new List<string>();
            foreach (string[] r in rows)
            {
                if (r.Length >= 3) items.Add(r[1] + " " + r[0] + " (ID " + r[2] + ")");
            }
            return R(CheckState.Info, "最近 7 天发现 " + rows.Count + " 条打印服务错误/崩溃记录：" + string.Join("；", items.ToArray()) + "。", "若反复崩溃，请更新或重装打印驱动、清空卡住的队列，并检查系统更新。", false, FixOption.None);
        }

        public override FixOutcome Fix(FixOptions options, BackupManager backup)
        {
            return FixOutcome.NoChange("事件日志仅作为诊断参考，不直接修改。");
        }
    }
}
