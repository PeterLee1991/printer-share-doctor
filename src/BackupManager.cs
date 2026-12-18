using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace PrinterShareDoctor
{
    public class BackupSnapshotInfo
    {
        public string Name;
        public string Path;
        public DateTime Time;
        public int RegistryCount;
        public int ServiceCount;
        public int NetworkCount;
        public int PrinterCount;
        public int QueueCount;
        public int FirewallCount;

        public int TotalCount
        {
            get { return RegistryCount + ServiceCount + NetworkCount + PrinterCount + QueueCount + FirewallCount; }
        }

        public string Summary
        {
            get
            {
                List<string> parts = new List<string>();
                if (RegistryCount > 0) parts.Add("注册表 " + RegistryCount);
                if (ServiceCount > 0) parts.Add("服务 " + ServiceCount);
                if (NetworkCount > 0) parts.Add("网络 " + NetworkCount);
                if (PrinterCount > 0) parts.Add("打印机 " + PrinterCount);
                if (QueueCount > 0) parts.Add("队列文件 " + QueueCount);
                if (FirewallCount > 0) parts.Add("防火墙规则 " + FirewallCount);
                if (parts.Count == 0) return "无记录";
                return string.Join("，", parts.ToArray());
            }
        }
    }

    public class BackupSnapshot
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        public string Dir;
        public string ManifestPath;
        private readonly HashSet<string> registryDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> serviceDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> networkDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> printerDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> queueDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> firewallDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private int queueIndex;

        public BackupSnapshot(string dir)
        {
            Dir = dir;
            ManifestPath = Path.Combine(dir, "manifest.txt");
            Directory.CreateDirectory(dir);
            if (!File.Exists(ManifestPath)) File.WriteAllText(ManifestPath, "", Utf8);
        }

        public static BackupSnapshot CreateNew()
        {
            Directory.CreateDirectory(AppPaths.BackupRoot);
            string name = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string dir = Path.Combine(AppPaths.BackupRoot, name);
            int suffix = 1;
            while (Directory.Exists(dir))
            {
                dir = Path.Combine(AppPaths.BackupRoot, name + "-" + suffix);
                suffix++;
            }
            return new BackupSnapshot(dir);
        }

        public static BackupSnapshot Load(string dir)
        {
            return new BackupSnapshot(dir);
        }

        private void Append(string line)
        {
            File.AppendAllText(ManifestPath, line + Environment.NewLine, Utf8);
        }

        public void RecordRegistryValue(string keyPath, string valueName)
        {
            string dedup = keyPath + "\u0000" + valueName;
            if (registryDone.Contains(dedup)) return;
            registryDone.Add(dedup);
            RegReadResult current = Reg.Read(keyPath, valueName);
            string exists = "0";
            string kind = "";
            string valueB64 = "";
            if (current.Exists)
            {
                exists = "1";
                kind = current.Kind.ToString();
                string serialized = SerializeRegistryValue(current.Kind, current.Value);
                valueB64 = Ps.B64(serialized);
            }
            Append("REG|" + Ps.B64(keyPath) + "|" + Ps.B64(valueName) + "|" + exists + "|" + kind + "|" + valueB64);
            Log.Info("备份注册表值: " + keyPath + "\\" + valueName);
        }

        public void RecordService(string serviceName)
        {
            if (serviceDone.Contains(serviceName)) return;
            if (!ServiceTools.IsInstalled(serviceName)) return;
            serviceDone.Add(serviceName);
            int startType = ServiceTools.GetStartType(serviceName);
            bool running = ServiceTools.IsRunning(serviceName);
            Append("SVC|" + Ps.B64(serviceName) + "|" + startType + "|" + (running ? "1" : "0"));
            Log.Info("备份服务状态: " + serviceName + " (启动类型=" + startType + ", 运行=" + running + ")");
        }

        // 只记录规则是否存在及启用状态。修复只会新建本工具命名的规则，或启用原有规则；回滚可据此删除/停用。
        public void RecordFirewallRule(string ruleName)
        {
            if (firewallDone.Contains(ruleName)) return;
            firewallDone.Add(ruleName);
            FirewallRuleState state = FirewallRuleTools.GetRuleState(ruleName);
            if (state.QueryFailed) throw new InvalidOperationException("无法读取防火墙规则备份状态：" + ruleName);
            Append("FW|" + Ps.B64(ruleName) + "|" + (state.Exists ? "1" : "0") + "|" + (state.Enabled ? "1" : "0"));
            Log.Info("备份防火墙规则: " + ruleName + " (存在=" + state.Exists + ", 启用=" + state.Enabled + ")");
        }

        public void RecordNetworkProfile(int interfaceIndex)
        {
            string key = interfaceIndex.ToString();
            if (networkDone.Contains(key)) return;
            networkDone.Add(key);
            string script = "$p = Get-NetConnectionProfile -InterfaceIndex " + interfaceIndex + " -ErrorAction Stop; "
                + "__Emit @(@([string]$p.InterfaceIndex, [string]$p.NetworkCategory, [string]$p.Name))";
            List<string[]> rows = Ps.Rows(script, 15000);
            if (rows.Count == 0) return;
            Append("NET|" + interfaceIndex + "|" + Ps.B64(rows[0][1]));
            Log.Info("备份网络配置: 接口 " + interfaceIndex + " (" + rows[0][2] + ") = " + rows[0][1]);
        }

        public void RecordPrinter(string printerName)
        {
            if (printerDone.Contains(printerName)) return;
            printerDone.Add(printerName);
            string script = "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(printerName) + "')); "
                + "$p = Get-Printer -Name $n -ErrorAction Stop; "
                + "$s = ''; if ($p.ShareName) { $s = [string]$p.ShareName }; "
                + "__Emit @(@([string]$p.Shared, $s))";
            List<string[]> rows = Ps.Rows(script, 15000);
            string shared = "0";
            string share = "";
            if (rows.Count > 0)
            {
                shared = rows[0][0] == "True" ? "1" : "0";
                share = rows[0][1];
            }
            Append("PRINTER|" + Ps.B64(printerName) + "|" + shared + "|" + Ps.B64(share));
            Log.Info("备份打印机共享: " + printerName + " (共享=" + shared + ", 共享名=" + share + ")");
        }

        public void BackupSpoolFiles(string spoolDir)
        {
            if (!Directory.Exists(spoolDir)) return;
            RecordService("Spooler");
            string[] files = Directory.GetFiles(spoolDir);
            string queueDir = Path.Combine(Dir, "queue");
            Directory.CreateDirectory(queueDir);
            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (queueDone.Contains(name)) continue;
                queueDone.Add(name);
                queueIndex++;
                string stored = queueIndex.ToString("000") + "_" + name;
                string relative = Path.Combine("queue", stored);
                File.Copy(file, Path.Combine(Dir, relative), true);
                Append("QUEUE|" + Ps.B64(name) + "|" + Ps.B64(relative));
                Log.Info("备份队列文件: " + name + " -> " + relative);
            }
        }

        private static string SerializeRegistryValue(RegistryValueKind kind, object value)
        {
            if (value == null) return "";
            switch (kind)
            {
                case RegistryValueKind.DWord: return Convert.ToInt32(value).ToString();
                case RegistryValueKind.QWord: return Convert.ToInt64(value).ToString();
                case RegistryValueKind.Binary: return Convert.ToBase64String((byte[])value);
                case RegistryValueKind.MultiString: return string.Join("\n", (string[])value);
                default: return Convert.ToString(value);
            }
        }

        private static object DeserializeRegistryValue(RegistryValueKind kind, string text)
        {
            switch (kind)
            {
                case RegistryValueKind.DWord: return Convert.ToInt32(text);
                case RegistryValueKind.QWord: return Convert.ToInt64(text);
                case RegistryValueKind.Binary: return Convert.FromBase64String(text);
                case RegistryValueKind.MultiString: return text.Length == 0 ? new string[0] : text.Split('\n');
                default: return text;
            }
        }

        public List<string> LoadLines()
        {
            List<string> result = new List<string>();
            if (!File.Exists(ManifestPath)) return result;
            foreach (string raw in File.ReadAllLines(ManifestPath, Utf8))
            {
                string line = raw.Trim();
                if (line.Length > 0) result.Add(line);
            }
            return result;
        }

        public static BackupSnapshotInfo ReadInfo(string dir)
        {
            BackupSnapshotInfo info = new BackupSnapshotInfo();
            info.Path = dir;
            info.Name = Path.GetFileName(dir);
            info.Time = Directory.GetCreationTime(dir);
            DateTime parsed;
            if (DateTime.TryParseExact(info.Name.Substring(0, Math.Min(19, info.Name.Length)), "yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out parsed))
                info.Time = parsed;
            string manifest = Path.Combine(dir, "manifest.txt");
            if (File.Exists(manifest))
            {
                foreach (string raw in File.ReadAllLines(manifest, Utf8))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("REG|")) info.RegistryCount++;
                    else if (line.StartsWith("SVC|")) info.ServiceCount++;
                    else if (line.StartsWith("NET|")) info.NetworkCount++;
                    else if (line.StartsWith("PRINTER|")) info.PrinterCount++;
                    else if (line.StartsWith("QUEUE|")) info.QueueCount++;
                    else if (line.StartsWith("FW|")) info.FirewallCount++;
                }
            }
            return info;
        }

        public string Rollback()
        {
            List<string> lines = LoadLines();
            List<string> errors = new List<string>();
            List<string> done = new List<string>();
            bool hasPrinter = false;
            bool hasQueue = false;
            bool spoolerRecordedRunning = true;
            bool spoolerRecorded = false;
            int spoolerStart = -1;
            foreach (string line in lines)
            {
                if (line.StartsWith("PRINTER|")) hasPrinter = true;
                if (line.StartsWith("QUEUE|")) hasQueue = true;
                if (line.StartsWith("SVC|"))
                {
                    string[] p = line.Split('|');
                    if (p.Length >= 4 && Ps.DecodeB64(p[1]).Equals("Spooler", StringComparison.OrdinalIgnoreCase))
                    {
                        spoolerRecorded = true;
                        spoolerRecordedRunning = p[3] == "1";
                        int.TryParse(p[2], out spoolerStart);
                    }
                }
            }

            bool spoolerStoppedByUs = false;
            bool spoolerInstalled = ServiceTools.IsInstalled("Spooler");
            if (spoolerInstalled && hasQueue)
            {
                try
                {
                    if (ServiceTools.IsRunning("Spooler"))
                    {
                        ServiceTools.Stop("Spooler", 20, true);
                        spoolerStoppedByUs = true;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add("停止打印服务: " + ex.Message);
                }
            }

            // 1. Restore registry values.
            foreach (string line in lines)
            {
                if (!line.StartsWith("REG|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 6) continue;
                try
                {
                    string keyPath = Ps.DecodeB64(p[1]);
                    string valueName = Ps.DecodeB64(p[2]);
                    bool existed = p[3] == "1";
                    RegistryHive regHive;
                    string regSubKey;
                    Reg.SplitKeyPath(keyPath, out regHive, out regSubKey);
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(regHive, Reg.View))
                    {
                        if (!existed)
                        {
                            using (RegistryKey key = baseKey.OpenSubKey(regSubKey, true))
                            {
                                if (key != null) key.DeleteValue(valueName, false);
                            }
                        }
                        else
                        {
                            RegistryValueKind kind = (RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), p[4]);
                            object value = DeserializeRegistryValue(kind, Ps.DecodeB64(p[5]));
                            using (RegistryKey key = baseKey.CreateSubKey(regSubKey))
                            {
                                key.SetValue(valueName, value, kind);
                            }
                        }
                    }
                    done.Add("注册表 " + Reg.DisplayPath(keyPath) + "\\" + valueName);
                    Log.Action("回滚注册表: " + Reg.DisplayPath(keyPath) + "\\" + valueName);
                }
                catch (Exception ex)
                {
                    errors.Add("注册表回滚: " + ex.Message);
                }
            }

            // 1b. Restore firewall rules: delete rules we created, otherwise restore Enabled state.
            foreach (string line in lines)
            {
                if (!line.StartsWith("FW|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 4) continue;
                try
                {
                    string ruleName = Ps.DecodeB64(p[1]);
                    FirewallRuleTools.RestoreRule(ruleName, p[2] == "1", p[3] == "1");
                    done.Add("防火墙规则 " + ruleName);
                    Log.Action("回滚防火墙规则: " + ruleName);
                }
                catch (Exception ex)
                {
                    errors.Add("防火墙规则回滚: " + ex.Message);
                }
            }

            // 2. Restore service start types and non-spooler running states.
            foreach (string line in lines)
            {
                if (!line.StartsWith("SVC|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 4) continue;
                try
                {
                    string name = Ps.DecodeB64(p[1]);
                    int start = int.Parse(p[2]);
                    bool running = p[3] == "1";
                    if (name.Equals("Spooler", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!ServiceTools.IsInstalled(name)) continue;
                    string mode = start == 2 ? "auto" : (start == 3 ? "demand" : (start == 4 ? "disabled" : ""));
                    if (mode.Length > 0) ServiceTools.SetStartType(name, mode, null);
                    if (running && !ServiceTools.IsRunning(name)) ServiceTools.Start(name, 20);
                    if (!running && ServiceTools.IsRunning(name)) ServiceTools.Stop(name, 15, false);
                    done.Add("服务 " + name);
                    Log.Action("回滚服务: " + name);
                }
                catch (Exception ex)
                {
                    errors.Add("服务回滚: " + ex.Message);
                }
            }

            // 3. Restore network profile categories.
            foreach (string line in lines)
            {
                if (!line.StartsWith("NET|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 3) continue;
                try
                {
                    int index = int.Parse(p[1]);
                    string category = Ps.DecodeB64(p[2]);
                    if (category == "Private" || category == "Public")
                    {
                        string script = "Set-NetConnectionProfile -InterfaceIndex " + index + " -NetworkCategory " + category + " -ErrorAction Stop";
                        Ps.RunChecked(script, 20000);
                    }
                    done.Add("网络接口 " + index);
                    Log.Action("回滚网络配置: 接口 " + index + " -> " + category);
                }
                catch (Exception ex)
                {
                    errors.Add("网络回滚: " + ex.Message);
                }
            }

            // 4. Restore queued spool files.
            string spoolDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "spool", "PRINTERS");
            foreach (string line in lines)
            {
                if (!line.StartsWith("QUEUE|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 3) continue;
                try
                {
                    string originalName = Ps.DecodeB64(p[1]);
                    string relative = Ps.DecodeB64(p[2]);
                    string source = Path.Combine(Dir, relative);
                    Directory.CreateDirectory(spoolDir);
                    File.Copy(source, Path.Combine(spoolDir, originalName), true);
                    done.Add("队列文件 " + originalName);
                    Log.Action("恢复队列文件: " + originalName);
                }
                catch (Exception ex)
                {
                    errors.Add("队列文件回滚: " + ex.Message);
                }
            }

            // 5. Restore Spooler start type and make it available for printer rollback.
            if (spoolerInstalled)
            {
                try
                {
                    string mode = spoolerStart == 2 ? "auto" : (spoolerStart == 3 ? "demand" : (spoolerStart == 4 ? "disabled" : ""));
                    if (mode.Length > 0) ServiceTools.SetStartType("Spooler", mode, null);
                    if ((hasPrinter || spoolerStoppedByUs) && spoolerStart != 4)
                    {
                        if (!ServiceTools.IsRunning("Spooler")) ServiceTools.Start("Spooler", 20);
                    }
                }
                catch (Exception ex)
                {
                    errors.Add("恢复打印服务: " + ex.Message);
                }
            }

            // 6. Restore printer sharing state.
            foreach (string line in lines)
            {
                if (!line.StartsWith("PRINTER|")) continue;
                string[] p = line.Split('|');
                if (p.Length < 4) continue;
                try
                {
                    string nameB64 = p[1];
                    bool shared = p[2] == "1";
                    string share = Ps.DecodeB64(p[3]);
                    string script = "$n=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + nameB64 + "')); "
                        + "$s=[Text.Encoding]::UTF8.GetString([Convert]::FromBase64String('" + Ps.B64(share) + "')); "
                        + "if (" + (shared ? "$true" : "$false") + ") { if ($s) { Set-Printer -Name $n -Shared $true -ShareName $s -ErrorAction Stop } else { Set-Printer -Name $n -Shared $true -ErrorAction Stop } } "
                        + "else { Set-Printer -Name $n -Shared $false -ErrorAction Stop }";
                    Ps.RunChecked(script, 20000);
                    done.Add("打印机 " + Ps.DecodeB64(nameB64));
                    Log.Action("回滚打印机共享: " + Ps.DecodeB64(nameB64));
                }
                catch (Exception ex)
                {
                    errors.Add("打印机回滚: " + ex.Message);
                }
            }

            // 7. Restore final Spooler running state.
            if (spoolerInstalled && (spoolerRecorded || spoolerStoppedByUs))
            {
                try
                {
                    bool shouldRun = spoolerRecorded ? spoolerRecordedRunning : true;
                    if (shouldRun && !ServiceTools.IsRunning("Spooler") && spoolerStart != 4)
                        ServiceTools.Start("Spooler", 20);
                    else if (!shouldRun && ServiceTools.IsRunning("Spooler"))
                        ServiceTools.Stop("Spooler", 20, true);
                    else if (!spoolerRecordedRunning && spoolerRecorded && ServiceTools.IsRunning("Spooler"))
                        ServiceTools.Stop("Spooler", 20, true);
                }
                catch (Exception ex)
                {
                    errors.Add("恢复打印服务状态: " + ex.Message);
                }
            }

            if (errors.Count == 0)
            {
                Log.Action("回滚完成: " + Dir);
                return "已回滚 " + done.Count + " 项修改。" + (done.Count > 0 ? " " + string.Join("；", done.ToArray()) : "");
            }
            Log.Warn("回滚完成但有 " + errors.Count + " 个问题: " + string.Join("；", errors.ToArray()));
            return "回滚完成 " + done.Count + " 项，另有 " + errors.Count + " 项出现问题: " + string.Join("；", errors.ToArray());
        }
    }

    public class BackupManager
    {
        private BackupSnapshot current;

        public string SnapshotDir
        {
            get { return current == null ? null : current.Dir; }
        }

        public BackupSnapshot Ensure()
        {
            if (current == null)
            {
                current = BackupSnapshot.CreateNew();
                Log.Info("创建修复快照: " + current.Dir);
            }
            return current;
        }

        public void RecordRegistryValue(string keyPath, string valueName)
        {
            Ensure().RecordRegistryValue(keyPath, valueName);
        }

        public void RecordService(string serviceName)
        {
            Ensure().RecordService(serviceName);
        }

        public void RecordFirewallRule(string ruleName)
        {
            Ensure().RecordFirewallRule(ruleName);
        }

        public void RecordNetworkProfile(int interfaceIndex)
        {
            Ensure().RecordNetworkProfile(interfaceIndex);
        }

        public void RecordPrinter(string printerName)
        {
            Ensure().RecordPrinter(printerName);
        }

        public void BackupSpoolFiles(string spoolDir)
        {
            Ensure().BackupSpoolFiles(spoolDir);
        }

        public static List<BackupSnapshotInfo> ListSnapshots()
        {
            List<BackupSnapshotInfo> list = new List<BackupSnapshotInfo>();
            try
            {
                Directory.CreateDirectory(AppPaths.BackupRoot);
                foreach (string dir in Directory.GetDirectories(AppPaths.BackupRoot))
                {
                    if (File.Exists(Path.Combine(dir, "manifest.txt"))) list.Add(BackupSnapshot.ReadInfo(dir));
                }
            }
            catch
            {
            }
            list.Sort(delegate(BackupSnapshotInfo a, BackupSnapshotInfo b) { return b.Time.CompareTo(a.Time); });
            return list;
        }

        public static string RollbackSnapshot(string dir)
        {
            if (!Directory.Exists(dir)) throw new InvalidOperationException("快照目录不存在: " + dir);
            BackupSnapshot snapshot = BackupSnapshot.Load(dir);
            return snapshot.Rollback();
        }
    }
}
