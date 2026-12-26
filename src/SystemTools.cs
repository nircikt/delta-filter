// SystemTools.cs — DeltaFilter「工具」页的后端：显卡型号伪装 + 三角洲 ACE 限制
// 1) 显卡型号：只改系统里的「描述字符串」，不装驱动、不刷 BIOS、不改硬件、不注入。
//    - Enum\PCI\VEN_xxx\...\DeviceDesc          ← 设备实例的显示名（WMI / 设备管理器直接读它）
//    - Control\Class\{4d36e968...}\0000
//        DriverDesc / HardwareInformation.AdapterString / HardwareInformation.ChipType  ← 任务管理器与 dxdiag 读它
//    改动前把原始值（含 @inf,%key%;名称 这种间接字符串）逐项备份到 %APPDATA%\DeltaFilter\gpu-backup\，
//    「一键恢复」按备份原样写回，失败会逐项报告而不是假装成功。
// 2) ACE：只走服务控制管理器（SCM）与注册表 Start 值，不删文件、不卸驱动。
//    改前把每个组件的原启动类型与是否在运行备份到 %APPDATA%\DeltaFilter\ace-backup.txt。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

// ============================================================
//  管理员 / 一次性动作日志
// ============================================================
static class Elev
{
    public static bool IsAdmin()
    {
        try
        {
            WindowsIdentity id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    // 用 ShellExecute(runas) 重新拉起自己执行一次性动作。
    // 返回子进程退出码；用户取消 UAC 返回 -2；其它异常返回 -3。
    public static int RunSelf(string arguments)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, arguments);
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
            using (Process p = Process.Start(psi))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }
        catch (System.ComponentModel.Win32Exception) { return -2; }
        catch { return -3; }
    }
}

static class ActionLog
{
    public static string PathName { get { return Path.Combine(Cfg.Dir, "last-action.txt"); } }

    public static void Write(string text)
    {
        try { File.WriteAllText(PathName, text ?? "", new UTF8Encoding(false)); } catch { }
    }

    public static string Read()
    {
        try { return File.Exists(PathName) ? File.ReadAllText(PathName, Encoding.UTF8) : ""; }
        catch { return ""; }
    }
}

// ============================================================
//  显卡型号
// ============================================================
class GpuAdapter
{
    public string Instance;   // PCI\VEN_10DE&DEV_2803&SUBSYS_...&REV_A1\4&2D2193F2&0&0008
    public string ClassId;    // 0000
    public string ClassKey;   // SYSTEM\CurrentControlSet\Control\Class\{4d36e968...}\0000
    public string Name;       // 当前 DriverDesc
    public string Provider;   // NVIDIA / AMD / Intel ...
    public string DeviceDesc; // Enum 下的原始值（可能是 @inf,%key%;名称）
    public bool Spoofed;      // 存在备份文件 = 改过

    // 下拉框只有 248 宽，厂商写进括号里不会被截断成半串
    public string Label { get { return Name; } }
}

static class GpuTool
{
    const string DISPLAY_GUID = "{4d36e968-e325-11ce-bfc1-08002be10318}";
    const string ENUM_PCI = @"SYSTEM\CurrentControlSet\Enum\PCI";
    const string CLASS_ROOT = @"SYSTEM\CurrentControlSet\Control\Class\" + DISPLAY_GUID;

    public static string BackupDir { get { return Path.Combine(Cfg.Dir, "gpu-backup"); } }

    static string San(string s)
    {
        StringBuilder b = new StringBuilder(s.Length);
        foreach (char c in s) b.Append(char.IsLetterOrDigit(c) || c == '-' ? c : '_');
        return b.ToString();
    }

    public static string BackupFile(string instance)
    {
        return Path.Combine(BackupDir, San(instance ?? "") + ".txt");
    }

