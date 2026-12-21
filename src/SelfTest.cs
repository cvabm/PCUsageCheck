using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Text;

namespace PCUsageCheck
{
    public static class SelfTest
    {
        public static string Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var sb = new StringBuilder();
            DateTime end = DateTime.Now;
            DateTime start = DateTime.Today.AddDays(-6);
            DateTime startFull = new DateTime(start.Year, start.Month, start.Day, 0, 0, 0);
            DateTime endFull = new DateTime(end.Year, end.Month, end.Day, 23, 59, 59);

            EventCollectResult power = Evidence.CollectPowerEvents(startFull, endFull, 5000);
            EventCollectResult lockRes = Evidence.CollectLockEvents(startFull, endFull, 5000);
            EventCollectResult logon = Evidence.CollectLogonEvents(startFull, endFull, true, true, 5000);
            EventCollectResult logonAll = Evidence.CollectLogonEvents(startFull, endFull, false, false, 5000);

            sb.AppendLine("range: " + TableBuilder.Fmt(startFull) + " ~ " + TableBuilder.Fmt(endFull));
            sb.AppendLine("power: n=" + power.Items.Count + " err=" + power.Error + " trunc=" + power.Truncated);
            sb.AppendLine("lock: n=" + lockRes.Items.Count + " err=" + lockRes.Error + " trunc=" + lockRes.Truncated);
            sb.AppendLine("logon(interactive): n=" + logon.Items.Count + " err=" + logon.Error + " trunc=" + logon.Truncated);
            sb.AppendLine("logon(all): n=" + logonAll.Items.Count + " err=" + logonAll.Error + " trunc=" + logonAll.Truncated);

            string err, info;
            List<RecentItem> recent = Evidence.CollectRecent(startFull, endFull, out err, out info);
            sb.AppendLine("recent: n=" + recent.Count + " err=" + err + " info=" + info + " trackDocs=" + Evidence.IsRecentTrackingOn());
            List<PrefetchItem> pf = Evidence.CollectPrefetch(startFull, endFull, out err, out info);
            sb.AppendLine("prefetch: n=" + pf.Count + " err=" + err + " info=" + info);
            List<UserAssistItem> ua = Evidence.CollectUserAssist(out err);
            sb.AppendLine("userassist: n=" + ua.Count + " err=" + err);
            List<UsbItem> usb = Evidence.CollectUsb(out err);
            sb.AppendLine("usb: n=" + usb.Count + " err=" + err);

            var tl = new List<EventItem>();
            foreach (EventItem it in power.Items) if (it.Id != 12 && it.Id != 13) tl.Add(it);
            foreach (EventItem it in lockRes.Items) if (it.Id == 4800 || it.Id == 4801) tl.Add(it);
            foreach (EventItem it in logon.Items)
            {
                if (it.Id == 4624) { if (it.LogonTypeCode == "2" || it.LogonTypeCode == "10" || it.LogonTypeCode == "11") tl.Add(it); }
                else if (it.Id == 4625 || it.Id == 4778 || it.Id == 4779) tl.Add(it);
            }
            tl.Sort(delegate(EventItem a, EventItem b) { return b.Time.CompareTo(a.Time); });

            DataTable dtTl = TableBuilder.Timeline(tl);
            DataTable dtPower = TableBuilder.Power(power.Items);
            DataTable dtLock = TableBuilder.Lock(lockRes.Items);
            DataTable dtLogon = TableBuilder.Logon(logon.Items);
            DataTable dtRecent = TableBuilder.Recent(recent);
            DataTable dtPf = TableBuilder.Prefetch(pf);
            DataTable dtUa = TableBuilder.UserAssist(ua);
            DataTable dtUsb = TableBuilder.Usb(usb);

            sb.AppendLine();
            Dump(sb, "TIMELINE", dtTl, 12);
            Dump(sb, "POWER", dtPower, 8);
            Dump(sb, "LOCK", dtLock, 6);
            Dump(sb, "LOGON(interactive)", dtLogon, 8);
            Dump(sb, "LOGON(all)", TableBuilder.Logon(logonAll.Items), 8);
            Dump(sb, "PREFETCH", dtPf, 6);
            Dump(sb, "USERASSIST", dtUa, 8);
            Dump(sb, "USB", dtUsb, 8);
            Dump(sb, "RECENT", dtRecent, 6);

            string f1 = Path.Combine(outDir, "selftest_timeline.csv");
            ReportWriter.ExportCsv(dtTl, f1);
            ReportWriter.ExportCsv(dtLogon, Path.Combine(outDir, "selftest_logon.csv"));
            ReportWriter.ExportCsv(dtUa, Path.Combine(outDir, "selftest_userassist.csv"));
            var secs = new List<ReportSection>();
            secs.Add(new ReportSection("时间线", "hint timeline", dtTl));
            secs.Add(new ReportSection("开关机", "hint power", dtPower));
            secs.Add(new ReportSection("锁屏解锁", "hint lock", dtLock));
            secs.Add(new ReportSection("登录记录", "hint logon", dtLogon));
            secs.Add(new ReportSection("最近文件", info, dtRecent));
            secs.Add(new ReportSection("Prefetch", "hint pf", dtPf));
            secs.Add(new ReportSection("UserAssist", "hint ua", dtUa));
            secs.Add(new ReportSection("USB", "hint usb", dtUsb));
            ReportWriter.ExportHtml(Path.Combine(outDir, "selftest_report.html"), "自检报告 | 时间范围 " + TableBuilder.Fmt(startFull) + " ~ " + TableBuilder.Fmt(endFull), secs);
            sb.AppendLine("csv exists: " + File.Exists(f1) + " size=" + (File.Exists(f1) ? new FileInfo(f1).Length : 0));
            File.WriteAllText(Path.Combine(outDir, "summary.txt"), sb.ToString(), new UTF8Encoding(false));
            return sb.ToString();
        }

        private static void Dump(StringBuilder sb, string title, DataTable dt, int rows)
        {
            sb.AppendLine("=== " + title + " (" + dt.Rows.Count + " rows) ===");
            int n = 0;
            foreach (DataRow r in dt.Rows)
            {
                if (n++ >= rows) break;
                var parts = new List<string>();
                foreach (DataColumn c in dt.Columns)
                {
                    if (c.ColumnName == "Abnormal") continue;
                    string v = Convert.ToString(r[c]);
                    if (v.Length > 110) v = v.Substring(0, 110) + "…";
                    parts.Add(c.ColumnName + "=" + v);
                }
                sb.AppendLine("  " + string.Join(" | ", parts.ToArray()));
            }
            sb.AppendLine();
        }
    }
}
