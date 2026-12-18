using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace PrinterShareDoctor
{
    public static class PrinterService
    {
        public static List<PrinterInfo> GetPrinters()
        {
            string script = @"
$defaults=@()
try { $defaults=@(Get-CimInstance Win32_Printer -ErrorAction Stop | Where-Object { $_.Default -eq $true } | ForEach-Object { [string]$_.Name }) } catch { }
$printers = @(Get-Printer -ErrorAction Stop)
foreach($p in $printers){
  $isdef = if ($defaults -contains [string]$p.Name) { '1' } else { '0' }
  __Emit @(@([string]$p.Name, [string]$p.ShareName, [string]$p.PortName, [string]$p.DriverName, [string]$p.PrinterStatus, [string]$p.JobCount, [string]$p.Shared, $isdef))
}";
            List<string[]> rows = Ps.Rows(script, 30000);
            List<PrinterInfo> list = new List<PrinterInfo>();
            foreach (string[] r in rows)
            {
                if (r.Length < 8) continue;
                PrinterInfo p = new PrinterInfo();
                p.Name = r[0];
                p.ShareName = r[1];
                p.PortName = r[2];
                p.DriverName = r[3];
                p.Status = r[4];
                int jobs;
                int.TryParse(r[5], out jobs);
                p.JobCount = jobs;
                p.Shared = r[6].Equals("True", StringComparison.OrdinalIgnoreCase);
                p.IsDefault = r[7] == "1";
                list.Add(p);
            }
            list.Sort(delegate(PrinterInfo a, PrinterInfo b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return list;
        }

        public static PrinterInfo Find(List<PrinterInfo> printers, string name)
        {
            foreach (PrinterInfo p in printers) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public static string ValidateShareName(string name)
        {
            if (name == null) name = "";
            name = name.Trim();
            if (name.Length == 0) return "共享名不能为空";
            if (name.Length > 80) return "共享名长度需在 80 个字符以内";
            if (name.StartsWith(".") || name.EndsWith(".")) return "共享名不能以句点开头或结尾";
            if (name.IndexOfAny(new char[] { '\\', '/', '[', ']', ':', '|', '<', '>', '+', '=', ';', ',', '?', '*', '"' }) >= 0)
                return "共享名包含不允许的字符";
            return null;
        }

        public static string SetPrinterShare(string printerName, string shareName, BackupManager backup)
        {
            string error = ValidateShareName(shareName);
            if (error != null) throw new InvalidOperationException(error);
            if (backup != null) backup.RecordPrinter(printerName);
            string script = "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(printerName) + "')); "
                + "$s=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(shareName.Trim()) + "')); "
                + "Set-Printer -Name $n -Shared $true -ShareName $s -ErrorAction Stop | Out-Null";
            Ps.RunChecked(script, 30000);
            Log.Action("已共享打印机 " + printerName + " -> \\\\本机\\" + shareName.Trim());
            return "已启用共享，共享名为 " + shareName.Trim();
        }

        public const string UserWindowsKey = @"HKCU\Software\Microsoft\Windows NT\CurrentVersion\Windows";

        // 仅把状态正常且使用本地物理端口的打印队列视为可自动切换的候选；绝不自动改用网络共享、虚拟 PDF/XPS/Fax 队列。
        public static bool IsLocalPhysical(PrinterInfo p)
        {
            if (p == null) return false;
            string status = (p.Status ?? "").Trim();
            if (!status.Equals("Normal", StringComparison.OrdinalIgnoreCase) && !status.Equals("Idle", StringComparison.OrdinalIgnoreCase)) return false;
            string name = (p.Name ?? "").Trim();
            string driver = (p.DriverName ?? "").Trim();
            string virtualWords = "OneNote|Microsoft Print to PDF|Microsoft XPS|Root Print Queue|Send To OneNote|Fax|根打印队列";
            if (Regex.IsMatch(name + " " + driver, virtualWords, RegexOptions.IgnoreCase)) return false;
            string port = (p.PortName ?? "").Trim();
            if (port.Length == 0 || port.StartsWith("\\\\") || port.StartsWith("/") || port.IndexOf("://", StringComparison.Ordinal) >= 0) return false;
            if (Regex.IsMatch(port, @"^(PORTPROMPT|FILE|NUL|XPSPort|SHRFAX|Fax|Microsoft\.Office\.OneNote|IP_|WSD|TS\d+|HTTP)", RegexOptions.IgnoreCase)) return false;
            return Regex.IsMatch(port, "^(USB|LPT|COM|DOT4|IEEE1284)", RegexOptions.IgnoreCase);
        }

        public static List<PrinterInfo> GetDefaultCandidates(IEnumerable<PrinterInfo> printers)
        {
            List<PrinterInfo> list = new List<PrinterInfo>();
            if (printers == null) return list;
            foreach (PrinterInfo p in printers)
            {
                if (p.IsDefault) continue;
                if (IsLocalPhysical(p)) list.Add(p);
            }
            list.Sort(delegate(PrinterInfo a, PrinterInfo b)
            {
                int jobs = a.JobCount.CompareTo(b.JobCount);
                if (jobs != 0) return jobs;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return list;
        }

        public static string SetDefault(string printerName, BackupManager backup)
        {
            if (string.IsNullOrWhiteSpace(printerName)) throw new InvalidOperationException("未指定默认打印机");
            if (backup != null) backup.RecordRegistryValue(UserWindowsKey, "Device");
            string script = "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(printerName) + "')); "
                + "$p = Get-CimInstance Win32_Printer -ErrorAction Stop | Where-Object { $_.Name -eq $n } | Select-Object -First 1; "
                + "if (-not $p) { throw ('未找到打印机: ' + $n) }; "
                + "Invoke-CimMethod -InputObject $p -MethodName SetDefaultPrinter -ErrorAction Stop | Out-Null";
            Ps.RunChecked(script, 30000);
            Log.Action("已设置默认打印机: " + printerName);
            return "已将 " + printerName + " 设为默认打印机";
        }

        public static string ClearQueue(string printerName, BackupManager backup)
        {
            if (backup != null)
            {
                backup.RecordService("Spooler");
                string spoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "PRINTERS");
                try { backup.BackupSpoolFiles(spoolDir); } catch (Exception ex) { Log.Warn("备份队列文件失败: " + ex.Message); }
            }
            string script = "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(printerName) + "')); "
                + "$jobs = @(Get-PrintJob -PrinterName $n -ErrorAction Stop); "
                + "foreach ($j in $jobs) { Remove-PrintJob -InputObject $j -ErrorAction Stop }; "
                + "__Emit @(@([string]$jobs.Count))";
            List<string[]> rows = Ps.Rows(script, 30000);
            string output = (rows.Count > 0 && rows[0].Length > 0) ? rows[0][0].Trim() : "";
            int count;
            if (!int.TryParse(output, out count)) throw new InvalidOperationException("无法读取已删除的打印作业数量");
            Log.Action("打印队列 " + printerName + " 已删除 " + count + " 个作业");
            return count == 0 ? "当前没有打印作业" : "已删除 " + count + " 个打印作业";
        }

        public static string AddConnection(string uncPath)
        {
            string script = "$u=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(uncPath) + "')); "
                + "Add-Printer -ConnectionName $u -ErrorAction Stop | Out-Null";
            Ps.RunChecked(script, 45000);
            Log.Action("已添加网络打印机连接: " + uncPath);
            return "已添加连接 " + uncPath;
        }

        public static bool IsValidUnc(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string s = text.Trim();
            if (!s.StartsWith(@"\\")) return false;
            string[] parts = s.Substring(2).Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2) return false;
            if (parts[0].Length == 0 || parts[1].Length == 0) return false;
            return ValidateShareName(parts[1]) == null;
        }

        public static string GetUncHost(string uncPath)
        {
            if (!IsValidUnc(uncPath)) return "";
            string[] parts = uncPath.Trim().Substring(2).Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            return parts[0];
        }

        public static bool TestTcpPort(string host, int port, int timeoutMs)
        {
            try
            {
                IPAddress[] addresses = Dns.GetHostAddresses(host);
                int tried = 0;
                foreach (IPAddress address in addresses)
                {
                    if (address.AddressFamily != AddressFamily.InterNetwork && address.AddressFamily != AddressFamily.InterNetworkV6) continue;
                    tried++;
                    TcpClient client = new TcpClient(address.AddressFamily);
                    try
                    {
                        IAsyncResult ar = client.BeginConnect(address, port, null, null);
                        if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) continue;
                        client.EndConnect(ar);
                        return true;
                    }
                    catch
                    {
                    }
                    finally
                    {
                        client.Close();
                    }
                    if (tried >= 3) break;
                }
            }
            catch
            {
            }
            return false;
        }
    }
}