    // ---------------- 检测 ----------------
    public static List<GpuAdapter> Detect()
    {
        List<GpuAdapter> list = new List<GpuAdapter>();
        try
        {
            using (RegistryKey pci = Registry.LocalMachine.OpenSubKey(ENUM_PCI))
            {
                if (pci == null) return list;
                foreach (string ven in pci.GetSubKeyNames())
                {
                    if (!ven.StartsWith("VEN_", StringComparison.OrdinalIgnoreCase)) continue;
                    using (RegistryKey venKey = pci.OpenSubKey(ven))
                    {
                        if (venKey == null) continue;
                        foreach (string inst in venKey.GetSubKeyNames())
                        {
                            using (RegistryKey k = venKey.OpenSubKey(inst))
                            {
                                if (k == null) continue;
                                string guid = k.GetValue("ClassGUID") as string;
                                if (!string.Equals(guid, DISPLAY_GUID, StringComparison.OrdinalIgnoreCase)) continue;
                                string driver = k.GetValue("Driver") as string;
                                if (string.IsNullOrEmpty(driver)) continue;

                                GpuAdapter a = new GpuAdapter();
                                a.Instance = "PCI\\" + ven + "\\" + inst;
                                a.ClassId = driver.Substring(driver.LastIndexOf('\\') + 1);
                                a.ClassKey = CLASS_ROOT + "\\" + a.ClassId;
                                a.DeviceDesc = k.GetValue("DeviceDesc") as string;

                                using (RegistryKey ck = Registry.LocalMachine.OpenSubKey(a.ClassKey))
                                {
                                    if (ck != null)
                                    {
                                        a.Name = ck.GetValue("DriverDesc") as string;
                                        a.Provider = ck.GetValue("ProviderName") as string;
                                    }
                                }
                                if (string.IsNullOrEmpty(a.Name)) a.Name = StripIndirect(a.DeviceDesc);
                                if (string.IsNullOrEmpty(a.Name)) a.Name = "未知显示适配器";
                                a.Spoofed = File.Exists(BackupFile(a.Instance));
                                list.Add(a);
                            }
                        }
                    }
                }
            }
        }
        catch { }
        list.Sort(delegate(GpuAdapter x, GpuAdapter y) { return string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase); });
        return list;
    }

    public static GpuAdapter Find(string instance)
    {
        if (string.IsNullOrEmpty(instance)) return null;
        foreach (GpuAdapter a in Detect())
            if (string.Equals(a.Instance, instance, StringComparison.OrdinalIgnoreCase)) return a;
        return null;
    }

    // "@oem23.inf,%nvidia_dev.2803%;NVIDIA GeForce RTX 4060 Ti" → "NVIDIA GeForce RTX 4060 Ti"
    static string StripIndirect(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        int i = raw.LastIndexOf(';');
        if (raw.StartsWith("@") && i >= 0) return raw.Substring(i + 1).Trim();
        return raw.Trim();
    }

    public static string ValidateName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "请填写目标型号名称";
        name = name.Trim();
        if (name.Length < 2) return "名称太短";
        if (name.Length > 64) return "名称最多 64 个字符";
        if (name.IndexOf('"') >= 0) return "名称不能包含英文引号";
        foreach (char ch in name) if (char.IsControl(ch)) return "名称不能包含控制字符";
        return null;
    }

    // ---------------- 备份 ----------------
    static bool WriteBackup(GpuAdapter a)
    {
        try
        {
            if (!Directory.Exists(BackupDir)) Directory.CreateDirectory(BackupDir);
            StringBuilder s = new StringBuilder();
            s.AppendLine("instance=" + B64(a.Instance));
            s.AppendLine("class=" + B64(a.ClassKey));
            s.AppendLine("devicedesc=" + Enc(ReadValue(@"SYSTEM\CurrentControlSet\Enum\" + a.Instance, "DeviceDesc")));
            s.AppendLine("driverdesc=" + Enc(ReadValue(a.ClassKey, "DriverDesc")));
            s.AppendLine("adapterstring=" + Enc(ReadValue(a.ClassKey, "HardwareInformation.AdapterString")));
            s.AppendLine("chiptype=" + Enc(ReadValue(a.ClassKey, "HardwareInformation.ChipType")));
            s.AppendLine("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            File.WriteAllText(BackupFile(a.Instance), s.ToString(), new UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }

    static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); }
    static string UnB64(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return ""; } }

    // 值存在 → "1:" + base64；值不存在 → "0:"
    static string Enc(string v)
    {
        return v == null ? "0:" : "1:" + B64(v);
    }

    static string Dec(string v)
    {
        if (string.IsNullOrEmpty(v)) return null;
        if (v.StartsWith("0:")) return null;
        return UnB64(v.Substring(2));
    }

    static string ReadValue(string keyPath, string name)
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(keyPath))
            {
                if (k == null) return null;
                object o = k.GetValue(name);
                return o == null ? null : o.ToString();
            }
        }
        catch { return null; }
    }

    static bool SetValue(string keyPath, string name, string value)
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(keyPath, true))
            {
                if (k == null) return false;
                k.SetValue(name, value, RegistryValueKind.String);
                return true;
            }
        }
        catch { return false; }
    }

    static bool DeleteValue(string keyPath, string name)
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(keyPath, true))
            {
                if (k == null) return true;
                k.DeleteValue(name, false);
                return true;
            }
        }
        catch { return false; }
    }

    // ---------------- 改型号 ----------------
    public static bool Apply(string instance, string newName, out string message)
    {
        message = "";
        if (!Elev.IsAdmin()) { message = "需要管理员权限：请用「以管理员身份运行」启动，或让程序自行提权。"; return false; }

        GpuAdapter a = Find(instance);
        if (a == null) { message = "找不到该显示适配器（可能已更换硬件或驱动重装）。请点「刷新」重试。"; return false; }

        string err = ValidateName(newName);
        if (err != null) { message = err; return false; }
        newName = newName.Trim();

        // 只在第一次修改前备份，保证「恢复」回到的是原始值而不是上一次的伪装值
        if (!File.Exists(BackupFile(a.Instance))) WriteBackup(a);

        StringBuilder log = new StringBuilder();
        bool enumOk = SetValue(@"SYSTEM\CurrentControlSet\Enum\" + a.Instance, "DeviceDesc", newName);
        bool ddOk = SetValue(a.ClassKey, "DriverDesc", newName);
        bool asOk = SetValue(a.ClassKey, "HardwareInformation.AdapterString", newName);
        bool ctOk = SetValue(a.ClassKey, "HardwareInformation.ChipType", newName);

        // 回读校验：不拿返回值当结论
        string back = ReadValue(a.ClassKey, "DriverDesc");
        string backEnum = ReadValue(@"SYSTEM\CurrentControlSet\Enum\" + a.Instance, "DeviceDesc");
        bool ok = enumOk && ddOk && string.Equals(back, newName, StringComparison.Ordinal)
                  && string.Equals(backEnum, newName, StringComparison.Ordinal);

        log.AppendLine(ok ? "已把显示型号改为：" + newName : "写入不完整，请检查是否有安全软件拦截注册表写入。");
        log.AppendLine("  Enum.DeviceDesc        " + (enumOk ? "已写入" : "写入失败"));
        log.AppendLine("  Class.DriverDesc       " + (ddOk ? "已写入" : "写入失败"));
        log.AppendLine("  HardwareInformation.AdapterString  " + (asOk ? "已写入" : "写入失败"));
        log.AppendLine("  HardwareInformation.ChipType       " + (ctOk ? "已写入" : "写入失败"));
        log.AppendLine("  回读 DriverDesc = " + (back ?? "(空)"));
        log.AppendLine(ok ? "无需重启：WMI / 设备管理器 / 任务管理器下一次读取即显示新名称。" : "");
        message = log.ToString();
        return ok;
    }

    public static bool Restore(string instance, out string message)
    {
        message = "";
        if (!Elev.IsAdmin()) { message = "需要管理员权限。"; return false; }
        GpuAdapter a = Find(instance);
        if (a == null) { message = "找不到该显示适配器。"; return false; }
        string file = BackupFile(a.Instance);
        if (!File.Exists(file)) { message = "没有找到修改前的备份，无法自动恢复。\n可回到设备管理器对显卡执行「扫描检测硬件改动」，或重装显卡驱动还原原始名称。"; return false; }

        Dictionary<string, string> kv = ReadIni(file);
        string enumPath = @"SYSTEM\CurrentControlSet\Enum\" + a.Instance;
        bool all = true;
        all &= WriteOrDelete(enumPath, "DeviceDesc", Dec(Get(kv, "devicedesc")));
        all &= WriteOrDelete(a.ClassKey, "DriverDesc", Dec(Get(kv, "driverdesc")));
        all &= WriteOrDelete(a.ClassKey, "HardwareInformation.AdapterString", Dec(Get(kv, "adapterstring")));
        all &= WriteOrDelete(a.ClassKey, "HardwareInformation.ChipType", Dec(Get(kv, "chiptype")));

        string back = ReadValue(a.ClassKey, "DriverDesc");
        string want = Dec(Get(kv, "driverdesc"));
        all &= string.Equals(back, want, StringComparison.Ordinal);
        if (all) { try { File.Delete(file); } catch { } }

        message = all
            ? "已恢复为原始型号：" + (want ?? "(原始值)")
            : "恢复不完整，原始 DriverDesc 应为 " + (want ?? "(空)") + "，当前是 " + (back ?? "(空)") + "。\n可重试一次，或用设备管理器重装显卡驱动。";
        return all;
    }

    static bool WriteOrDelete(string keyPath, string name, string value)
    {
        if (value == null) return DeleteValue(keyPath, name);
        return SetValue(keyPath, name, value);
    }

    // ---------------- 备份文件读写 ----------------
    static Dictionary<string, string> ReadIni(string path)
    {
        Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                int e = raw.IndexOf('=');
                if (e <= 0) continue;
                d[raw.Substring(0, e).Trim()] = raw.Substring(e + 1).Trim();
            }
        }
        catch { }
        return d;
    }

    static string Get(Dictionary<string, string> d, string key)
    {
        string v;
        return d.TryGetValue(key, out v) ? v : null;
    }

    // ---------------- 文本报告（--gpu-list / 界面提示） ----------------
    public static string Report()
    {
        List<GpuAdapter> list = Detect();
        if (list.Count == 0) return "未检测到显示适配器。";
        StringBuilder s = new StringBuilder();
        foreach (GpuAdapter a in list)
        {
            s.AppendLine("适配器：" + a.Name + "  [" + a.Provider + "]");
            s.AppendLine("  实例：" + a.Instance);
            s.AppendLine("  类键：" + a.ClassKey);
            s.AppendLine("  DeviceDesc：" + (a.DeviceDesc ?? "(空)"));
            s.AppendLine("  已伪装：" + (a.Spoofed ? "是（有备份）" : "否"));
        }
        return s.ToString();
    }
}

