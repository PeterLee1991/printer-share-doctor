using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace PrinterShareDoctor
{
    public static class AppPaths
    {
        private static string root;
        private static readonly object Sync = new object();

        public static string Root
        {
            get
            {
                Ensure();
                return root;
            }
        }

        public static string BackupRoot { get { return Path.Combine(Root, "backups"); } }
        public static string LogRoot { get { return Path.Combine(Root, "logs"); } }

        private static string ProbeDirectory(string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate)) return null;
            try
            {
                Directory.CreateDirectory(candidate);
                string probe = Path.Combine(candidate, ".write-probe-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                Directory.CreateDirectory(Path.Combine(candidate, "logs"));
                Directory.CreateDirectory(Path.Combine(candidate, "backups"));
                return candidate;
            }
            catch
            {
                return null;
            }
        }

        public static void Ensure()
        {
            if (root != null) return;
            lock (Sync)
            {
                if (root != null) return;
                List<string> candidates = new List<string>();
                string overrideDir = Environment.GetEnvironmentVariable("PRINTER_SHARE_DOCTOR_HOME");
                if (!string.IsNullOrWhiteSpace(overrideDir)) candidates.Add(overrideDir.Trim());
                string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                if (common.Length > 0) candidates.Add(Path.Combine(common, "PrinterShareDoctor"));
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (local.Length > 0) candidates.Add(Path.Combine(local, "PrinterShareDoctor"));
                try
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    if (!string.IsNullOrEmpty(baseDir)) candidates.Add(Path.Combine(baseDir, "data"));
                }
                catch { }
                try { candidates.Add(Path.Combine(Environment.CurrentDirectory, ".printer-share-doctor-data")); } catch { }
                try { candidates.Add(Path.Combine(Path.GetTempPath(), "PrinterShareDoctor")); } catch { }
                foreach (string candidate in candidates)
                {
                    string good = ProbeDirectory(candidate);
                    if (good != null)
                    {
                        root = good;
                        return;
                    }
                }
                throw new InvalidOperationException("无法创建数据目录，请设置环境变量 PRINTER_SHARE_DOCTOR_HOME 指向可写目录。");
            }
        }
    }

    public static class Log
    {
        private static readonly object Sync = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        public static event Action<string> LineAdded;

        public static void Info(string message) { Write("INFO", message); }
        public static void Warn(string message) { Write("WARN", message); }
        public static void Error(string message) { Write("ERROR", message); }
        public static void Action(string message) { Write("FIX ", message); }

        private static void Write(string level, string message)
        {
            if (message == null) message = "";
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] [" + level + "] " + message;
            lock (Sync)
            {
                try
                {
                    string file = Path.Combine(AppPaths.LogRoot, "app-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                    File.AppendAllText(file, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] [" + level + "] " + message + Environment.NewLine, Utf8);
                }
                catch
                {
                }
            }
            Action<string> handler = LineAdded;
            if (handler != null)
            {
                try { handler(line); }
                catch { }
            }
        }
    }

    public class ProcResult
    {
        public int ExitCode;
        public string Out = "";
        public string Err = "";
        public bool TimedOut;

        public string Combined
        {
            get
            {
                string text = (Out ?? "").Trim();
                string err = (Err ?? "").Trim();
                if (text.Length > 0 && err.Length > 0) return text + Environment.NewLine + err;
                return text.Length > 0 ? text : err;
            }
        }
    }

    public static class Proc
    {
        public static ProcResult Run(string fileName, string arguments, int timeoutMs, Encoding encoding)
        {
            if (encoding == null) encoding = Encoding.Default;
            ProcResult result = new ProcResult();
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.RedirectStandardInput = false;
            psi.StandardOutputEncoding = encoding;
            psi.StandardErrorEncoding = encoding;
            Process p = new Process();
            p.StartInfo = psi;
            try
            {
                p.Start();
                Task<string> outTask = p.StandardOutput.ReadToEndAsync();
                Task<string> errTask = p.StandardError.ReadToEndAsync();
                bool exited = p.WaitForExit(timeoutMs);
                if (!exited)
                {
                    result.TimedOut = true;
                    try { p.Kill(); } catch { }
                    try { p.WaitForExit(3000); } catch { }
                }
                try
                {
                    Task.WaitAll(new Task[] { outTask, errTask }, 5000);
                    result.Out = outTask.IsCompleted ? outTask.Result : "";
                    result.Err = errTask.IsCompleted ? errTask.Result : "";
                }
                catch
                {
                }
                result.ExitCode = exited ? p.ExitCode : -1;
            }
            catch (Exception ex)
            {
                result.ExitCode = -1;
                result.Err = ex.Message;
            }
            finally
            {
                p.Dispose();
            }
            return result;
        }
    }
    public static class Ps
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly object NoiseSync = new object();
        private static readonly HashSet<string> LoggedNoise = new HashSet<string>(StringComparer.Ordinal);

        private class FramedRun
        {
            public ProcResult Proc;
            public string RowMarker;
            public string EndMarker;
            public bool Completed;
            public string FrameError;
            public readonly List<string[]> Rows = new List<string[]>();
            public readonly List<string> Noise = new List<string>();
        }

        public static string B64(string value)
        {
            if (value == null) value = "";
            return Convert.ToBase64String(Utf8NoBom.GetBytes(value));
        }

        public static string DecodeB64(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return Utf8NoBom.GetString(Convert.FromBase64String(value));
        }

        private static string PowerShellPath()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
            if (File.Exists(path)) return path;
            return "powershell.exe";
        }

        private static string BuildFullScript(string script, string rowMarker, string endMarker)
        {
            string prelude = "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; "
                + "$__utf8=New-Object System.Text.UTF8Encoding($false); [Console]::OutputEncoding=$__utf8; "
                + "$__psdRowMarker='" + rowMarker + "'; $__psdEndMarker='" + endMarker + "'; "
                + "function __EmitRowInternal { param($Fields) $parts=@(); foreach($v in @($Fields)){ if($null -eq $v){$v=''}; "
                + "$parts += [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes([string]$v)) }; [Console]::Out.WriteLine($__psdRowMarker + ($parts -join '|')) }; "
                + "function __Emit { param($Rows) if(@($Rows).Count -eq 0){ return }; $flat=$true; foreach($x in @($Rows)){ if(($x -is [System.Collections.IEnumerable]) -and ($x -isnot [string])){ $flat=$false; break } }; "
                + "if($flat){ __EmitRowInternal $Rows } else { foreach($r in $Rows){ __EmitRowInternal $r } } }; ";
            return prelude + script + "\n[Console]::Out.WriteLine($__psdEndMarker);\n";
        }

        private static FramedRun ExecuteFramed(string script, int timeoutMs)
        {
            string token = Guid.NewGuid().ToString("N");
            FramedRun run = new FramedRun();
            run.RowMarker = "__PSD_ROW_" + token + "__";
            run.EndMarker = "__PSD_END_" + token + "__";
            string full = BuildFullScript(script == null ? "" : script, run.RowMarker, run.EndMarker);
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(full));
            string args = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded;
            run.Proc = Proc.Run(PowerShellPath(), args, timeoutMs, Encoding.UTF8);
            ParseFramedOutput(run.Proc.Out ?? "", run);
            return run;
        }

        private static int FindPayloadEnd(string output, int start, FramedRun run)
        {
            int best = output.Length;
            int cr = output.IndexOf('\r', start);
            if (cr >= 0 && cr < best) best = cr;
            int lf = output.IndexOf('\n', start);
            if (lf >= 0 && lf < best) best = lf;
            int nextRow = output.IndexOf(run.RowMarker, start, StringComparison.Ordinal);
            if (nextRow >= 0 && nextRow < best) best = nextRow;
            int nextEnd = output.IndexOf(run.EndMarker, start, StringComparison.Ordinal);
            if (nextEnd >= 0 && nextEnd < best) best = nextEnd;
            return best;
        }

        private static void ParseFramedOutput(string output, FramedRun run)
        {
            int pos = 0;
            while (pos <= output.Length)
            {
                int rowIndex = output.IndexOf(run.RowMarker, pos, StringComparison.Ordinal);
                int endIndex = output.IndexOf(run.EndMarker, pos, StringComparison.Ordinal);
                if (rowIndex < 0 && endIndex < 0)
                {
                    AddNoiseText(run.Noise, output.Substring(pos), 8);
                    break;
                }
                bool rowFirst = rowIndex >= 0 && (endIndex < 0 || rowIndex < endIndex);
                int markerIndex = rowFirst ? rowIndex : endIndex;
                if (markerIndex > pos) AddNoiseText(run.Noise, output.Substring(pos, markerIndex - pos), 8);
                if (!rowFirst)
                {
                    run.Completed = true;
                    int after = endIndex + run.EndMarker.Length;
                    if (after < output.Length) AddNoiseText(run.Noise, output.Substring(after), 8);
                    break;
                }
                int payloadStart = rowIndex + run.RowMarker.Length;
                int term = FindPayloadEnd(output, payloadStart, run);
                string payload = output.Substring(payloadStart, term - payloadStart).Trim();
                if (run.FrameError == null) ParseRowPayload(run, payload);
                pos = term;
                if (pos >= output.Length) break;
            }
        }

        private static bool IsCanonicalBase64(string value)
        {
            if (value == null) return false;
            if (value.Length == 0) return true;
            if ((value.Length % 4) != 0) return false;
            int coreLen = value.Length;
            if (coreLen >= 2 && value[coreLen - 1] == '=' && value[coreLen - 2] == '=') coreLen -= 2;
            else if (coreLen >= 1 && value[coreLen - 1] == '=') coreLen -= 1;
            if (coreLen == 0) return false;
            for (int i = 0; i < coreLen; i++)
            {
                char c = value[i];
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/';
                if (!ok) return false;
            }
            return true;
        }

        private static void ParseRowPayload(FramedRun run, string payload)
        {
            if (payload.Length == 0)
            {
                run.Rows.Add(new string[] { "" });
                return;
            }
            string[] parts = payload.Split('|');
            string[] row = new string[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                string field = parts[i];
                if (!IsCanonicalBase64(field))
                {
                    run.FrameError = "第 " + (run.Rows.Count + 1) + " 行第 " + (i + 1) + " 列不是有效的 Base64 数据";
                    return;
                }
                try { row[i] = Utf8NoBom.GetString(Convert.FromBase64String(field)); }
                catch (Exception)
                {
                    run.FrameError = "第 " + (run.Rows.Count + 1) + " 行第 " + (i + 1) + " 列 Base64 解码失败";
                    return;
                }
            }
            run.Rows.Add(row);
        }

        private static string ExtractClixmlStreams(string inner)
        {
            List<string> messages = new List<string>();
            MatchCollection matches = Regex.Matches(inner, "<S S=\"(?:warning|error|verbose|debug|information)\">(.*?)</S>", RegexOptions.Singleline);
            foreach (Match match in matches)
            {
                string value = match.Groups[1].Value;
                value = Regex.Replace(value, "_x([0-9A-Fa-f]{4})_", delegate(Match hex)
                {
                    try { return ((char)Convert.ToUInt16(hex.Groups[1].Value, 16)).ToString(); }
                    catch { return hex.Value; }
                });
                messages.Add(System.Net.WebUtility.HtmlDecode(value));
            }
            if (messages.Count == 0)
            {
                string plain = Regex.Replace(inner, "<[^>]+>", " ");
                return System.Net.WebUtility.HtmlDecode(plain);
            }
            return string.Join("\n", messages.ToArray());
        }

        private static string StripControl(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string cleaned = Regex.Replace(text, "\u001B\\[[0-9;?]*[ -/]*[@-~]", "");
            cleaned = Regex.Replace(cleaned, "<Objs\\b[^>]*>(.*?)</Objs>", delegate(Match match)
            {
                return "\n" + ExtractClixmlStreams(match.Groups[1].Value) + "\n";
            }, RegexOptions.Singleline);
            cleaned = cleaned.Replace("#< CLIXML", "\n");
            StringBuilder sb = new StringBuilder();
            foreach (char ch in cleaned)
            {
                if (ch == '\t') { sb.Append(' '); continue; }
                if (char.IsControl(ch)) { if (ch == '\r' || ch == '\n') sb.Append(ch); continue; }
                if (ch == '\uFEFF') continue;
                sb.Append(ch);
            }
            return sb.ToString();
        }

        private static void AddNoiseText(List<string> target, string raw, int cap)
        {
            if (string.IsNullOrEmpty(raw) || target.Count >= cap) return;
            string cleaned = StripControl(raw);
            string[] lines = cleaned.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string rawLine in lines)
            {
                if (target.Count >= cap) break;
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                line = TextUtil.Truncate(line, 240);
                if (!target.Contains(line)) target.Add(line);
            }
        }

        private static void LogNoise(FramedRun run)
        {
            List<string> hints = new List<string>(run.Noise);
            AddNoiseText(hints, run.Proc.Err ?? "", 8);
            List<string> fresh = new List<string>();
            lock (NoiseSync)
            {
                foreach (string hint in hints)
                {
                    if (LoggedNoise.Add(hint)) fresh.Add(hint);
                }
            }
            if (fresh.Count > 0)
                Log.Info("PowerShell 附加输出（非协议数据，已忽略）: " + string.Join("；", fresh.ToArray()));
        }

        private static string CleanRawText(string raw, int maxLines)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string cleaned = StripControl(raw);
            string[] lines = cleaned.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<string> useful = new List<string>();
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0) continue;
                line = TextUtil.Truncate(line, 300);
                useful.Add(line);
                if (useful.Count >= maxLines) break;
            }
            return string.Join(" | ", useful.ToArray());
        }

        private static string DescribeDetails(FramedRun run, bool includeStderr)
        {
            List<string> parts = new List<string>();
            if (includeStderr)
            {
                string err = CleanRawText(run.Proc.Err ?? "", 4);
                if (err.Length > 0) parts.Add("错误输出：" + err);
            }
            if (run.Noise.Count > 0) parts.Add("附加输出：" + string.Join("；", run.Noise.ToArray()));
            if (parts.Count == 0) return "";
            return "（" + string.Join("；", parts.ToArray()) + "）";
        }

        private static void ValidateFramedRun(FramedRun run, int timeoutMs)
        {
            if (run.Proc.TimedOut)
                throw new InvalidOperationException("PowerShell 命令执行超时（" + timeoutMs + " 毫秒）" + DescribeDetails(run, true));
            if (run.Proc.ExitCode != 0)
                throw new InvalidOperationException("PowerShell 命令执行失败（退出代码 " + run.Proc.ExitCode + "）" + DescribeDetails(run, true));
            if (!run.Completed)
                throw new InvalidOperationException("PowerShell 命令未正常完成（未收到结束标记）" + DescribeDetails(run, true));
            if (run.FrameError != null)
                throw new InvalidOperationException("PowerShell 返回数据帧损坏：" + run.FrameError + "；请重试，若持续出现请检查本机 Windows PowerShell 环境。");
        }

        public static void RunChecked(string script, int timeoutMs)
        {
            FramedRun run = ExecuteFramed(script, timeoutMs);
            ValidateFramedRun(run, timeoutMs);
            LogNoise(run);
        }

        public static List<string[]> Rows(string script, int timeoutMs)
        {
            FramedRun run = ExecuteFramed(script, timeoutMs);
            ValidateFramedRun(run, timeoutMs);
            LogNoise(run);
            return run.Rows;
        }
    }
    public class RegReadResult
    {
        public bool Exists;
        public RegistryValueKind Kind;
        public object Value;
    }

    public static class Reg
    {
        public static RegistryView View
        {
            get { return Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default; }
        }

        // 原有无前缀路径保持 HKLM；HKCU\ 前缀用于当前用户设置（例如默认打印机 Device）。
        public static void SplitKeyPath(string keyPath, out RegistryHive hive, out string subKey)
        {
            hive = RegistryHive.LocalMachine;
            subKey = keyPath ?? "";
            string p = subKey.TrimStart('\\');
            if (p.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase))
            {
                hive = RegistryHive.CurrentUser;
                subKey = p.Substring(5);
            }
            else if (p.StartsWith("HKEY_CURRENT_USER\\", StringComparison.OrdinalIgnoreCase))
            {
                hive = RegistryHive.CurrentUser;
                subKey = p.Substring(18);
            }
            else if (p.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase))
            {
                subKey = p.Substring(5);
            }
            else if (p.StartsWith("HKEY_LOCAL_MACHINE\\", StringComparison.OrdinalIgnoreCase))
            {
                subKey = p.Substring(19);
            }
        }

        public static string DisplayPath(string keyPath)
        {
            RegistryHive hive;
            string subKey;
            SplitKeyPath(keyPath, out hive, out subKey);
            return (hive == RegistryHive.CurrentUser ? "HKCU\\" : "HKLM\\") + subKey;
        }

        public static RegReadResult Read(string keyPath, string valueName)
        {
            RegReadResult result = new RegReadResult();
            try
            {
                RegistryHive hive;
                string subKey;
                SplitKeyPath(keyPath, out hive, out subKey);
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, View))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key == null) return result;
                    object raw = key.GetValue(valueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (raw == null)
                    {
                        result.Exists = false;
                        return result;
                    }
                    result.Exists = true;
                    result.Kind = key.GetValueKind(valueName);
                    result.Value = raw;
                }
            }
            catch
            {
                result.Exists = false;
            }
            return result;
        }

        public static int? ReadDword(string keyPath, string valueName)
        {
            RegReadResult r = Read(keyPath, valueName);
            if (!r.Exists || r.Value == null) return null;
            if (r.Kind == RegistryValueKind.DWord)
            {
                try { return Convert.ToInt32(r.Value); } catch { return null; }
            }
            if (r.Kind == RegistryValueKind.QWord)
            {
                try { return Convert.ToInt32(r.Value); } catch { return null; }
            }
            return null;
        }

        public static bool KeyExists(string keyPath)
        {
            try
            {
                RegistryHive hive;
                string subKey;
                SplitKeyPath(keyPath, out hive, out subKey);
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, View))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, false))
                {
                    return key != null;
                }
            }
            catch { return false; }
        }

        public static bool SetDword(string keyPath, string valueName, int value, BackupManager backup)
        {
            int? current = ReadDword(keyPath, valueName);
            if (current.HasValue && current.Value == value) return false;
            RegReadResult existing = Read(keyPath, valueName);
            if (existing.Exists && existing.Kind != RegistryValueKind.DWord && existing.Kind != RegistryValueKind.QWord)
                throw new InvalidOperationException("注册表 " + keyPath + "\\" + valueName + " 不是 DWORD 类型，未自动改写");
            if (backup != null) backup.RecordRegistryValue(keyPath, valueName);
            RegistryHive hive;
            string subKey;
            SplitKeyPath(keyPath, out hive, out subKey);
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, View))
            using (RegistryKey key = baseKey.CreateSubKey(subKey))
            {
                if (key == null) throw new InvalidOperationException("无法打开注册表键 " + keyPath);
                key.SetValue(valueName, value, RegistryValueKind.DWord);
            }
            Log.Action("设置注册表 " + DisplayPath(keyPath) + "\\" + valueName + " = " + value);
            return true;
        }
    }

    public static class Admin
    {
        public static bool IsAdmin()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }
    }

    public static class ServiceTools
    {
        private static string ScPath { get { return Path.Combine(Environment.SystemDirectory, "sc.exe"); } }

        public static bool IsInstalled(string name)
        {
            return Reg.KeyExists(@"SYSTEM\CurrentControlSet\Services\" + name);
        }

        public static int GetStartType(string name)
        {
            int? value = Reg.ReadDword(@"SYSTEM\CurrentControlSet\Services\" + name, "Start");
            return value.HasValue ? value.Value : -1;
        }

        public static string StartTypeName(int value)
        {
            switch (value)
            {
                case 2: return "自动";
                case 3: return "手动";
                case 4: return "禁用";
                case 0: return "引导";
                case 1: return "系统";
                default: return "未知";
            }
        }

        private static int StartTypeValue(string mode)
        {
            if (mode == "auto") return 2;
            if (mode == "demand") return 3;
            if (mode == "disabled") return 4;
            throw new ArgumentException("未知启动类型 " + mode);
        }

        public static string GetStatus(string name)
        {
            if (!IsInstalled(name)) return "未安装";
            try
            {
                using (ServiceController sc = new ServiceController(name))
                {
                    return sc.Status.ToString();
                }
            }
            catch (Exception ex)
            {
                return "Unknown (" + ex.Message + ")";
            }
        }

        public static bool IsRunning(string name)
        {
            if (!IsInstalled(name)) return false;
            try
            {
                using (ServiceController sc = new ServiceController(name))
                {
                    return sc.Status == ServiceControllerStatus.Running;
                }
            }
            catch { return false; }
        }

        public static ServiceInfo GetInfo(string name)
        {
            ServiceInfo info = new ServiceInfo();
            info.Name = name;
            info.Installed = IsInstalled(name);
            info.StartType = info.Installed ? GetStartType(name) : -1;
            info.Status = info.Installed ? GetStatus(name) : "NotInstalled";
            info.Running = info.Status == "Running";
            return info;
        }

        private static void RunSc(string arguments)
        {
            ProcResult r = Proc.Run(ScPath, arguments, 15000, Encoding.Default);
            if (r.ExitCode != 0)
            {
                throw new InvalidOperationException("sc.exe " + arguments + " 失败: " + r.Combined);
            }
        }

        public static bool SetStartType(string name, string mode, BackupManager backup)
        {
            int desired = StartTypeValue(mode);
            int current = GetStartType(name);
            if (current == desired) return false;
            if (backup != null) backup.RecordService(name);
            RunSc("config " + name + " start= " + mode);
            Log.Action("服务 " + name + " 启动类型: " + StartTypeName(current) + " -> " + StartTypeName(desired));
            return true;
        }

        public static void WaitForStatus(string name, ServiceControllerStatus wanted, int timeoutSeconds)
        {
            using (ServiceController sc = new ServiceController(name))
            {
                sc.Refresh();
                if (sc.Status == wanted) return;
                sc.WaitForStatus(wanted, TimeSpan.FromSeconds(timeoutSeconds));
            }
        }

        public static bool Start(string name, int timeoutSeconds)
        {
            if (IsRunning(name)) return true;
            ProcResult r = Proc.Run(ScPath, "start " + name, 15000, Encoding.Default);
            if (IsRunning(name)) return true;
            try
            {
                WaitForStatus(name, ServiceControllerStatus.Running, timeoutSeconds);
                Log.Action("服务 " + name + " 已启动");
                return true;
            }
            catch
            {
                if (r.ExitCode != 0) throw new InvalidOperationException("启动服务 " + name + " 失败: " + r.Combined);
                throw new InvalidOperationException("启动服务 " + name + " 超时，当前状态 " + GetStatus(name));
            }
        }

        public static bool Stop(string name, int timeoutSeconds, bool forceSpooler)
        {
            if (!IsRunning(name))
            {
                string status = GetStatus(name);
                if (status != "Stopped" && status != "StopPending" && status != "Paused") return true;
            }
            ProcResult r = Proc.Run(ScPath, "stop " + name, 15000, Encoding.Default);
            try
            {
                WaitForStatus(name, ServiceControllerStatus.Stopped, timeoutSeconds);
                Log.Action("服务 " + name + " 已停止");
                return true;
            }
            catch
            {
                if (forceSpooler && name.Equals("Spooler", StringComparison.OrdinalIgnoreCase))
                {
                    Log.Warn("打印服务停止超时，强制结束 spoolsv.exe");
                    Proc.Run(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/F /IM spoolsv.exe", 10000, Encoding.Default);
                    try
                    {
                        WaitForStatus(name, ServiceControllerStatus.Stopped, 8);
                        return true;
                    }
                    catch
                    {
                    }
                }
                if (r.ExitCode != 0) throw new InvalidOperationException("停止服务 " + name + " 失败: " + r.Combined);
                throw new InvalidOperationException("停止服务 " + name + " 超时，当前状态 " + GetStatus(name));
            }
        }

        public static void Restart(string name, int timeoutSeconds, bool forceSpooler, BackupManager backup)
        {
            if (backup != null) backup.RecordService(name);
            Stop(name, timeoutSeconds, forceSpooler);
            Start(name, timeoutSeconds);
        }

        public static bool EnsureRunning(string name, string desiredStart, BackupManager backup)
        {
            if (!IsInstalled(name)) throw new InvalidOperationException("服务 " + name + " 不存在");
            bool changed = false;
            bool wasRunning = IsRunning(name);
            if (desiredStart != null && GetStartType(name) != StartTypeValue(desiredStart))
            {
                changed = SetStartType(name, desiredStart, backup) || changed;
            }
            if (!wasRunning)
            {
                if (backup != null) backup.RecordService(name);
                Start(name, 20);
                changed = true;
            }
            return changed;
        }
    }

    public static class TextUtil
    {
        public static string HtmlEscape(string value)
        {
            if (value == null) return "";
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        public static string JsonEscape(string value)
        {
            if (value == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        public static string Truncate(string value, int max)
        {
            if (value == null) return "";
            if (value.Length <= max) return value;
            return value.Substring(0, max) + "...";
        }

        public static string StateLabel(CheckState state)
        {
            switch (state)
            {
                case CheckState.Ok: return "正常";
                case CheckState.Info: return "提示";
                case CheckState.Warning: return "异常";
                case CheckState.Error: return "故障";
                case CheckState.Unknown: return "未知";
                case CheckState.Skipped: return "已跳过";
                default: return state.ToString();
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L) return (bytes / 1024.0 / 1024.0 / 1024.0).ToString("0.0") + " GB";
            if (bytes >= 1024L * 1024L) return (bytes / 1024.0 / 1024.0).ToString("0.0") + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0.0") + " KB";
            return bytes + " B";
        }
    }
}
