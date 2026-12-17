using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace BatteryWidget
{
    public enum DeviceKind { Auto = 0, Keyboard = 1, Mouse = 2, Headset = 3, Gamepad = 4, Other = 5 }

    public class BatteryDevice
    {
        public string Key;          // 用于记住设置的稳定标识
        public string DetectedName; // 系统里的名称
        public int Level;           // 0-100
        public DeviceKind DetectedKind;
        public bool Connected;
    }

    /// <summary>
    /// 读取方式与 Windows「设置 → 蓝牙和其他设备」一致：
    /// 读取设备节点上的电量属性 {104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2。
    /// </summary>
    internal static class DeviceReader
    {
        static readonly Native.DEVPROPKEY PKEY_Battery = new Native.DEVPROPKEY("104EA319-6EE2-4701-BD47-8DDBF425BBE5", 2);
        static readonly Native.DEVPROPKEY PKEY_FriendlyName = new Native.DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly Native.DEVPROPKEY PKEY_DeviceDesc = new Native.DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 2);
        static readonly Native.DEVPROPKEY PKEY_BusReportedDesc = new Native.DEVPROPKEY("540b947e-8b40-45bc-a8a2-6a0b894cbda2", 4);
        static readonly Native.DEVPROPKEY PKEY_ContainerId = new Native.DEVPROPKEY("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);

        static readonly Guid ClsKeyboard = new Guid("4D36E96B-E325-11CE-BFC1-08002BE10318");
        static readonly Guid ClsMouse = new Guid("4D36E96F-E325-11CE-BFC1-08002BE10318");
        static readonly Guid ClsHid = new Guid("745a17a0-74d3-11d0-b6fe-00a0c90f57da");
        static readonly Guid ClsMedia = new Guid("4d36e96c-e325-11ce-bfc1-08002be10318");
        static readonly Guid ClsAudioEndpoint = new Guid("c166523c-fe0c-4a94-a586-f1a80cfbbf3e");
        static readonly Guid ClsXna = new Guid("d61ca365-5af4-4486-998b-9db4734c6ca3");
        static readonly Guid ClsXbox = new Guid("05f5cfe2-4733-4950-a6bb-07aad01a3a84");
        static readonly Guid ClsBluetooth = new Guid("e0cbf06c-cd8b-4647-bb8a-263b43f0f974");
        static readonly Guid NullContainer = new Guid("00000000-0000-0000-ffff-ffffffffffff");

        internal class Node
        {
            public string Id = "";
            public Guid Class;
            public Guid Container;
            public int Battery = -1;
            public int BleConnected = -1;
            public string Friendly, Desc, BusDesc;
            public List<string> ByteProps; // 仅诊断用
            public bool HasContainer { get { return Container != Guid.Empty && Container != NullContainer; } }
        }

        // 蓝牙 LE 设备节点上的“已连接”标记（1=已连接，0=未连接），本机直接读取，无需扫描
        static readonly Native.DEVPROPKEY PKEY_BleConnected = new Native.DEVPROPKEY("995EF0B0-7EB3-4A8B-B9CE-068BB3F4AF69", 4);
        // 设备容器的“已连接”属性（经典蓝牙用），也是本机数据
        static readonly Native.DEVPROPKEY PKEY_Container_IsConnected = new Native.DEVPROPKEY("78C34FC8-104A-4ACA-9EA4-524D52996E57", 55);

        /// <summary>读取所有设备容器的连接状态。失败返回 null。</summary>
        internal static Dictionary<Guid, bool> QueryContainerConnected()
        {
            IntPtr objects = IntPtr.Zero;
            uint count = 0;
            try
            {
                var req = new[] { new Native.DEVPROPCOMPKEY { Key = PKEY_Container_IsConnected } };
                int hr = Native.DevGetObjects(Native.DevObjectTypeDeviceContainer, 0, 1, req, 0, null, out count, out objects);
                if (hr != 0) return null;
                var map = new Dictionary<Guid, bool>();
                int objSize = Marshal.SizeOf(typeof(Native.DEV_OBJECT));
                int propSize = Marshal.SizeOf(typeof(Native.DEVPROPERTY));
                for (int i = 0; i < count; i++)
                {
                    var o = (Native.DEV_OBJECT)Marshal.PtrToStructure(new IntPtr(objects.ToInt64() + (long)i * objSize), typeof(Native.DEV_OBJECT));
                    if (o.pszObjectId == IntPtr.Zero) continue;
                    Guid id;
                    try { id = new Guid(Marshal.PtrToStringUni(o.pszObjectId)); } catch { continue; }
                    for (int j = 0; j < o.cPropertyCount; j++)
                    {
                        var pr = (Native.DEVPROPERTY)Marshal.PtrToStructure(new IntPtr(o.pProperties.ToInt64() + (long)j * propSize), typeof(Native.DEVPROPERTY));
                        if (pr.Buffer == IntPtr.Zero || pr.BufferSize == 0 || pr.Type != Native.DEVPROP_TYPE_BOOLEAN) continue;
                        if (pr.CompKey.Key.fmtid == PKEY_Container_IsConnected.fmtid && pr.CompKey.Key.pid == PKEY_Container_IsConnected.pid)
                            map[id] = Marshal.ReadByte(pr.Buffer) != 0;
                    }
                }
                return map;
            }
            catch { return null; }
            finally
            {
                if (objects != IntPtr.Zero) try { Native.DevFreeObjects(count, objects); } catch { }
            }
        }

        static byte[] GetProp(IntPtr set, ref Native.SP_DEVINFO_DATA d, Native.DEVPROPKEY key, out uint type, out int len)
        {
            uint req;
            len = 0;
            byte[] buf = new byte[512];
            if (!Native.SetupDiGetDevicePropertyW(set, ref d, ref key, out type, buf, (uint)buf.Length, out req, 0))
            {
                if (Marshal.GetLastWin32Error() == 122 && req > 0 && req < 65536)
                {
                    buf = new byte[req];
                    if (!Native.SetupDiGetDevicePropertyW(set, ref d, ref key, out type, buf, req, out req, 0)) return null;
                }
                else return null;
            }
            len = (int)req;
            return buf;
        }

        static string GetString(IntPtr set, ref Native.SP_DEVINFO_DATA d, Native.DEVPROPKEY key)
        {
            uint type; int len;
            byte[] b = GetProp(set, ref d, key, out type, out len);
            if (b == null || type != Native.DEVPROP_TYPE_STRING || len < 2) return null;
            string s = Encoding.Unicode.GetString(b, 0, len).TrimEnd('\0').Trim();
            return s.Length == 0 ? null : s;
        }

        internal static List<Node> EnumerateNodes(bool diagnostics)
        {
            var list = new List<Node>();
            IntPtr set = Native.SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_ALLCLASSES);
            if (set == Native.INVALID_HANDLE_VALUE || set == IntPtr.Zero) return list;
            try
            {
                var d = new Native.SP_DEVINFO_DATA();
                d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                var sb = new StringBuilder(1024);
                for (uint i = 0; Native.SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    var n = new Node();
                    n.Class = d.ClassGuid;
                    int req;
                    sb.Length = 0;
                    if (Native.SetupDiGetDeviceInstanceIdW(set, ref d, sb, sb.Capacity, out req)) n.Id = sb.ToString();

                    uint type; int len;
                    byte[] b = GetProp(set, ref d, PKEY_ContainerId, out type, out len);
                    if (b != null && type == Native.DEVPROP_TYPE_GUID && len >= 16)
                    {
                        byte[] g = new byte[16];
                        Array.Copy(b, g, 16);
                        n.Container = new Guid(g);
                    }

                    b = GetProp(set, ref d, PKEY_Battery, out type, out len);
                    if (b != null && type == Native.DEVPROP_TYPE_BYTE && len >= 1 && b[0] <= 100) n.Battery = b[0];
                    if (n.Battery >= 0)
                    {
                        b = GetProp(set, ref d, PKEY_BleConnected, out type, out len);
                        if (b != null && len >= 1 && (type == Native.DEVPROP_TYPE_BYTE || type == Native.DEVPROP_TYPE_BOOLEAN))
                            n.BleConnected = b[0] != 0 ? 1 : 0;
                    }

                    bool interesting = n.Battery >= 0 || n.Class == ClsKeyboard || n.Class == ClsMouse ||
                                       n.Class == ClsBluetooth || n.Class == ClsHid || diagnostics;
                    if (interesting)
                    {
                        n.Friendly = GetString(set, ref d, PKEY_FriendlyName);
                        n.Desc = GetString(set, ref d, PKEY_DeviceDesc);
                        n.BusDesc = GetString(set, ref d, PKEY_BusReportedDesc);
                    }

                    if (diagnostics && (n.Battery >= 0 || n.Class == ClsKeyboard || n.Class == ClsMouse || n.Class == ClsBluetooth || n.Class == ClsHid))
                        n.ByteProps = ReadByteProps(set, ref d);

                    list.Add(n);
                    d = new Native.SP_DEVINFO_DATA();
                    d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                }
            }
            finally
            {
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            return list;
        }

        static List<string> ReadByteProps(IntPtr set, ref Native.SP_DEVINFO_DATA d)
        {
            var result = new List<string>();
            uint count;
            Native.SetupDiGetDevicePropertyKeys(set, ref d, null, 0, out count, 0);
            if (count == 0 || count > 4096) return result;
            var keys = new Native.DEVPROPKEY[count];
            if (!Native.SetupDiGetDevicePropertyKeys(set, ref d, keys, count, out count, 0)) return result;
            foreach (var k in keys)
            {
                uint type; int len;
                byte[] b = GetProp(set, ref d, k, out type, out len);
                if (b != null && type == Native.DEVPROP_TYPE_BYTE && len >= 1)
                    result.Add(k + " = " + b[0]);
                else if (b != null && type == Native.DEVPROP_TYPE_BOOLEAN && len >= 1)
                    result.Add(k + " = " + (b[0] != 0 ? "true" : "false"));
            }
            return result;
        }

        static readonly string[] GenericWords =
        {
            "hid", "usb 输入设备", "usb input device", "输入设备", "input device", "符合", "compliant",
            "bluetooth le", "generic", "通用", "receiver", "接收器", "composite", "复合", "gatt", "低功耗"
        };

        static bool IsGeneric(string s)
        {
            if (string.IsNullOrEmpty(s)) return true;
            string l = s.ToLowerInvariant();
            foreach (var w in GenericWords) if (l.Contains(w)) return true;
            return false;
        }

        static DeviceKind KindFromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return DeviceKind.Auto;
            string l = name.ToLowerInvariant();
            if (l.Contains("键盘") || l.Contains("keyboard") || l.Contains("keys") || l.Contains(" kb")) return DeviceKind.Keyboard;
            if (l.Contains("鼠标") || l.Contains("mouse") || l.Contains("mice") || l.Contains("trackball") || l.Contains("trackpad")) return DeviceKind.Mouse;
            if (l.Contains("耳机") || l.Contains("buds") || l.Contains("airpods") || l.Contains("headset") || l.Contains("headphone") ||
                l.Contains("音箱") || l.Contains("speaker") || l.Contains("earphone")) return DeviceKind.Headset;
            if (l.Contains("手柄") || l.Contains("controller") || l.Contains("gamepad") || l.Contains("xbox")) return DeviceKind.Gamepad;
            return DeviceKind.Auto;
        }

        public static List<BatteryDevice> Read()
        {
            var nodes = EnumerateNodes(false);

            // 系统设备容器的连接状态（本机数据，不扫描）
            Dictionary<Guid, bool> containerConnected = null;
            if (nodes.Any(n => n.Battery >= 0 && n.HasContainer))
                containerConnected = QueryContainerConnected();

            var byContainer = new Dictionary<Guid, List<Node>>();
            foreach (var n in nodes)
            {
                if (!n.HasContainer) continue;
                List<Node> l;
                if (!byContainer.TryGetValue(n.Container, out l)) { l = new List<Node>(); byContainer[n.Container] = l; }
                l.Add(n);
            }

            // 同一个物理设备（同一个容器）只取一个电量节点
            var groups = new Dictionary<string, List<Node>>();
            var order = new List<string>();
            foreach (var n in nodes)
            {
                if (n.Battery < 0) continue;
                string g = n.HasContainer ? "C" + n.Container.ToString("N") : "I" + n.Id;
                List<Node> l;
                if (!groups.TryGetValue(g, out l)) { l = new List<Node>(); groups[g] = l; order.Add(g); }
                l.Add(n);
            }

            var result = new List<BatteryDevice>();
            foreach (var g in order)
            {
                var bat = groups[g];
                Node main = bat[0];
                List<Node> siblings = main.HasContainer ? byContainer[main.Container] : new List<Node> { main };

                // 名称：优先找一个“像样”的名字
                var candidates = new List<string>();
                foreach (var n in bat) { candidates.Add(n.Friendly); candidates.Add(n.BusDesc); }
                foreach (var n in siblings) candidates.Add(n.Friendly);
                foreach (var n in siblings) candidates.Add(n.BusDesc);
                string name = candidates.FirstOrDefault(s => !IsGeneric(s));
                if (name == null) name = main.Friendly ?? main.BusDesc ?? main.Desc ?? "未知设备";

                // 类型
                DeviceKind kind = KindFromName(name);
                bool hasKb = siblings.Any(s => s.Class == ClsKeyboard);
                bool hasMouse = siblings.Any(s => s.Class == ClsMouse);
                if (kind == DeviceKind.Auto)
                {
                    if (hasKb && !hasMouse) kind = DeviceKind.Keyboard;
                    else if (hasMouse && !hasKb) kind = DeviceKind.Mouse;
                    else if (hasKb && hasMouse)
                    {
                        // 同时有键盘和鼠标接口时，看第一个 HID 集合(COL01…)是哪种
                        var first = siblings.Where(x => x.Class == ClsKeyboard || x.Class == ClsMouse)
                                            .OrderBy(x => ColIndex(x.Id)).First();
                        kind = first.Class == ClsKeyboard ? DeviceKind.Keyboard : DeviceKind.Mouse;
                    }
                    else if (siblings.Any(s => s.Class == ClsAudioEndpoint || s.Class == ClsMedia)) kind = DeviceKind.Headset;
                    else if (siblings.Any(s => s.Class == ClsXna || s.Class == ClsXbox)) kind = DeviceKind.Gamepad;
                    else kind = DeviceKind.Other;
                }

                // 连接状态：
                //  1) 系统容器状态为已连接，或
                //  2) 容器里出现了真正的 HID 接口节点(HID\...)——蓝牙键鼠只有连上时才有这些节点
                //  非蓝牙设备（如 2.4G 接收器）视为已连接
                bool connected = true;
                if (main.Id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) && main.HasContainer)
                {
                    bool cc;
                    bool byCont = containerConnected != null && containerConnected.TryGetValue(main.Container, out cc) && cc;
                    bool byHid = siblings.Any(x => x.Id.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase));
                    connected = byCont || byHid;
                }

                bool isBluetooth = main.Id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase);
                string key = (isBluetooth && main.HasContainer) ? "C" + main.Container.ToString("N") : "N" + name;

                result.Add(new BatteryDevice
                {
                    Key = key,
                    DetectedName = name,
                    Level = main.Battery,
                    DetectedKind = kind,
                    Connected = connected
                });
            }
            return result;
        }

        /// <summary>
        /// 轻量检查：只遍历蓝牙类设备，读电量节点的连接标记和电量，拼成一个签名。
        /// 签名变化说明有设备连接/断开或电量变化，需要完整刷新。
        /// </summary>
        public static string ConnectionSignature()
        {
            var sb = new StringBuilder();
            Guid cls = ClsBluetooth;
            IntPtr set = Native.SetupDiGetClassDevsByClass(ref cls, null, IntPtr.Zero, Native.DIGCF_PRESENT);
            if (set == Native.INVALID_HANDLE_VALUE || set == IntPtr.Zero) return "";
            try
            {
                var d = new Native.SP_DEVINFO_DATA();
                d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                for (uint i = 0; Native.SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    uint type; int len;
                    byte[] b = GetProp(set, ref d, PKEY_Battery, out type, out len);
                    if (b != null && type == Native.DEVPROP_TYPE_BYTE && len >= 1)
                    {
                        sb.Append(d.DevInst).Append(':').Append(b[0]);
                        byte[] c = GetProp(set, ref d, PKEY_BleConnected, out type, out len);
                        sb.Append(':').Append(c != null && len >= 1 ? c[0].ToString() : "-").Append(';');
                    }
                    d = new Native.SP_DEVINFO_DATA();
                    d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }

            // 再加上所有 HID 接口节点：蓝牙键鼠连上/断开时这些节点会出现/消失
            IntPtr hidSet = Native.SetupDiGetClassDevsW(IntPtr.Zero, "HID", IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_ALLCLASSES);
            if (hidSet != Native.INVALID_HANDLE_VALUE && hidSet != IntPtr.Zero)
            {
                try
                {
                    var d = new Native.SP_DEVINFO_DATA();
                    d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                    sb.Append("|");
                    for (uint i = 0; Native.SetupDiEnumDeviceInfo(hidSet, i, ref d); i++)
                    {
                        sb.Append(d.DevInst).Append(',');
                        d = new Native.SP_DEVINFO_DATA();
                        d.cbSize = (uint)Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                    }
                }
                finally { Native.SetupDiDestroyDeviceInfoList(hidSet); }
            }
            return sb.ToString();
        }

        static int ColIndex(string id)
        {
            int i = id.IndexOf("&COL", StringComparison.OrdinalIgnoreCase);
            int v;
            if (i >= 0 && id.Length >= i + 6 && int.TryParse(id.Substring(i + 4, 2), System.Globalization.NumberStyles.HexNumber, null, out v)) return v;
            return 999;
        }

        public static string BuildDiagnostics()
        {
            var sb = new StringBuilder();
            sb.AppendLine("电量悬浮窗 诊断信息  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("系统: " + Environment.OSVersion + "  64位进程: " + Environment.Is64BitProcess);
            sb.AppendLine();
            sb.AppendLine("=== 识别结果 ===");
            try
            {
                foreach (var d in Read())
                    sb.AppendLine(string.Format("{0} | {1}% | {2} | {3} | key={4}", d.DetectedName, d.Level, d.DetectedKind,
                        d.Connected ? "已连接" : "未连接", d.Key));
            }
            catch (Exception ex) { sb.AppendLine("读取失败: " + ex); }

            sb.AppendLine();
            sb.AppendLine("=== 设备容器连接状态（仅列出有电量的设备） ===");
            var diagNodes = EnumerateNodes(false);
            var cmap = QueryContainerConnected();
            if (cmap == null) sb.AppendLine("查询失败");
            else foreach (var n in diagNodes.Where(x => x.Battery >= 0 && x.HasContainer))
            {
                bool v;
                bool hid = diagNodes.Any(x => x.HasContainer && x.Container == n.Container &&
                                              x.Id.StartsWith("HID\\", StringComparison.OrdinalIgnoreCase));
                sb.AppendLine(string.Format("{0} | LE标记={1} | 容器状态={2} | HID接口={3}", n.Friendly,
                    n.BleConnected, cmap.TryGetValue(n.Container, out v) ? (v ? "已连接" : "未连接") : "无", hid ? "有" : "无"));
            }

            sb.AppendLine();
            sb.AppendLine("=== 带电量属性的设备节点 / 键盘 / 鼠标 / HID / 蓝牙 节点 ===");
            var nodes = EnumerateNodes(true);
            foreach (var n in nodes)
            {
                if (n.ByteProps == null) continue;
                sb.AppendLine(string.Format("[{0}] {1}", ClassName(n.Class), n.Id));
                sb.AppendLine(string.Format("    名称={0} | 描述={1} | 总线描述={2} | 容器={3} | 电量={4}",
                    n.Friendly, n.Desc, n.BusDesc, n.HasContainer ? n.Container.ToString() : "-", n.Battery));
                foreach (var p in n.ByteProps) sb.AppendLine("    " + p);
            }
            return sb.ToString();
        }

        static string ClassName(Guid g)
        {
            if (g == ClsKeyboard) return "Keyboard";
            if (g == ClsMouse) return "Mouse";
            if (g == ClsHid) return "HIDClass";
            if (g == ClsBluetooth) return "Bluetooth";
            if (g == ClsMedia) return "Media";
            if (g == ClsAudioEndpoint) return "AudioEndpoint";
            return g.ToString();
        }
    }
}