// ============================================================
//  三角洲 ACE（AntiCheatExpert）
// ============================================================
class AceItem
{
    public string Name;      // 服务名
    public string Display;
    public string ImagePath;
    public bool Driver;      // true = 内核驱动服务
    public int Start;        // 0 Boot | 1 System | 2 Automatic | 3 Demand | 4 Disabled
    public bool Running;

    public string StartText
    {
        get
        {
            switch (Start)
            {
                case 0: return "Boot";
                case 1: return "System";
                case 2: return "自动";
                case 3: return "手动";
                case 4: return "已禁用";
                default: return "未知";
            }
        }
    }
}

static class Scm
{
    [StructLayout(LayoutKind.Sequential)]
    public struct SERVICE_STATUS
    {
        public int dwServiceType, dwCurrentState, dwControlsAccepted, dwWin32ExitCode;
        public int dwServiceSpecificExitCode, dwCheckPoint, dwWaitHint;
    }

    const uint SC_MANAGER_CONNECT = 0x0001;
    const uint SERVICE_QUERY_STATUS = 0x0004, SERVICE_START = 0x0010, SERVICE_STOP = 0x0020;
    const uint SERVICE_CONTROL_STOP = 0x00000001;

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenSCManager(string machine, string database, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr OpenService(IntPtr scm, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool QueryServiceStatus(IntPtr svc, ref SERVICE_STATUS status);
    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool ControlService(IntPtr svc, uint control, ref SERVICE_STATUS status);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool StartService(IntPtr svc, int argCount, string[] argVectors);
    [DllImport("advapi32.dll")]
    static extern bool CloseServiceHandle(IntPtr handle);

    // -1 打不开；1 已停止 2 启动中 3 停止中 4 运行中
    public static int State(string name)
    {
        IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return -1;
        try
        {
            IntPtr svc = OpenService(scm, name, SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero) return -1;
            try
            {
                SERVICE_STATUS st = new SERVICE_STATUS();
                return QueryServiceStatus(svc, ref st) ? st.dwCurrentState : -1;
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    public static bool Stop(string name)
    {
        IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return false;
        try
        {
            IntPtr svc = OpenService(scm, name, SERVICE_STOP | SERVICE_QUERY_STATUS);
            if (svc == IntPtr.Zero) return false;
            try
            {
                SERVICE_STATUS st = new SERVICE_STATUS();
                return ControlService(svc, SERVICE_CONTROL_STOP, ref st);
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    public static bool Start(string name)
    {
        IntPtr scm = OpenSCManager(null, null, SC_MANAGER_CONNECT);
        if (scm == IntPtr.Zero) return false;
        try
        {
            IntPtr svc = OpenService(scm, name, SERVICE_START);
            if (svc == IntPtr.Zero) return false;
            try { return StartService(svc, 0, null); }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }
}

static class AceTool
{
    const string SERVICES = @"SYSTEM\CurrentControlSet\Services";

    static readonly string[] PROC_NAMES = new string[] {
        "SGuard64", "SGuardSvc64", "SGuardUpdate64", "ACE-Service64", "ACE-Tray", "ACE-Client"
    };

    public static string BackupFile { get { return Path.Combine(Cfg.Dir, "ace-backup.txt"); } }

    static bool IsAce(string name, string display, string image)
    {
        string img = (image ?? "").ToLowerInvariant();
        if (img.Length > 0)
        {
            if (img.Contains("anticheatexpert")) return true;
            if (img.Contains("\\ace-boot.sys") || img.Contains("\\ace-base.sys") || img.Contains("\\ace-game.sys")
                || img.Contains("\\ace-advt.sys") || img.Contains("\\ace-core") || img.Contains("\\ace-ssc")) return true;
        }
        if (name.StartsWith("ACE-", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.StartsWith("ace-game", StringComparison.OrdinalIgnoreCase)) return true;
        if (display != null && display.IndexOf("AntiCheatExpert", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    static int IntVal(RegistryKey k, string name, int def)
    {
        try
        {
            object o = k.GetValue(name);
            return o == null ? def : Convert.ToInt32(o);
        }
        catch { return def; }
    }

    public static List<AceItem> Detect()
    {
        List<AceItem> list = new List<AceItem>();
        try
        {
            using (RegistryKey root = Registry.LocalMachine.OpenSubKey(SERVICES))
            {
                if (root == null) return list;
                foreach (string name in root.GetSubKeyNames())
                {
                    using (RegistryKey k = root.OpenSubKey(name))
                    {
                        if (k == null) continue;
                        string image = k.GetValue("ImagePath") as string;
                        string display = k.GetValue("DisplayName") as string;
                        if (!IsAce(name, display, image)) continue;

                        int type = IntVal(k, "Type", 0);
                        AceItem it = new AceItem();
                        it.Name = name;
                        it.Display = string.IsNullOrEmpty(display) ? name : display;
                        it.ImagePath = image ?? "";
                        it.Driver = (type & 0x0F) == 1 || (type & 0x0F) == 2;
                        it.Start = IntVal(k, "Start", 3);
                        int st = Scm.State(name);
                        it.Running = st == 4;
                        list.Add(it);
                    }
                }
            }
        }
        catch { }
        list.Sort(delegate(AceItem x, AceItem y) { return string.Compare(x.Name, y.Name, StringComparison.OrdinalIgnoreCase); });
        return list;
    }

    public static int ProcessCount() { return RunningProcesses().Count; }

    public static List<Process> RunningProcesses()
    {
        List<Process> found = new List<Process>();
        try
        {
            foreach (Process p in Process.GetProcesses())
            {
                bool hit = false;
                try
                {
                    string n = p.ProcessName;
                    foreach (string want in PROC_NAMES)
                        if (string.Equals(n, want, StringComparison.OrdinalIgnoreCase)) { hit = true; break; }
                    if (!hit && n.StartsWith("ACE-", StringComparison.OrdinalIgnoreCase)) hit = true;
                }
                catch { hit = false; }
                if (hit) found.Add(p); else { try { p.Dispose(); } catch { } }
            }
        }
        catch { }
        return found;
    }

    // ---------------- 限制 ----------------
    public static bool Limit(out string message)
    {
        message = "";
        if (!Elev.IsAdmin()) { message = "需要管理员权限：请「以管理员身份运行」，或让程序自行提权。"; return false; }

        List<AceItem> items = Detect();
        if (items.Count == 0) { message = "没有检测到 ACE 组件。ACE 未安装、或已被游戏客户端卸载。"; return false; }

        // 第一次限制前把原始启动类型与运行状态备份下来
        if (!File.Exists(BackupFile)) SaveBackup(items);

        StringBuilder log = new StringBuilder();
        int changed = 0, skipped = 0;
        foreach (AceItem it in items)
        {
            // 启动型（Boot/System）驱动保持原样：它们在开机阶段加载，硬禁可能影响启动，也不在「功能限制」范围内
            if (it.Driver && it.Start <= 1)
            {
                log.AppendLine("跳过 " + it.Name + "（" + it.StartText + " 启动型驱动，保持系统稳定）");
                skipped++;
                continue;
            }
            if (it.Start == 4) { log.AppendLine("已禁用 " + it.Name + "（此前已限制）"); continue; }
            if (!it.Driver && it.Running) Scm.Stop(it.Name);
            if (SetStart(it.Name, 4)) { changed++; log.AppendLine("禁用 " + (it.Driver ? "驱动 " : "服务 ") + it.Name + "（原 " + it.StartText + "）"); }
            else log.AppendLine("写入失败 " + it.Name + "（可能有安全软件保护服务配置）");
        }

        int killed = 0;
        foreach (Process p in RunningProcesses())
        {
            try { p.Kill(); killed++; } catch { }
            finally { try { p.Dispose(); } catch { } }
        }

        log.AppendLine("结束 ACE 常驻进程 " + killed + " 个；本次改动 " + changed + " 项，跳过 " + skipped + " 项。");
        log.AppendLine("备份：ace-backup.txt（点「恢复 ACE」可原样还原）。");
        message = log.ToString();
        return changed > 0 || killed > 0;
    }

    static void SaveBackup(List<AceItem> items)
    {
        try
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine("# DeltaFilter ACE 备份：服务名\t类型(s/d)\t原启动类型\t限制前是否运行");
            foreach (AceItem it in items)
                s.AppendLine(it.Name + "\t" + (it.Driver ? "d" : "s") + "\t" + it.Start + "\t" + (it.Running ? "1" : "0"));
            File.WriteAllText(BackupFile, s.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    static bool SetStart(string serviceName, int start)
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(SERVICES + "\\" + serviceName, true))
            {
                if (k == null) return false;
                k.SetValue("Start", start, RegistryValueKind.DWord);
                return Convert.ToInt32(k.GetValue("Start")) == start;
            }
        }
        catch { return false; }
    }

    // ---------------- 恢复 ----------------
    public static bool Restore(out string message)
    {
        message = "";
        if (!Elev.IsAdmin()) { message = "需要管理员权限。"; return false; }
        if (!File.Exists(BackupFile))
        {
            message = "没有找到限制前的备份。\nACE 会在下次启动游戏时自行校验并修复服务；若仍报反作弊异常，请在游戏启动器里点「修复」，或重装 ACE。";
            return false;
        }

        StringBuilder log = new StringBuilder();
        int restored = 0, failed = 0;
        try
        {
            foreach (string raw in File.ReadAllLines(BackupFile, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] f = line.Split('\t');
                if (f.Length < 4) continue;
                string name = f[0];
                bool driver = f[1] == "d";
                int start;
                if (!int.TryParse(f[2], out start)) continue;
                bool wasRunning = f[3] == "1";

                if (SetStart(name, start))
                {
                    restored++;
                    if (!driver && wasRunning) Scm.Start(name);
                }
                else failed++;
            }
        }
        catch (Exception ex) { message = "读取备份失败：" + ex.Message; return false; }

        if (failed == 0) { try { File.Delete(BackupFile); } catch { } }
        message = (failed == 0 ? "已恢复 " + restored + " 项 ACE 组件的启动类型" : "已恢复 " + restored + " 项，失败 " + failed + " 项")
                + "。下次进入游戏时 ACE 会随游戏重新加载。";
        return failed == 0 && restored > 0;
    }

    // ---------------- 文本报告 ----------------
    public static string Report()
    {
        List<AceItem> items = Detect();
        StringBuilder s = new StringBuilder();
        s.AppendLine("ACE 组件 " + items.Count + " 个；运行中进程 " + ProcessCount() + " 个。");
        foreach (AceItem it in items)
            s.AppendLine("  " + (it.Driver ? "驱动 " : "服务 ") + it.Name + "  Start=" + it.Start + "(" + it.StartText + ")  "
                         + (it.Running ? "运行中" : "未运行") + "  " + it.ImagePath);
        foreach (Process p in RunningProcesses())
        {
            s.AppendLine("  进程 " + p.ProcessName + " PID=" + p.Id);
            try { p.Dispose(); } catch { }
        }
        s.AppendLine("备份：" + (File.Exists(BackupFile) ? "有（已限制过）" : "无"));
        return s.ToString();
    }
}
