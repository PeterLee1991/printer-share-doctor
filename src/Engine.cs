using System;
using System.Collections.Generic;
using System.Text;

namespace PrinterShareDoctor
{
    public class RepairEngine
    {
        public readonly List<CheckBase> Checks = new List<CheckBase>();
        private readonly Dictionary<string, CheckBase> byId = new Dictionary<string, CheckBase>(StringComparer.OrdinalIgnoreCase);
        public event Action<CheckProgress> Progress;
        public event Action<DiagnosticResult> FixStarted;
        public event Action<FixItemResult> FixFinished;

        public RepairEngine()
        {
            Checks.Add(new RpcServiceCheck());
            Checks.Add(new RpcEndpointsCheck());
            Checks.Add(new FirewallServiceCheck());
            Checks.Add(new ServerServiceCheck());
            Checks.Add(new WorkstationServiceCheck());
            Checks.Add(new DiscoveryServicesCheck());
            Checks.Add(new SpoolerCheck());
            Checks.Add(new SpoolFolderCheck());
            Checks.Add(new NetworkProfileCheck());
            Checks.Add(new FirewallRulesCheck());
            Checks.Add(new RpcPortsCheck());
            Checks.Add(new PrintShareCheck());
            Checks.Add(new PrintShareAclCheck());
            Checks.Add(new RpcCompatCheck());
            Checks.Add(new LegacyRpcCheck());
            Checks.Add(new PointPrintPolicyCheck());
            Checks.Add(new LegacyPointPrintCheck());
            Checks.Add(new GuestAuthCheck());
            Checks.Add(new QueueCheck());
            Checks.Add(new SharedPrintersCheck());
            Checks.Add(new PrinterStatusCheck());
            Checks.Add(new DefaultPrinterCheck());
            Checks.Add(new RecentErrorsCheck());
            foreach (CheckBase c in Checks) byId[c.Id] = c;
        }

        public CheckBase GetCheck(string id)
        {
            CheckBase c;
            return byId.TryGetValue(id, out c) ? c : null;
        }

        public bool IsFixableNow(DiagnosticResult d, FixOptions options)
        {
            return d != null && d.IsProblem && d.AutoFixable && options.IsEnabled(d.Option);
        }

        public List<DiagnosticResult> Diagnose(FixOptions options)
        {
            List<DiagnosticResult> results = new List<DiagnosticResult>();
            int i = 0;
            foreach (CheckBase check in Checks)
            {
                i++;
                ReportProgress(i - 1, Checks.Count, check.Title);
                DiagnosticResult d = DiagnoseOne(check, options);
                results.Add(d);
                ReportProgress(i, Checks.Count, check.Title);
            }
            return results;
        }

        private DiagnosticResult DiagnoseOne(CheckBase check, FixOptions options)
        {
            try
            {
                DiagnosticResult d = check.Diagnose(options);
                if (d == null) throw new InvalidOperationException("检查未返回结果");
                d.Id = check.Id;
                d.Category = check.Category;
                d.Title = check.Title;
                d.Summary = d.Summary ?? "";
                d.Advice = d.Advice ?? "";
                return d;
            }
            catch (Exception ex)
            {
                DiagnosticResult d = new DiagnosticResult();
                d.Id = check.Id;
                d.Category = check.Category;
                d.Title = check.Title;
                d.State = CheckState.Unknown;
                d.Summary = "检查失败：" + TextUtil.Truncate(ex.Message, 300);
                d.Advice = "查看运行日志；确认系统为 Windows 10/11 且 PowerShell 与相关模块可用。";
                d.AutoFixable = false;
                d.Option = FixOption.None;
                Log.Warn("检查失败 [" + check.Id + "]: " + ex.Message);
                return d;
            }
        }

        private void ReportProgress(int index, int total, string title)
        {
            Action<CheckProgress> handler = Progress;
            if (handler == null) return;
            CheckProgress p = new CheckProgress();
            p.Index = index;
            p.Total = total;
            p.Title = title;
            try { handler(p); } catch { }
        }

        public FixReport FixAll(FixOptions options)
        {
            return FixCore(null, options);
        }

        public FixReport FixSelected(IEnumerable<string> ids, FixOptions options)
        {
            HashSet<string> only = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ids != null) foreach (string id in ids) if (!string.IsNullOrEmpty(id)) only.Add(id);
            return FixCore(only, options);
        }

        private FixReport FixCore(HashSet<string> only, FixOptions options)
        {
            FixReport report = new FixReport();
            report.Options = options;
            report.Admin = Admin.IsAdmin();
            report.Before = Diagnose(options);
            if (!report.Admin)
            {
                report.After = report.Before;
                Log.Warn("当前进程不是管理员，未执行任何修复。");
                return report;
            }

            BackupManager backup = new BackupManager();
            HashSet<string> attempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FixItemResult> itemsById = new Dictionary<string, FixItemResult>(StringComparer.OrdinalIgnoreCase);
            List<DiagnosticResult> current = report.Before;

            int maxPasses = only == null ? 3 : 1;
            for (int pass = 0; pass < maxPasses; pass++)
            {
                if (pass > 0) current = Diagnose(options);
                bool attemptedAny = false;
                List<DiagnosticResult> candidates = new List<DiagnosticResult>();
                foreach (DiagnosticResult d in current)
                {
                    if (!IsFixableNow(d, options)) continue;
                    if (only != null && !only.Contains(d.Id)) continue;
                    if (attempted.Contains(d.Id)) continue;
                    candidates.Add(d);
                }
                foreach (DiagnosticResult d in candidates)
                {
                    if (attempted.Contains(d.Id)) continue;
                    attempted.Add(d.Id);
                    attemptedAny = true;
                    CheckBase check = GetCheck(d.Id);
                    if (check == null) continue;
                    FixItemResult item = new FixItemResult();
                    item.Id = d.Id;
                    item.Title = d.Title;
                    item.Before = d.State;
                    item.After = d.State;
                    item.Attempted = true;
                    Action<DiagnosticResult> started = FixStarted;
                    if (started != null) { try { started(d); } catch { } }
                    try
                    {
                        FixOutcome outcome = check.Fix(options, backup);
                        item.Changed = outcome.Changed;
                        item.Skipped = outcome.Skipped;
                        item.Message = outcome.Message ?? "";
                        if (outcome.Changed) Log.Action(d.Title + "：" + item.Message);
                        else Log.Info(d.Title + "：" + item.Message);
                    }
                    catch (Exception ex)
                    {
                        item.Message = "修复失败：" + ex.Message;
                        Log.Error(d.Title + "：" + item.Message);
                    }
                    DiagnosticResult post = DiagnoseOne(check, options);
                    item.After = post.State;
                    item.Success = !post.IsProblem;
                    itemsById[d.Id] = item;
                    Action<FixItemResult> finished = FixFinished;
                    if (finished != null) { try { finished(item); } catch { } }
                }
                if (!attemptedAny) break;
            }

            report.After = Diagnose(options);
            Dictionary<string, DiagnosticResult> afterById = new Dictionary<string, DiagnosticResult>(StringComparer.OrdinalIgnoreCase);
            foreach (DiagnosticResult d in report.After) afterById[d.Id] = d;
            foreach (CheckBase check in Checks)
            {
                FixItemResult item;
                if (!itemsById.TryGetValue(check.Id, out item)) continue;
                DiagnosticResult after;
                if (afterById.TryGetValue(check.Id, out after))
                {
                    item.After = after.State;
                    item.Success = !after.IsProblem;
                }
                report.Items.Add(item);
            }
            report.SnapshotDir = backup.SnapshotDir;
            return report;
        }
    }
}
