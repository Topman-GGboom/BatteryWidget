using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace BatteryWidget
{
    public class DevicePref
    {
        public bool Hidden;
        public DeviceKind Kind = DeviceKind.Auto;
        public string Name = ""; // 空 = 用系统名称
        public DevicePref Clone() { return new DevicePref { Hidden = Hidden, Kind = Kind, Name = Name }; }
    }

    public class AppSettings
    {
        public int RefreshMinutes = 5;
        public int Opacity = 45;      // 背景不透明度 0-100
        public int ScalePct = 100;    // 75-200
        public bool Blur = true;      // true=毛玻璃 false=半透明
        public bool Locked = false;
        public bool LowBatteryNotify = true;
        public int X = int.MinValue, Y = int.MinValue;
        public Dictionary<string, DevicePref> Devices = new Dictionary<string, DevicePref>();

        public const int LowThreshold = 20;
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "BatteryWidget";

        static string _dir;
        public static string Dir
        {
            get
            {
                if (_dir != null) return _dir;
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                if (CanWrite(exeDir)) _dir = exeDir;
                else
                {
                    _dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryWidget");
                    Directory.CreateDirectory(_dir);
                }
                return _dir;
            }
        }

        static string FilePath { get { return Path.Combine(Dir, "BatteryWidget.ini"); } }

        static bool CanWrite(string dir)
        {
            try
            {
                string p = Path.Combine(dir, ".write_test");
                File.WriteAllText(p, "1");
                File.Delete(p);
                return true;
            }
            catch { return false; }
        }

        public DevicePref Pref(string key)
        {
            DevicePref p;
            if (!Devices.TryGetValue(key, out p)) { p = new DevicePref(); Devices[key] = p; }
            return p;
        }

        public AppSettings Clone()
        {
            var c = (AppSettings)MemberwiseClone();
            c.Devices = new Dictionary<string, DevicePref>();
            foreach (var kv in Devices) c.Devices[kv.Key] = kv.Value.Clone();
            return c;
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = raw.Substring(0, eq).Trim(), v = raw.Substring(eq + 1);
                    int iv; int.TryParse(v.Trim(), out iv);
                    switch (k)
                    {
                        case "RefreshMinutes": s.RefreshMinutes = Clamp(iv, 1, 120); break;
                        case "Opacity": s.Opacity = Clamp(iv, 0, 100); break;
                        case "ScalePct": s.ScalePct = Clamp(iv, 75, 200); break;
                        case "Blur": s.Blur = iv != 0; break;
                        case "Locked": s.Locked = iv != 0; break;
                        case "LowBatteryNotify": s.LowBatteryNotify = iv != 0; break;
                        case "X": s.X = iv; break;
                        case "Y": s.Y = iv; break;
                        case "Device":
                            var parts = v.Split('\t');
                            if (parts.Length >= 4)
                            {
                                int kind; int.TryParse(parts[2], out kind);
                                s.Devices[parts[0]] = new DevicePref
                                {
                                    Hidden = parts[1] == "1",
                                    Kind = (DeviceKind)Clamp(kind, 0, 5),
                                    Name = parts[3]
                                };
                            }
                            break;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("RefreshMinutes=" + RefreshMinutes);
                sb.AppendLine("Opacity=" + Opacity);
                sb.AppendLine("ScalePct=" + ScalePct);
                sb.AppendLine("Blur=" + (Blur ? 1 : 0));
                sb.AppendLine("Locked=" + (Locked ? 1 : 0));
                sb.AppendLine("LowBatteryNotify=" + (LowBatteryNotify ? 1 : 0));
                sb.AppendLine("X=" + X);
                sb.AppendLine("Y=" + Y);
                foreach (var kv in Devices)
                {
                    var p = kv.Value;
                    if (!p.Hidden && p.Kind == DeviceKind.Auto && string.IsNullOrEmpty(p.Name)) continue;
                    sb.AppendLine("Device=" + kv.Key.Replace('\t', ' ') + "\t" + (p.Hidden ? "1" : "0") + "\t" + (int)p.Kind + "\t" +
                                  (p.Name ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
                }
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // ---------- 开机自启动（当前用户）----------
        public static bool AutoStart
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        var v = k == null ? null : k.GetValue(RunName) as string;
                        return v != null && v.IndexOf(System.Windows.Forms.Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue(RunName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                        else if (k.GetValue(RunName) != null) k.DeleteValue(RunName, false);
                    }
                }
                catch { }
            }
        }
    }
}
