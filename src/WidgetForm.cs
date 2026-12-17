using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BatteryWidget
{
    public class DisplayItem
    {
        public string Name;
        public DeviceKind Kind;
        public int Level;
        public bool Connected;
    }

    /// <summary>
    /// 钉在桌面层的悬浮窗：永远在普通窗口下面，不出现在任务栏和 Alt+Tab，Win+D 回到桌面时仍可见。
    /// </summary>
    public class WidgetForm : Form
    {
        public static readonly Color Green = Color.FromArgb(52, 199, 89);
        public static readonly Color Orange = Color.FromArgb(255, 159, 10);
        public static readonly Color Red = Color.FromArgb(255, 69, 58);
        public static readonly Color Gray = Color.FromArgb(142, 142, 147);

        public event EventHandler PositionChanged;
        public event EventHandler RefreshRequested;

        List<DisplayItem> _items = new List<DisplayItem>();
        AppSettings _s;
        IntPtr _memDC = IntPtr.Zero, _dib = IntPtr.Zero, _oldBmp = IntPtr.Zero, _bits = IntPtr.Zero;
        int _dibW, _dibH;
        float _dpi = 96f;
        bool _refreshing;
        DateTime _lastUpdate = DateTime.MinValue;
        readonly List<RectangleF> _iconRects = new List<RectangleF>();
        int _hoverIcon = -1;
        readonly ToolTip _tip = new ToolTip { ShowAlways = true, UseAnimation = false, UseFading = false };

        public static Color LevelColor(int level)
        {
            if (level >= 80) return Green;
            if (level > AppSettings.LowThreshold) return Orange;
            return Red;
        }

        public WidgetForm(AppSettings s)
        {
            _s = s;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "电量悬浮窗";
            BackColor = Color.Black;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) _dpi = g.DpiX;
            Relayout();
            PlaceInitial();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style = Native.WS_POPUP;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            AttachToDesktop();
            int corner = Native.DWMWCP_ROUND;
            try { Native.DwmSetWindowAttribute(Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, 4); } catch { }
            ApplyBackdrop();
        }

        /// <summary>让桌面(Progman)成为本窗口的所有者：Win+D 不会把它藏起来，且永远排在普通窗口下面。</summary>
        public void AttachToDesktop()
        {
            if (!IsHandleCreated) return;
            IntPtr progman = Native.FindWindowW("Progman", null);
            if (progman != IntPtr.Zero) Native.SetWindowLongPtr(Handle, Native.GWLP_HWNDPARENT, progman);
            Native.SetWindowPos(Handle, Native.HWND_BOTTOM, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010); // NOSIZE|NOMOVE|NOACTIVATE
        }

        public void ApplySettings(AppSettings s)
        {
            _s = s;
            ApplyBackdrop();
            Relayout();
        }

        void ApplyBackdrop()
        {
            if (!IsHandleCreated) return;
            int alpha = 10 + (int)(_s.Opacity * 2.35); // 10..245
            uint tint = ((uint)alpha << 24) | (0x20u << 16) | (0x20u << 8) | 0x20u; // ABGR，深灰
            var accent = new Native.AccentPolicy
            {
                AccentState = _s.Blur ? Native.ACCENT_ENABLE_ACRYLICBLURBEHIND : Native.ACCENT_ENABLE_TRANSPARENTGRADIENT,
                AccentFlags = _s.Blur ? 0 : 2,
                GradientColor = tint
            };
            int size = Marshal.SizeOf(accent);
            IntPtr p = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, p, false);
                var data = new Native.WindowCompositionAttributeData { Attribute = Native.WCA_ACCENT_POLICY, Data = p, SizeOfData = size };
                Native.SetWindowCompositionAttribute(Handle, ref data);
            }
            catch { }
            finally { Marshal.FreeHGlobal(p); }
        }

        public void SetItems(List<DisplayItem> items)
        {
            _items = items;
            Relayout();
        }

        public void SetStatus(bool refreshing, DateTime lastUpdate)
        {
            if (_refreshing == refreshing && _lastUpdate == lastUpdate) return;
            _refreshing = refreshing;
            _lastUpdate = lastUpdate;
            Render();
            if (_hoverIcon >= 0) ShowTip();
        }

        string TipText()
        {
            if (_refreshing) return "正在刷新…";
            string last = _lastUpdate == DateTime.MinValue ? "尚未刷新" : "上次刷新：" + _lastUpdate.ToString("HH:mm:ss");
            return last + "\n点击立即刷新";
        }

        void ShowTip()
        {
            if (_hoverIcon < 0 || _hoverIcon >= _iconRects.Count) return;
            var r = _iconRects[_hoverIcon];
            _tip.Show(TipText(), this, (int)r.Left, (int)(r.Bottom + 4 * S));
        }

        float S { get { return _s.ScalePct / 100f * _dpi / 96f; } }
        const float RowH = 40f, RowGap = 10f, Pad = 14f;

        void Relayout()
        {
            float s = S;
            int n = Math.Max(_items.Count, 1);
            int w = (int)Math.Round(270 * s);
            int h = (int)Math.Round(Pad * 2 * s + n * RowH * s + (n - 1) * RowGap * s);
            if (Width != w || Height != h) Size = new Size(w, h);
            Render();
        }

        void PlaceInitial()
        {
            var wa = Screen.PrimaryScreen.WorkingArea;
            var pos = new Point(_s.X, _s.Y);
            bool ok = _s.X != int.MinValue;
            if (ok)
            {
                var r = new Rectangle(pos, Size);
                ok = false;
                foreach (var sc in Screen.AllScreens)
                    if (sc.WorkingArea.IntersectsWith(r)) { ok = true; break; }
            }
            if (!ok) pos = new Point(wa.Right - Width - (int)(24 * _dpi / 96f), wa.Top + (int)(24 * _dpi / 96f));
            Location = pos;
        }

        // ---------- 绘制 ----------
        void EnsureDib(int w, int h)
        {
            if (_memDC != IntPtr.Zero && w == _dibW && h == _dibH) return;
            FreeDib();
            var bi = new Native.BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf(typeof(Native.BITMAPINFOHEADER)),
                biWidth = w,
                biHeight = -h,
                biPlanes = 1,
                biBitCount = 32
            };
            _memDC = Native.CreateCompatibleDC(IntPtr.Zero);
            _dib = Native.CreateDIBSection(_memDC, ref bi, 0, out _bits, IntPtr.Zero, 0);
            _oldBmp = Native.SelectObject(_memDC, _dib);
            _dibW = w; _dibH = h;
        }

        void FreeDib()
        {
            if (_memDC != IntPtr.Zero)
            {
                Native.SelectObject(_memDC, _oldBmp);
                Native.DeleteObject(_dib);
                Native.DeleteDC(_memDC);
                _memDC = _dib = _bits = IntPtr.Zero;
            }
        }

        static string Glyph(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Keyboard: return "\uE765";
                case DeviceKind.Mouse: return "\uE962";
                case DeviceKind.Headset: return "\uE7F6";
                case DeviceKind.Gamepad: return "\uE7FC";
                default: return "\uE772";
            }
        }

        static FontFamily _iconFamily;
        static FontFamily IconFamily
        {
            get
            {
                if (_iconFamily != null) return _iconFamily;
                foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
                {
                    try { _iconFamily = new FontFamily(name); return _iconFamily; } catch { }
                }
                _iconFamily = FontFamily.GenericSansSerif;
                return _iconFamily;
            }
        }

        static FontFamily TextFamily(bool bold)
        {
            foreach (var name in new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Segoe UI" })
            {
                try { return new FontFamily(name); } catch { }
            }
            return FontFamily.GenericSansSerif;
        }

        void Render()
        {
            int w = Math.Max(Width, 1), h = Math.Max(Height, 1);
            EnsureDib(w, h);
            float s = S;
            using (var bmp = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, _bits))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                using (var textFam = TextFamily(false))
                using (var nameFont = new Font(textFam, 13 * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var pctFont = new Font(textFam, 13 * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var smallFont = new Font(textFam, 11.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var iconFont = new Font(IconFamily, 18 * s, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    float pad = Pad * s;
                    float top = pad;
                    _iconRects.Clear();
                    if (_items.Count == 0)
                    {
                        using (var br = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                        {
                            var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                            g.DrawString(_refreshing && _lastUpdate == DateTime.MinValue ? "正在读取设备…" : "未检测到已连接的设备",
                                smallFont, br, new RectangleF(0, top, w, RowH * s), sf);
                        }
                    }
                    else
                    {
                        float y = top;
                        int idx = 0;
                        foreach (var it in _items)
                        {
                            DrawRow(g, it, idx++, pad, y, w - pad * 2, s, nameFont, pctFont, smallFont, iconFont);
                            y += (RowH + RowGap) * s;
                        }
                    }
                }
            }
            Invalidate();
        }

        void DrawRow(Graphics g, DisplayItem it, int index, float x, float y, float width, float s,
                     Font nameFont, Font pctFont, Font smallFont, Font iconFont)
        {
            Color c = it.Connected ? LevelColor(it.Level) : Gray;
            Color textMain = it.Connected ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(160, 255, 255, 255);

            // 图标（可点击：立即刷新）
            float iconBox = 28 * s;
            var iconRect = new RectangleF(x - 3 * s, y + 2 * s, iconBox + 6 * s, 36 * s);
            _iconRects.Add(iconRect);
            bool hover = index == _hoverIcon;
            if (hover)
                using (var hb = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
                using (var path = RoundRect(iconRect.X, iconRect.Y, iconRect.Width, iconRect.Height, 7 * s))
                    g.FillPath(hb, path);
            if (_refreshing) textMain = Color.FromArgb(120, textMain);
            using (var br = new SolidBrush(textMain))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(Glyph(it.Kind), iconFont, br, new RectangleF(x, y + 2 * s, iconBox, 36 * s), sf);
            }

            float tx = x + iconBox + 10 * s;
            float tw = x + width - tx;

            // 百分比 / 未连接
            string right = it.Connected ? it.Level + "%" : "未连接";
            Font rf = it.Connected ? pctFont : smallFont;
            SizeF rs = g.MeasureString(right, rf);
            using (var br = new SolidBrush(it.Connected ? c : Color.FromArgb(170, 255, 255, 255)))
                g.DrawString(right, rf, br, x + width - rs.Width + 2 * s, y + 3 * s + (it.Connected ? 0 : 1.5f * s));

            // 名称（过长省略）
            using (var br = new SolidBrush(textMain))
            {
                var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };
                g.DrawString(it.Name, nameFont, br, new RectangleF(tx, y + 3 * s, Math.Max(tw - rs.Width - 6 * s, 10), 20 * s), sf);
            }

            // 进度条
            float by = y + 27 * s, bh = 6 * s;
            using (var track = RoundRect(tx, by, tw, bh, bh / 2))
            using (var br = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                g.FillPath(br, track);
            float fw = tw * Math.Max(0, Math.Min(100, it.Level)) / 100f;
            if (fw > 0.5f)
            {
                using (var fill = RoundRect(tx, by, Math.Max(fw, bh), bh, bh / 2))
                using (var br = new SolidBrush(c))
                    g.FillPath(br, fill);
            }
        }

        static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            var p = new GraphicsPath();
            float d = r * 2;
            if (d > h) d = h;
            if (d > w) d = w;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_memDC == IntPtr.Zero) return;
            IntPtr hdc = e.Graphics.GetHdc();
            try { Native.BitBlt(hdc, 0, 0, _dibW, _dibH, _memDC, 0, 0, Native.SRCCOPY); }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_memDC != IntPtr.Zero && (Width != _dibW || Height != _dibH)) Render();
        }

        // ---------- 拖动 ----------
        int HitIcon(Point p)
        {
            for (int i = 0; i < _iconRects.Count; i++)
                if (_iconRects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hit = HitIcon(e.Location);
            if (hit != _hoverIcon)
            {
                _hoverIcon = hit;
                Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
                Render();
                if (hit >= 0) ShowTip(); else _tip.Hide(this);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIcon >= 0) { _hoverIcon = -1; Cursor = Cursors.Default; Render(); }
            _tip.Hide(this);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && HitIcon(e.Location) >= 0)
            {
                if (!_refreshing && RefreshRequested != null) RefreshRequested(this, EventArgs.Empty);
                return;
            }
            if (e.Button == MouseButtons.Left && !_s.Locked)
            {
                Native.ReleaseCapture();
                Native.SendMessageW(Handle, Native.WM_NCLBUTTONDOWN, new IntPtr(Native.HTCAPTION), IntPtr.Zero);
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case Native.WM_WINDOWPOSCHANGING:
                    // 任何时候都强制待在最底层，不会盖住其他窗口
                    var wp = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
                    wp.hwndInsertAfter = Native.HWND_BOTTOM;
                    wp.flags &= ~Native.SWP_NOZORDER;
                    Marshal.StructureToPtr(wp, m.LParam, false);
                    break;
                case Native.WM_MOUSEACTIVATE:
                    m.Result = new IntPtr(Native.MA_NOACTIVATE);
                    return;
                case Native.WM_EXITSIZEMOVE:
                    base.WndProc(ref m);
                    if (PositionChanged != null) PositionChanged(this, EventArgs.Empty);
                    return;
                case Native.WM_DISPLAYCHANGE:
                case Native.WM_SETTINGCHANGE:
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) _dpi = g.DpiX;
                    BeginInvoke(new Action(Relayout));
                    break;
            }
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            FreeDib();
            base.Dispose(disposing);
        }
    }
}
