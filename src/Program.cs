using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("电量悬浮窗")]
[assembly: System.Reflection.AssemblyProduct("BatteryWidget")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace BatteryWidget
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "BatteryWidget_SingleInstance_7F3A1C", out created))
            {
                if (!created) return; // 已经在运行
                try { Native.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (o, e) => Log(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (o, e) => Log(e.ExceptionObject as Exception);
                Application.Run(new TrayApp());
            }
        }

        internal static void Log(Exception ex)
        {
            try
            {
                File.AppendAllText(Path.Combine(AppSettings.Dir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }
    }

    /// <summary>接收 Explorer 重启广播（TaskbarCreated）的隐藏窗口。</summary>
    internal class BroadcastListener : NativeWindow
    {
        readonly int _taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
        public event EventHandler ExplorerRestarted;
        public event EventHandler DeviceChanged;

        public BroadcastListener()
        {
            CreateHandle(new CreateParams { Caption = "BatteryWidgetListener", ExStyle = Native.WS_EX_TOOLWINDOW });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == _taskbarCreated && ExplorerRestarted != null) ExplorerRestarted(this, EventArgs.Empty);
            if (m.Msg == Native.WM_DEVICECHANGE && DeviceChanged != null) DeviceChanged(this, EventArgs.Empty);
            base.WndProc(ref m);
        }
    }

    internal class TrayApp : ApplicationContext
    {
        AppSettings _s;
        WidgetForm _widget;
        readonly NotifyIcon _tray;
        readonly ContextMenuStrip _menu;
        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer _recreate = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly BroadcastListener _listener;
        readonly Dictionary<string, BatteryDevice> _known = new Dictionary<string, BatteryDevice>();
        readonly HashSet<string> _notified = new HashSet<string>();
        readonly HashSet<string> _everConnected = new HashSet<string>(); // 本次运行中连接过的设备
        readonly Control _ui = new Control();
        bool _refreshing, _refreshAgain;
        DateTime _lastUpdate = DateTime.MinValue;
        // 设备变化后：2.5 秒、10 秒、30 秒各刷新一次（蓝牙连上后电量要过几秒才有）
        readonly System.Windows.Forms.Timer _followUp = new System.Windows.Forms.Timer();
        int _followStep;
        static readonly int[] FollowDelays = { 2500, 7500, 20000 };
        // 每 30 秒轻量检查蓝牙设备连接状态
        readonly System.Windows.Forms.Timer _watch = new System.Windows.Forms.Timer { Interval = 30000 };
        string _lastSignature;
        bool _watching;
        ToolStripMenuItem _miLock, _miToggle;
        SettingsForm _settingsForm;
        IntPtr _trayIconHandle = IntPtr.Zero;
        bool _widgetHidden;

        public TrayApp()
        {
            _s = AppSettings.Load();
            _ui.CreateControl();
            var h = _ui.Handle; // 确保句柄已创建，供后台线程回调

            _menu = new ContextMenuStrip();
            _menu.Items.Add("立即刷新", null, (o, e) => Refresh());
            _miToggle = new ToolStripMenuItem("隐藏悬浮窗", null, (o, e) => ToggleWidget());
            _menu.Items.Add(_miToggle);
            _miLock = new ToolStripMenuItem("锁定位置", null, (o, e) => { _s.Locked = !_s.Locked; _s.Save(); SyncMenu(); });
            _menu.Items.Add(_miLock);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("设置...", null, (o, e) => OpenSettings());
            _menu.Items.Add("导出诊断信息", null, (o, e) => ExportDiagnostics());
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("退出", null, (o, e) => ExitThread());

            _tray = new NotifyIcon { ContextMenuStrip = _menu, Text = "电量悬浮窗", Visible = true };
            _tray.DoubleClick += (o, e) => OpenSettings();
            UpdateTrayIcon(-1);

            CreateWidget();

            _listener = new BroadcastListener();
            _listener.ExplorerRestarted += (o, e) => { _recreate.Stop(); _recreate.Start(); };
            _listener.DeviceChanged += (o, e) => StartFollowUps();
            _followUp.Tick += (o, e) =>
            {
                _followUp.Stop();
                Refresh();
                _followStep++;
                if (_followStep < FollowDelays.Length) { _followUp.Interval = FollowDelays[_followStep]; _followUp.Start(); }
            };
            _watch.Tick += (o, e) => Watch();
            _watch.Start();
            _recreate.Tick += (o, e) => { _recreate.Stop(); CreateWidget(); };

            _timer.Tick += (o, e) => Refresh();
            ApplyTimer();
            SyncMenu();
            Refresh();
        }

        void CreateWidget()
        {
            if (_widget != null)
            {
                try { _widget.Dispose(); } catch { }
            }
            _widget = new WidgetForm(_s);
            _widget.ContextMenuStrip = _menu;
            _widget.PositionChanged += (o, e) => { _s.X = _widget.Left; _s.Y = _widget.Top; _s.Save(); };
            _widget.RefreshRequested += (o, e) => { Refresh(); ApplyTimer(); }; // 立即刷新并重新开始计时
            if (!_widgetHidden) _widget.Show();
            _widget.SetStatus(_refreshing, _lastUpdate);
            BuildDisplay(_s);
        }

        void ApplyTimer()
        {
            _timer.Stop();
            _timer.Interval = Math.Max(1, _s.RefreshMinutes) * 60 * 1000;
            _timer.Start();
        }

        void SyncMenu()
        {
            _miLock.Checked = _s.Locked;
            _miToggle.Text = _widgetHidden ? "显示悬浮窗" : "隐藏悬浮窗";
        }

        void ToggleWidget()
        {
            _widgetHidden = !_widgetHidden;
            if (_widgetHidden) _widget.Hide(); else { _widget.Show(); _widget.AttachToDesktop(); }
            SyncMenu();
        }

        void StartFollowUps()
        {
            _followStep = 0;
            _followUp.Stop();
            _followUp.Interval = FollowDelays[0];
            _followUp.Start();
        }

        void Watch()
        {
            if (_watching) return;
            _watching = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string sig = null;
                try { sig = DeviceReader.ConnectionSignature(); } catch (Exception ex) { Program.Log(ex); }
                try
                {
                    _ui.BeginInvoke(new Action(() =>
                    {
                        _watching = false;
                        if (sig != null && _lastSignature != null && sig != _lastSignature) StartFollowUps();
                        if (sig != null) _lastSignature = sig;
                    }));
                }
                catch { _watching = false; }
            });
        }

        void Refresh()
        {
            if (_refreshing) { _refreshAgain = true; return; }
            _refreshing = true;
            if (_widget != null && !_widget.IsDisposed) _widget.SetStatus(true, _lastUpdate);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<BatteryDevice> list = null;
                try { list = DeviceReader.Read(); }
                catch (Exception ex) { Program.Log(ex); }
                try { _ui.BeginInvoke(new Action(() => OnRead(list))); } catch { }
            });
        }

        void OnRead(List<BatteryDevice> list)
        {
            _refreshing = false;
            if (list != null) { _lastUpdate = DateTime.Now; ApplyRead(list); }
            if (_widget != null && !_widget.IsDisposed) _widget.SetStatus(false, _lastUpdate);
            if (_refreshAgain) { _refreshAgain = false; Refresh(); }
        }

        void ApplyRead(List<BatteryDevice> list)
        {
            var seen = new HashSet<string>();
            foreach (var d in list)
            {
                if (seen.Contains(d.Key)) continue;
                seen.Add(d.Key);
                _known[d.Key] = d;
                if (d.Connected) _everConnected.Add(d.Key);
            }
            foreach (var kv in _known)
                if (!seen.Contains(kv.Key)) kv.Value.Connected = false; // 设备整个消失（例如拔掉接收器）

            CheckLowBattery();
            BuildDisplay(_s);
            if (_settingsForm == null) TrimMemory();
        }

        IEnumerable<BatteryDevice> OrderedDevices(AppSettings s)
        {
            // 只显示当前已连接、或本次运行中连接过的设备；从未连上的旧配对记录不显示
            return _known.Values
                .Where(d => d.Connected || _everConnected.Contains(d.Key))
                .OrderBy(d => (int)EffectiveKind(s, d) == 0 ? 9 : (int)EffectiveKind(s, d))
                .ThenBy(d => EffectiveName(s, d), StringComparer.CurrentCulture);
        }

        static string EffectiveName(AppSettings s, BatteryDevice d)
        {
            DevicePref p;
            if (s.Devices.TryGetValue(d.Key, out p) && !string.IsNullOrEmpty(p.Name)) return p.Name;
            return d.DetectedName;
        }

        static DeviceKind EffectiveKind(AppSettings s, BatteryDevice d)
        {
            DevicePref p;
            if (s.Devices.TryGetValue(d.Key, out p) && p.Kind != DeviceKind.Auto) return p.Kind;
            return d.DetectedKind;
        }

        static bool IsHidden(AppSettings s, BatteryDevice d)
        {
            DevicePref p;
            return s.Devices.TryGetValue(d.Key, out p) && p.Hidden;
        }

        void BuildDisplay(AppSettings s)
        {
            var items = new List<DisplayItem>();
            foreach (var d in OrderedDevices(s))
            {
                if (IsHidden(s, d)) continue;
                items.Add(new DisplayItem { Name = EffectiveName(s, d), Kind = EffectiveKind(s, d), Level = d.Level, Connected = d.Connected });
            }
            if (_widget != null && !_widget.IsDisposed) _widget.SetItems(items);

            // 托盘提示与图标
            var connected = items.Where(i => i.Connected).ToList();
            UpdateTrayIcon(connected.Count == 0 ? -1 : connected.Min(i => i.Level));
            var sb = new StringBuilder("电量悬浮窗");
            foreach (var i in items) sb.Append("\n").Append(i.Name).Append(" ").Append(i.Connected ? i.Level + "%" : "未连接");
            string tip = sb.ToString();
            _tray.Text = tip.Length > 63 ? tip.Substring(0, 62) + "…" : tip; // NotifyIcon 最多 63 字符
        }

        void CheckLowBattery()
        {
            foreach (var d in _known.Values)
            {
                if (!d.Connected) continue;
                if (d.Level <= AppSettings.LowThreshold)
                {
                    if (_notified.Contains(d.Key)) continue;
                    _notified.Add(d.Key);
                    if (_s.LowBatteryNotify && !IsHidden(_s, d))
                        _tray.ShowBalloonTip(8000, "电量低", EffectiveName(_s, d) + " 剩余 " + d.Level + "%，请及时充电。", ToolTipIcon.Warning);
                }
                else _notified.Remove(d.Key); // 充电后重置，下次低电再提醒
            }
        }

        void UpdateTrayIcon(int level)
        {
            int size = SystemInformation.SmallIconSize.Width;
            using (var bmp = new Bitmap(size, size))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float u = size / 16f;
                var body = new RectangleF(1 * u, 4 * u, 12 * u, 8 * u);
                using (var pen = new Pen(Color.White, Math.Max(1f, 1.2f * u)))
                    g.DrawRectangle(pen, body.X, body.Y, body.Width, body.Height);
                using (var br = new SolidBrush(Color.White))
                    g.FillRectangle(br, 13.3f * u, 6.5f * u, 1.7f * u, 3 * u);
                if (level >= 0)
                {
                    float fw = (body.Width - 3 * u) * Math.Max(8, level) / 100f;
                    using (var br = new SolidBrush(WidgetForm.LevelColor(level)))
                        g.FillRectangle(br, body.X + 1.5f * u, body.Y + 1.5f * u, fw, body.Height - 3 * u);
                }
                IntPtr h = bmp.GetHicon();
                var old = _tray.Icon;
                _tray.Icon = Icon.FromHandle(h);
                if (_trayIconHandle != IntPtr.Zero) Native.DestroyIcon(_trayIconHandle);
                if (old != null) old.Dispose();
                _trayIconHandle = h;
            }
        }

        void OpenSettings()
        {
            if (_settingsForm != null) { _settingsForm.Activate(); return; }
            var devices = OrderedDevices(_s).ToList();
            _settingsForm = new SettingsForm(_s, devices);
            _settingsForm.Preview += s => { _widget.ApplySettings(s); BuildDisplay(s); };
            _settingsForm.FormClosed += (o, e) =>
            {
                var f = _settingsForm;
                _settingsForm = null;
                if (f.Result != null)
                {
                    _s = f.Result;
                    _s.Save();
                    AppSettings.AutoStart = f.AutoStartResult;
                    ApplyTimer();
                }
                _widget.ApplySettings(_s);
                BuildDisplay(_s);
                SyncMenu();
                f.Dispose();
                TrimMemory();
            };
            _settingsForm.Show();
            _settingsForm.Activate();
        }

        void ExportDiagnostics()
        {
            try
            {
                string path = Path.Combine(AppSettings.Dir, "诊断信息.txt");
                File.WriteAllText(path, DeviceReader.BuildDiagnostics(), new UTF8Encoding(true));
                Process.Start("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                Program.Log(ex);
                MessageBox.Show("导出失败：" + ex.Message, "电量悬浮窗");
            }
        }

        static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Native.SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, new IntPtr(-1), new IntPtr(-1)); // 释放闲置内存
            }
            catch { }
        }

        protected override void ExitThreadCore()
        {
            _timer.Stop();
            _watch.Stop();
            _followUp.Stop();
            _tray.Visible = false;
            _tray.Dispose();
            if (_trayIconHandle != IntPtr.Zero) Native.DestroyIcon(_trayIconHandle);
            if (_widget != null) _widget.Dispose();
            try { _listener.DestroyHandle(); } catch { }
            base.ExitThreadCore();
        }
    }
}
