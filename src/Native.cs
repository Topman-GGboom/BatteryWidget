using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BatteryWidget
{
    internal static class Native
    {
        // ---------- SetupAPI ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
            public DEVPROPKEY(string g, uint p) { fmtid = new Guid(g); pid = p; }
            public override string ToString() { return "{" + fmtid.ToString("D").ToUpperInvariant() + "} " + pid; }
        }

        public const uint DIGCF_PRESENT = 0x2;
        public const uint DIGCF_ALLCLASSES = 0x4;
        public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        public const uint DEVPROP_TYPE_BYTE = 0x3;
        public const uint DEVPROP_TYPE_GUID = 0xD;
        public const uint DEVPROP_TYPE_STRING = 0x12;

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetupDiGetClassDevsW")]
        public static extern IntPtr SetupDiGetClassDevsByClass(ref Guid classGuid, string enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref SP_DEVINFO_DATA data);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA data, StringBuilder id, int size, out int required);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA data, ref DEVPROPKEY key,
            out uint propType, byte[] buffer, uint bufferSize, out uint requiredSize, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiGetDevicePropertyKeys(IntPtr set, ref SP_DEVINFO_DATA data,
            [Out] DEVPROPKEY[] keys, uint keyCount, out uint requiredCount, uint flags);

        // ---------- DevQuery (cfgmgr32, Win10 1809+) ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPCOMPKEY
        {
            public DEVPROPKEY Key;
            public int Store;          // 0 = DEVPROP_STORE_SYSTEM
            public IntPtr LocaleName;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROPERTY
        {
            public DEVPROPCOMPKEY CompKey;
            public uint Type;
            public uint BufferSize;
            public IntPtr Buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEV_OBJECT
        {
            public int ObjectType;
            public IntPtr pszObjectId;
            public uint cPropertyCount;
            public IntPtr pProperties;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEVPROP_FILTER_EXPRESSION
        {
            public int Operator;
            public DEVPROPERTY Property;
        }

        public const int DevObjectTypeAEP = 5;
        public const int DevObjectTypeDeviceContainer = 2;
        public const int DEVPROP_OPERATOR_EQUALS = 1;
        public const uint DEVPROP_TYPE_BOOLEAN = 0x11;

        [DllImport("cfgmgr32.dll")]
        public static extern int DevGetObjects(int objectType, int queryFlags, uint cRequestedProperties,
            [In] DEVPROPCOMPKEY[] requestedProperties, uint cFilterExpressionCount,
            [In] DEVPROP_FILTER_EXPRESSION[] filter, out uint objectCount, out IntPtr objects);

        [DllImport("cfgmgr32.dll")]
        public static extern void DevFreeObjects(uint objectCount, IntPtr objects);

        // ---------- Windows ----------
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int WM_EXITSIZEMOVE = 0x0232;
        public const int WM_DEVICECHANGE = 0x0219;
        public const int WM_DISPLAYCHANGE = 0x007E;
        public const int WM_SETTINGCHANGE = 0x001A;
        public const int MA_NOACTIVATE = 3;
        public const int HTCAPTION = 2;
        public const uint SWP_NOZORDER = 0x4;
        public static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        public const int GWLP_HWNDPARENT = -8;

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x, y, cx, cy;
            public uint flags;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowW(string cls, string title);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        private static extern IntPtr SetWindowLongPtr64(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong32(IntPtr hwnd, int index, int value);

        public static void SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value)
        {
            if (IntPtr.Size == 8) SetWindowLongPtr64(hwnd, index, value);
            else SetWindowLong32(hwnd, index, value.ToInt32());
        }

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageW(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int RegisterWindowMessageW(string name);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll")]
        public static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        // ---------- Composition (毛玻璃) ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        public const int WCA_ACCENT_POLICY = 19;
        public const int ACCENT_ENABLE_TRANSPARENTGRADIENT = 2;
        public const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWCP_ROUND = 2;

        // ---------- GDI ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

        [DllImport("gdi32.dll")]
        public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr obj);

        [DllImport("gdi32.dll")]
        public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);

        public const uint SRCCOPY = 0x00CC0020;
    }
}
