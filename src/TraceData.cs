using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace PCUsageCheck
{
    public class EventItem
    {
        public DateTime Time;
        public int Id;
        public string Group = "";
        public string Category = "";
        public string User = "";
        public string Domain = "";
        public string LogonType = "";
        public string LogonTypeCode = "";
        public string SourceAddr = "";
        public string Detail = "";
        public bool Abnormal;
    }

    public class EventCollectResult
    {
        public List<EventItem> Items = new List<EventItem>();
        public string Error = "";
        public bool Truncated;
    }

    public class RecentItem
    {
        public DateTime Time;
        public string User = "";
        public string Name = "";
        public string Target = "";
        public string Args = "";
        public string Status = "";
    }

    public class PrefetchItem
    {
        public DateTime Time;
        public string Program = "";
        public string FileName = "";
        public long SizeKB;
    }

    public class UserAssistItem
    {
        public DateTime? Time;
        public int Count;
        public string Name = "";
    }

    public class UsbItem
    {
        public DateTime? Time;
        public string Type = "";
        public string Name = "";
        public string Model = "";
        public string Instance = "";
    }

    public static class Evidence
    {
        private static readonly XNamespace EvNs = "http://schemas.microsoft.com/win/2004/08/events/event";
        private static readonly IntPtr HKEY_LOCAL_MACHINE = new IntPtr(unchecked((int)0x80000002));

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegOpenKeyEx(IntPtr hKey, string lpSubKey, uint ulOptions, int samDesired, out IntPtr phkResult);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern int RegQueryInfoKey(IntPtr hKey, IntPtr lpClass, IntPtr lpcchClass, IntPtr lpReserved,
            out int lpcSubKeys, out int lpcbMaxSubKeyLen, out int lpcbMaxClassLen, out int lpcValues, out int lpcbMaxValueNameLen,
            out int lpcbMaxValueLen, out int lpcbSecurityDescriptor, out System.Runtime.InteropServices.ComTypes.FILETIME lpftLastWriteTime);

        [DllImport("advapi32.dll")]
        private static extern int RegCloseKey(IntPtr hKey);

        // ---------- common helpers ----------

        private static string TimeClause(DateTime start, DateTime end)
        {
            string s = start.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
            string e = end.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture);
            return string.Format("TimeCreated[@SystemTime>='{0}' and @SystemTime<='{1}']", s, e);
        }

        private static List<EventRecord> QueryRaw(string log, string xpath, int max, out bool truncated)
        {
            var list = new List<EventRecord>();
            truncated = false;
            var query = new EventLogQuery(log, PathType.LogName, xpath);
            using (var reader = new EventLogReader(query))
            {
                while (true)
                {
                    EventRecord rec = reader.ReadEvent();
                    if (rec == null) break;
                    if (list.Count >= max) { truncated = true; rec.Dispose(); break; }
                    list.Add(rec);
                }
            }
            return list;
        }

        private static Dictionary<string, string> GetEventData(EventRecord rec)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string xml = rec.ToXml();
                if (string.IsNullOrEmpty(xml)) return dict;
                XDocument doc = XDocument.Parse(xml);
                if (doc.Root == null) return dict;
                XElement data = doc.Root.Element(EvNs + "EventData");
                if (data == null) return dict;
                foreach (XElement d in data.Elements(EvNs + "Data"))
                {
                    XAttribute na = d.Attribute("Name");
                    if (na != null) dict[na.Value] = d.Value ?? "";
                }
            }
            catch { }
            return dict;
        }

        private static string D(Dictionary<string, string> d, string key)
        {
            string v;
            if (d.TryGetValue(key, out v) && v != null) return v.Trim();
            return "";
        }

        private static string FirstNonEmpty(params string[] vals)
        {
            foreach (string v in vals) if (!string.IsNullOrEmpty(v) && v != "-") return v;
            return "";
        }

        private static string Safe(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "-") return "";
            return s;
        }

        private static string GetDescription(EventRecord rec)
        {
            try
            {
                string s = rec.FormatDescription();
                if (string.IsNullOrEmpty(s)) return "";
                s = Regex.Replace(s, @"\s+", " ").Trim();
                return s;
            }
            catch { return ""; }
        }

        private static string TrimDetail(string s, int max)
        {
            if (s == null) return "";
            if (s.Length <= max) return s;
            return s.Substring(0, max) + "…";
        }

        // ---------- power / boot / shutdown (System log) ----------

        public static EventCollectResult CollectPowerEvents(DateTime start, DateTime end, int max)
        {
            var res = new EventCollectResult();
            var recs = new List<EventRecord>();
            try
            {
                // EventID 12/13 也出现在其它提供程序（如 UserModePowerService）中，必须限定来源
                string xpath = string.Format(
                    "*[System[{0} and (EventID=6005 or EventID=6006 or EventID=6008 or EventID=1074" +
                    " or ((EventID=12 or EventID=13) and Provider[@Name='Microsoft-Windows-Kernel-General'])" +
                    " or ((EventID=41 or EventID=42 or EventID=107) and Provider[@Name='Microsoft-Windows-Kernel-Power']))]]",
                    TimeClause(start, end));
                bool trunc;
                recs = QueryRaw("System", xpath, max, out trunc);
                res.Truncated = trunc;
            }
            catch (Exception ex) { res.Error = ex.Message; }

            foreach (EventRecord rec in recs)
            {
                try
                {
                    DateTime t = rec.TimeCreated.HasValue ? rec.TimeCreated.Value : DateTime.MinValue;
                    int id = rec.Id;
                    string desc = GetDescription(rec);
                    var it = new EventItem { Time = t, Id = id, Group = "power" };
                    switch (id)
                    {
                        case 6005: it.Category = "开机"; it.Detail = "事件日志服务启动（系统开机）"; break;
                        case 6006: it.Category = "关机"; it.Detail = "事件日志服务停止（系统关机）"; break;
                        case 6008: it.Category = "意外关机"; it.Abnormal = true; it.Detail = desc.Length > 0 ? desc : "上一次系统关机是意外的"; break;
                        case 1074: it.Category = "关机指令"; it.Detail = desc; break;
                        case 41: it.Category = "异常断电/强制重启"; it.Abnormal = true; it.Detail = desc.Length > 0 ? desc : "系统未正常关机便重新启动"; break;
                        case 12: it.Category = "系统启动"; it.Detail = "内核启动 (Kernel-General)"; break;
                        case 13: it.Category = "系统关闭"; it.Detail = "内核关闭 (Kernel-General)"; break;
                        case 42: it.Category = "进入睡眠"; it.Detail = desc.Length > 0 ? desc : "系统进入睡眠状态"; break;
                        case 107: it.Category = "从睡眠唤醒"; it.Detail = desc.Length > 0 ? desc : "系统从睡眠状态恢复"; break;
                        default: it.Category = "系统事件"; it.Detail = desc; break;
                    }
                    it.Detail = TrimDetail(it.Detail, 700);
                    res.Items.Add(it);
                }
                catch { }
                finally { rec.Dispose(); }
            }
            res.Items.Sort(delegate(EventItem a, EventItem b) { return b.Time.CompareTo(a.Time); });
            return res;
        }

        // ---------- lock / unlock (Security log) ----------

        public static EventCollectResult CollectLockEvents(DateTime start, DateTime end, int max)
        {
            var res = new EventCollectResult();
            var recs = new List<EventRecord>();
            try
            {
                string xpath = string.Format(
                    "*[System[(EventID=4800 or EventID=4801 or EventID=4802 or EventID=4803) and {0}]]",
                    TimeClause(start, end));
                bool trunc;
                recs = QueryRaw("Security", xpath, max, out trunc);
                res.Truncated = trunc;
            }
            catch (Exception ex) { res.Error = ex.Message; }

            foreach (EventRecord rec in recs)
            {
                try
                {
                    DateTime t = rec.TimeCreated.HasValue ? rec.TimeCreated.Value : DateTime.MinValue;
                    int id = rec.Id;
                    Dictionary<string, string> d = GetEventData(rec);
                    var it = new EventItem { Time = t, Id = id, Group = "lock" };
                    it.User = FirstNonEmpty(D(d, "TargetUserName"), D(d, "SubjectUserName"));
                    switch (id)
                    {
                        case 4800: it.Category = "锁屏"; it.Detail = "工作站已锁定"; break;
                        case 4801: it.Category = "解锁"; it.Detail = "工作站已解锁"; break;
                        case 4802: it.Category = "屏保启动"; it.Detail = "屏幕保护程序已启动"; break;
                        case 4803: it.Category = "屏保退出"; it.Detail = "屏幕保护程序已关闭"; break;
                        default: it.Category = "锁屏事件"; it.Detail = ""; break;
                    }
                    res.Items.Add(it);
                }
                catch { }
                finally { rec.Dispose(); }
            }
            res.Items.Sort(delegate(EventItem a, EventItem b) { return b.Time.CompareTo(a.Time); });
            return res;
        }

        // ---------- logon / logoff (Security log) ----------

        private static string LogonTypeText(string code)
        {
            switch (code)
            {
                case "2": return "2 本地交互";
                case "3": return "3 网络";
                case "4": return "4 批处理";
                case "5": return "5 服务";
                case "7": return "7 解锁";
                case "8": return "8 网络明文";
                case "9": return "9 新凭据";
                case "10": return "10 远程桌面(RDP)";
                case "11": return "11 缓存凭据";
                case "12": return "12 缓存远程交互";
                case "13": return "13 缓存解锁";
                default: return code;
            }
        }

        private static string SubStatusText(string sub)
        {
            switch ((sub ?? "").ToUpperInvariant())
            {
                case "0XC000006A": return "用户名或密码错误";
                case "0XC0000064": return "用户不存在";
                case "0XC0000234": return "账户已被锁定";
                case "0XC0000072": return "账户已被禁用";
                case "0XC000006F": return "不在允许登录的时间范围内";
                case "0XC0000193": return "账户已过期";
                case "0XC0000071": return "密码已过期";
                case "0XC0000224": return "必须更改密码";
                case "0XC0000133": return "客户端与服务器时钟不同步";
                case "0XC0000070": return "工作站限制";
                case "0XC000015B": return "未授予该用户所请求的登录类型";
                default: return "";
            }
        }

        private static bool IsSystemAccount(string u)
        {
            if (string.IsNullOrEmpty(u)) return false;
            string l = u.ToLowerInvariant();
            if (l.EndsWith("$")) return true;
            if (l == "system" || l == "local service" || l == "network service" || l == "anonymous logon") return true;
            if (Regex.IsMatch(l, @"^(dwm|umfd)-\d+$")) return true;
            return false;
        }

        private static string FormatSource(string ip, string workstation)
        {
            string a = Safe(ip);
            string w = Safe(workstation);
            bool loopback = a == "127.0.0.1" || a == "::1";
            if (loopback) return w.Length > 0 ? w : "本机";
            if (a.Length > 0 && w.Length > 0 && a != w) return a + " / " + w;
            if (a.Length > 0) return a;
            return w;
        }

        public static EventCollectResult CollectLogonEvents(DateTime start, DateTime end, bool interactiveOnly, bool hideSystemAccounts, int max)
        {
            var res = new EventCollectResult();
            var recs = new List<EventRecord>();
            try
            {
                string tc = TimeClause(start, end);
                bool t1 = false, t2 = false;
                if (interactiveOnly)
                {
                    string xa = string.Format(
                        "*[System[(EventID=4624 or EventID=4625 or EventID=4634) and {0}] and (EventData[Data[@Name='LogonType']='2' or Data[@Name='LogonType']='7' or Data[@Name='LogonType']='10' or Data[@Name='LogonType']='11'])]",
                        tc);
                    string xb = string.Format(
                        "*[System[(EventID=4647 or EventID=4778 or EventID=4779) and {0}]]", tc);
                    recs.AddRange(QueryRaw("Security", xa, max, out t1));
                    recs.AddRange(QueryRaw("Security", xb, max, out t2));
                }
                else
                {
                    string xa = string.Format(
                        "*[System[(EventID=4624 or EventID=4625 or EventID=4634 or EventID=4647 or EventID=4778 or EventID=4779) and {0}]]",
                        tc);
                    recs.AddRange(QueryRaw("Security", xa, max, out t1));
                }
                res.Truncated = t1 || t2;
            }
            catch (Exception ex) { res.Error = ex.Message; }

            foreach (EventRecord rec in recs)
            {
                try
                {
                    DateTime t = rec.TimeCreated.HasValue ? rec.TimeCreated.Value : DateTime.MinValue;
                    int id = rec.Id;
                    Dictionary<string, string> d = GetEventData(rec);
                    var it = new EventItem { Time = t, Id = id, Group = "logon" };
                    switch (id)
                    {
                        case 4624:
                            it.Category = "登录成功";
                            it.User = FirstNonEmpty(D(d, "TargetUserName"), D(d, "SubjectUserName"));
                            it.Domain = D(d, "TargetDomainName");
                            it.LogonTypeCode = D(d, "LogonType");
                            it.LogonType = LogonTypeText(it.LogonTypeCode);
                            it.SourceAddr = FormatSource(D(d, "IpAddress"), D(d, "WorkstationName"));
                            it.Detail = string.Format("登录进程: {0} / 认证包: {1}", Safe(D(d, "LogonProcessName")), Safe(D(d, "AuthenticationPackageName")));
                            {
                                string ws = Safe(D(d, "WorkstationName"));
                                string ip = Safe(D(d, "IpAddress"));
                                bool loopback = ip == "127.0.0.1" || ip == "::1";
                                if (ws.Length > 0 && !loopback && ip.Length > 0 && ws != ip) it.Detail += " / 工作站: " + ws;
                            }
                            break;
                        case 4625:
                            it.Category = "登录失败";
                            it.Abnormal = true;
                            it.User = FirstNonEmpty(D(d, "TargetUserName"), D(d, "SubjectUserName"));
                            it.Domain = D(d, "TargetDomainName");
                            it.LogonTypeCode = D(d, "LogonType");
                            it.LogonType = LogonTypeText(it.LogonTypeCode);
                            it.SourceAddr = FormatSource(D(d, "IpAddress"), D(d, "WorkstationName"));
                            {
                                string sub = D(d, "SubStatus");
                                string subText = SubStatusText(sub);
                                it.Detail = string.Format("状态: {0}  {1} / 登录进程: {2}", Safe(D(d, "Status")), subText, Safe(D(d, "LogonProcessName")));
                            }
                            break;
                        case 4634:
                            it.Category = "注销";
                            it.User = FirstNonEmpty(D(d, "TargetUserName"), D(d, "SubjectUserName"));
                            it.Domain = D(d, "TargetDomainName");
                            it.LogonTypeCode = D(d, "LogonType");
                            it.LogonType = LogonTypeText(it.LogonTypeCode);
                            it.Detail = "会话注销";
                            break;
                        case 4647:
                            it.Category = "用户发起注销";
                            it.User = FirstNonEmpty(D(d, "TargetUserName"), D(d, "SubjectUserName"));
                            it.Domain = D(d, "TargetDomainName");
                            it.LogonTypeCode = D(d, "LogonType");
                            it.LogonType = LogonTypeText(it.LogonTypeCode);
                            it.Detail = "用户主动注销";
                            break;
                        case 4778:
                            it.Category = "会话重新连接";
                            it.User = FirstNonEmpty(D(d, "AccountName"), D(d, "TargetUserName"), D(d, "SubjectUserName"));
                            it.Domain = FirstNonEmpty(D(d, "AccountDomain"), D(d, "TargetDomainName"));
                            it.SourceAddr = FormatSource(D(d, "ClientAddress"), D(d, "ClientName"));
                            it.Detail = "会话 ID: " + Safe(D(d, "SessionID"));
                            break;
                        case 4779:
                            it.Category = "会话断开";
                            it.User = FirstNonEmpty(D(d, "AccountName"), D(d, "TargetUserName"), D(d, "SubjectUserName"));
                            it.Domain = FirstNonEmpty(D(d, "AccountDomain"), D(d, "TargetDomainName"));
                            it.SourceAddr = FormatSource(D(d, "ClientAddress"), D(d, "ClientName"));
                            it.Detail = "会话 ID: " + Safe(D(d, "SessionID"));
                            break;
                        default:
                            continue;
                    }
                    if (hideSystemAccounts && IsSystemAccount(it.User)) continue;
                    res.Items.Add(it);
                }
                catch { }
                finally { rec.Dispose(); }
            }
            res.Items.Sort(delegate(EventItem a, EventItem b) { return b.Time.CompareTo(a.Time); });
            return res;
        }

        // ---------- Recent files (.lnk / .url) ----------

        public static bool? IsRecentTrackingOn()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                {
                    if (k == null) return null;
                    object v = k.GetValue("Start_TrackDocs");
                    if (v == null) return true;
                    return Convert.ToInt32(v) != 0;
                }
            }
            catch { return null; }
        }

        public static List<RecentItem> CollectRecent(DateTime start, DateTime end, out string error, out string info)
        {
            error = "";
            info = "";
            var list = new List<RecentItem>();
            int dirsScanned = 0;
            int jumpAuto = 0, jumpCustom = 0;
            try
            {
                var dirsWithUser = new List<KeyValuePair<string, string>>();
                string currentRecent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Recent");
                dirsWithUser.Add(new KeyValuePair<string, string>(currentRecent, Environment.UserName));
                try
                {
                    string usersRoot = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                    foreach (string ud in Directory.GetDirectories(usersRoot))
                    {
                        string uname = Path.GetFileName(ud);
                        if (uname.Equals("Public", StringComparison.OrdinalIgnoreCase) || uname.Equals("Default", StringComparison.OrdinalIgnoreCase) ||
                            uname.Equals("Default User", StringComparison.OrdinalIgnoreCase) || uname.Equals("All Users", StringComparison.OrdinalIgnoreCase)) continue;
                        string rd = Path.Combine(ud, @"AppData\Roaming\Microsoft\Windows\Recent");
                        if (Directory.Exists(rd) && !rd.Equals(currentRecent, StringComparison.OrdinalIgnoreCase))
                            dirsWithUser.Add(new KeyValuePair<string, string>(rd, uname));
                    }
                }
                catch { }

                try
                {
                    string ad = Path.Combine(currentRecent, "AutomaticDestinations");
                    if (Directory.Exists(ad)) jumpAuto = Directory.GetFiles(ad).Length;
                    string cd = Path.Combine(currentRecent, "CustomDestinations");
                    if (Directory.Exists(cd)) jumpCustom = Directory.GetFiles(cd).Length;
                }
                catch { }

                Type shellType = null;
                object shell = null;
                try
                {
                    shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType != null) shell = Activator.CreateInstance(shellType);
                }
                catch { shellType = null; shell = null; }

                foreach (KeyValuePair<string, string> du in dirsWithUser)
                {
                    string dir = du.Key;
                    if (!Directory.Exists(dir)) continue;
                    string[] files;
                    try { files = Directory.GetFiles(dir); } catch { continue; }
                    dirsScanned++;
                    foreach (string f in files)
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext != ".lnk" && ext != ".url") continue;
                        DateTime t;
                        try { t = File.GetLastWriteTime(f); } catch { continue; }
                        if (t < start || t > end) continue;
                        string target = "", args = "", status = "";
                        if (ext == ".lnk")
                        {
                            try
                            {
                                if (shell != null)
                                {
                                    object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { f });
                                    if (sc != null)
                                    {
                                        Type sct = sc.GetType();
                                        object tv = sct.InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null);
                                        object av = sct.InvokeMember("Arguments", BindingFlags.GetProperty, null, sc, null);
                                        target = tv == null ? "" : Convert.ToString(tv);
                                        args = av == null ? "" : Convert.ToString(av);
                                    }
                                }
                            }
                            catch { status = "快捷方式解析失败"; }
                        }
                        else
                        {
                            try
                            {
                                foreach (string line in File.ReadAllLines(f))
                                {
                                    if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) { target = line.Substring(4).Trim(); break; }
                                }
                            }
                            catch { }
                        }
                        if (status.Length == 0)
                        {
                            if (target.Length == 0) status = "无目标路径";
                            else
                            {
                                bool exists = false;
                                try { exists = File.Exists(target) || Directory.Exists(target); } catch { }
                                status = exists ? "有效" : "目标已不存在";
                            }
                        }
                        list.Add(new RecentItem { Time = t, User = du.Value, Name = Path.GetFileName(f), Target = target, Args = args, Status = status });
                    }
                }
                info = string.Format("已扫描 {0} 个用户的 Recent 目录；当前用户跳转列表数据: AutomaticDestinations {1} 个, CustomDestinations {2} 个", dirsScanned, jumpAuto, jumpCustom);
            }
            catch (Exception ex) { error = ex.Message; }
            list.Sort(delegate(RecentItem a, RecentItem b) { return b.Time.CompareTo(a.Time); });
            return list;
        }

        // ---------- Prefetch ----------

        public static List<PrefetchItem> CollectPrefetch(DateTime start, DateTime end, out string error, out string info)
        {
            error = "";
            info = "";
            var list = new List<PrefetchItem>();
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch");
            try
            {
                if (!Directory.Exists(dir)) { error = "Prefetch 目录不存在: " + dir; return list; }
                string[] files;
                try { files = Directory.GetFiles(dir, "*.pf"); }
                catch (Exception ex) { error = "无法读取 Prefetch 目录（需要管理员权限）: " + ex.Message; return list; }
                foreach (string f in files)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        DateTime t = fi.LastWriteTime;
                        if (t < start || t > end) continue;
                        string baseName = Path.GetFileNameWithoutExtension(f);
                        int idx = baseName.LastIndexOf('-');
                        string prog = idx > 0 ? baseName.Substring(0, idx) : baseName;
                        list.Add(new PrefetchItem { Time = t, Program = prog, FileName = fi.Name, SizeKB = (fi.Length + 1023) / 1024 });
                    }
                    catch { }
                }
                info = string.Format("目录: {0}  | 共 {1} 个 .pf 文件（Windows 约保留最近 1024 个）", dir, files.Length);
            }
            catch (Exception ex) { error = ex.Message; }
            list.Sort(delegate(PrefetchItem a, PrefetchItem b) { return b.Time.CompareTo(a.Time); });
            return list;
        }

        // ---------- UserAssist ----------

        private static string Rot13(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (c >= 'a' && c <= 'z') sb.Append((char)('a' + (c - 'a' + 13) % 26));
                else if (c >= 'A' && c <= 'Z') sb.Append((char)('A' + (c - 'A' + 13) % 26));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static List<UserAssistItem> CollectUserAssist(out string error)
        {
            error = "";
            var map = new Dictionary<string, UserAssistItem>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist"))
                {
                    if (root == null) return new List<UserAssistItem>();
                    foreach (string guid in root.GetSubKeyNames())
                    {
                        using (RegistryKey countKey = root.OpenSubKey(guid + @"\Count"))
                        {
                            if (countKey == null) continue;
                            foreach (string rawName in countKey.GetValueNames())
                            {
                                try
                                {
                                    string decoded = Rot13(rawName);
                                    bool isRunEntry = decoded.IndexOf("UEME_RUNPATH", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                      decoded.IndexOf("UEME_RUNPIDL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                      decoded.IndexOf("UEME_RUNCPL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                      decoded.StartsWith("{"); // Win10/11：{GUID}\program.exe
                                    if (!isRunEntry) continue;
                                    byte[] data = countKey.GetValue(rawName) as byte[];
                                    if (data == null) continue;
                                    int count = 0;
                                    long ft = 0;
                                    if (data.Length >= 68) { count = BitConverter.ToInt32(data, 4); ft = BitConverter.ToInt64(data, 60); }
                                    else if (data.Length >= 16) { count = BitConverter.ToInt32(data, 4); ft = BitConverter.ToInt64(data, 8); }
                                    else continue;
                                    if (count <= 0) continue;
                                    DateTime? t = null;
                                    try
                                    {
                                        if (ft > 0)
                                        {
                                            DateTime u = DateTime.FromFileTimeUtc(ft);
                                            t = u.ToLocalTime();
                                        }
                                    }
                                    catch { t = null; }
                                    string display = decoded;
                                    int colon = decoded.IndexOf(':');
                                    if (colon >= 0 && decoded.IndexOf("UEME_RUN", StringComparison.OrdinalIgnoreCase) >= 0)
                                        display = decoded.Substring(colon + 1);
                                    int slash = display.IndexOf('\\');
                                    if (display.StartsWith("{") && slash >= 0) display = display.Substring(slash + 1);
                                    var item = new UserAssistItem { Time = t, Count = count, Name = display };
                                    UserAssistItem old;
                                    if (!map.TryGetValue(display, out old) || (old.Time.HasValue && t.HasValue && t.Value > old.Time.Value))
                                        map[display] = item;
                                }
                                catch { }
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { error = ex.Message; }
            var list = map.Values.ToList();
            list.Sort(delegate(UserAssistItem a, UserAssistItem b)
            {
                if (a.Time.HasValue && b.Time.HasValue) return b.Time.Value.CompareTo(a.Time.Value);
                if (a.Time.HasValue) return -1;
                if (b.Time.HasValue) return 1;
                return b.Count.CompareTo(a.Count);
            });
            return list;
        }

        // ---------- USB devices (registry) ----------

        private static DateTime? GetKeyLastWriteTime(string fullPath)
        {
            IntPtr h;
            int r = RegOpenKeyEx(HKEY_LOCAL_MACHINE, fullPath, 0, 0x20019, out h);
            if (r != 0) return null;
            try
            {
                int subKeys, maxSubKeyLen, maxClassLen, values, maxValNameLen, maxValLen, secDesc;
                System.Runtime.InteropServices.ComTypes.FILETIME ft;
                r = RegQueryInfoKey(h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out subKeys, out maxSubKeyLen, out maxClassLen,
                    out values, out maxValNameLen, out maxValLen, out secDesc, out ft);
                if (r != 0) return null;
                long fileTime = ((long)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;
                if (fileTime <= 0) return null;
                return DateTime.FromFileTimeUtc(fileTime).ToLocalTime();
            }
            catch { return null; }
            finally { RegCloseKey(h); }
        }

        private static string CleanDeviceDesc(string desc)
        {
            if (string.IsNullOrEmpty(desc)) return "";
            int semi = desc.LastIndexOf(';');
            if (semi >= 0 && semi + 1 < desc.Length) return desc.Substring(semi + 1).Trim();
            return desc.Trim();
        }

        private static string ReadValue(RegistryKey k, string name)
        {
            try
            {
                object v = k.GetValue(name);
                return v == null ? "" : Convert.ToString(v).Trim();
            }
            catch { return ""; }
        }

        public static List<UsbItem> CollectUsb(out string error)
        {
            error = "";
            var list = new List<UsbItem>();
            try
            {
                CollectUsbRoot(list, @"SYSTEM\CurrentControlSet\Enum\USBSTOR", "存储设备(U盘/移动硬盘)", true);
                CollectUsbRoot(list, @"SYSTEM\CurrentControlSet\Enum\USB", "USB设备", false);
            }
            catch (Exception ex) { error = ex.Message; }
            list.Sort(delegate(UsbItem a, UsbItem b)
            {
                if (a.Time.HasValue && b.Time.HasValue) return b.Time.Value.CompareTo(a.Time.Value);
                if (a.Time.HasValue) return -1;
                if (b.Time.HasValue) return 1;
                return 0;
            });
            return list;
        }

        private static void CollectUsbRoot(List<UsbItem> list, string regPath, string typeLabel, bool storage)
        {
            using (RegistryKey root = Registry.LocalMachine.OpenSubKey(regPath))
            {
                if (root == null) return;
                foreach (string model in root.GetSubKeyNames())
                {
                    if (!storage && model.StartsWith("ROOT_HUB", StringComparison.OrdinalIgnoreCase)) continue;
                    using (RegistryKey mk = root.OpenSubKey(model))
                    {
                        if (mk == null) continue;
                        string[] instances;
                        try { instances = mk.GetSubKeyNames(); } catch { continue; }
                        foreach (string inst in instances)
                        {
                            string full = regPath + "\\" + model + "\\" + inst;
                            string name = "";
                            try
                            {
                                using (RegistryKey ik = mk.OpenSubKey(inst))
                                {
                                    if (ik == null) continue;
                                    name = ReadValue(ik, "FriendlyName");
                                    if (name.Length == 0) name = CleanDeviceDesc(ReadValue(ik, "DeviceDesc"));
                                }
                            }
                            catch { continue; }
                            if (name.Length == 0) name = model;
                            DateTime? t = GetKeyLastWriteTime(full);
                            list.Add(new UsbItem { Time = t, Type = typeLabel, Name = name, Model = model, Instance = inst });
                        }
                    }
                }
            }
        }
    }
}
