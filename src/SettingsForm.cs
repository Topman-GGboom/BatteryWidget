using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace BatteryWidget
{
    public class SettingsForm : Form
    {
        public AppSettings Result;
        public bool AutoStartResult;
        public event Action<AppSettings> Preview;

        readonly AppSettings _orig;
        readonly AppSettings _work;
        readonly List<BatteryDevice> _devices;

        NumericUpDown _refresh;
        CheckBox _autoStart, _notify, _locked;
        RadioButton _blur, _plain;
        TrackBar _opacity, _scale;
        Label _opacityLbl, _scaleLbl;
        DataGridView _grid;

        static readonly string[] KindNames = { "自动", "键盘", "鼠标", "耳机", "手柄", "其他" };

        public SettingsForm(AppSettings current, List<BatteryDevice> devices)
        {
            _orig = current;
            _work = current.Clone();
            _devices = devices;
            Build();
        }

        void Build()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "电量悬浮窗 - 设置";
            Font = new Font("Microsoft YaHei UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(560, 600);
            ShowInTaskbar = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // 常规
            var gGeneral = new GroupBox { Text = "常规", Location = new Point(12, 10), Size = new Size(536, 130) };
            gGeneral.Controls.Add(new Label { Text = "刷新间隔", Location = new Point(16, 30), AutoSize = true });
            _refresh = new NumericUpDown { Location = new Point(90, 27), Width = 60, Minimum = 1, Maximum = 120, Value = _work.RefreshMinutes };
            gGeneral.Controls.Add(_refresh);
            gGeneral.Controls.Add(new Label { Text = "分钟", Location = new Point(156, 30), AutoSize = true });
            _autoStart = new CheckBox { Text = "开机自启动", Location = new Point(16, 62), AutoSize = true, Checked = AppSettings.AutoStart };
            _notify = new CheckBox { Text = "电量 ≤ 20% 时弹出系统通知", Location = new Point(16, 92), AutoSize = true, Checked = _work.LowBatteryNotify };
            _locked = new CheckBox { Text = "锁定悬浮窗位置", Location = new Point(280, 62), AutoSize = true, Checked = _work.Locked };
            gGeneral.Controls.AddRange(new Control[] { _autoStart, _notify, _locked });

            // 外观
            var gLook = new GroupBox { Text = "外观（修改后立即预览）", Location = new Point(12, 150), Size = new Size(536, 150) };
            gLook.Controls.Add(new Label { Text = "背景效果", Location = new Point(16, 30), AutoSize = true });
            _blur = new RadioButton { Text = "毛玻璃", Location = new Point(100, 28), AutoSize = true, Checked = _work.Blur };
            _plain = new RadioButton { Text = "半透明（无模糊）", Location = new Point(190, 28), AutoSize = true, Checked = !_work.Blur };
            gLook.Controls.AddRange(new Control[] { _blur, _plain });

            gLook.Controls.Add(new Label { Text = "背景不透明度", Location = new Point(16, 68), AutoSize = true });
            _opacity = new TrackBar { Location = new Point(100, 60), Width = 340, Minimum = 0, Maximum = 100, TickFrequency = 10, SmallChange = 5, LargeChange = 10, Value = _work.Opacity };
            _opacityLbl = new Label { Location = new Point(450, 68), AutoSize = true };
            gLook.Controls.AddRange(new Control[] { _opacity, _opacityLbl });

            gLook.Controls.Add(new Label { Text = "大小", Location = new Point(16, 110), AutoSize = true });
            _scale = new TrackBar { Location = new Point(100, 102), Width = 340, Minimum = 15, Maximum = 40, TickFrequency = 5, SmallChange = 1, LargeChange = 5, Value = _work.ScalePct / 5 };
            _scaleLbl = new Label { Location = new Point(450, 110), AutoSize = true };
            gLook.Controls.AddRange(new Control[] { _scale, _scaleLbl });

            // 设备
            var gDev = new GroupBox { Text = "设备（取消勾选即隐藏；显示名称留空则用系统名称）", Location = new Point(12, 310), Size = new Size(536, 240) };
            _grid = new DataGridView
            {
                Location = new Point(12, 24),
                Size = new Size(512, 204),
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.CellSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = SystemColors.Window,
                EditMode = DataGridViewEditMode.EditOnEnter,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
                EnableHeadersVisualStyles = true
            };
            _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(2, 4, 2, 4);
            _grid.DefaultCellStyle.Padding = new Padding(2, 3, 2, 3);
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "显示", FillWeight = 11 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "系统名称", ReadOnly = true, FillWeight = 33 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "显示名称", FillWeight = 30 });
            var kindCol = new DataGridViewComboBoxColumn { HeaderText = "图标", FillWeight = 15, FlatStyle = FlatStyle.Flat };
            kindCol.Items.AddRange(KindNames);
            _grid.Columns.Add(kindCol);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "电量", ReadOnly = true, FillWeight = 13 });
            foreach (var d in _devices)
            {
                var p = _work.Pref(d.Key);
                int i = _grid.Rows.Add(!p.Hidden, d.DetectedName, p.Name, KindNames[(int)p.Kind],
                    d.Connected ? d.Level + "%" : "未连接");
                _grid.Rows[i].Tag = d.Key;
            }
            gDev.Controls.Add(_grid);
            if (_devices.Count == 0)
            {
                var tip = new Label
                {
                    Text = "暂未读取到任何设备的电量。\n可在托盘菜单里「导出诊断信息」查看原因。",
                    AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill
                };
                _grid.Visible = false;
                gDev.Controls.Add(tip);
            }

            var ok = new Button { Text = "确定", Location = new Point(372, 562), Size = new Size(84, 28) };
            var cancel = new Button { Text = "取消", Location = new Point(464, 562), Size = new Size(84, 28), DialogResult = DialogResult.Cancel };
            ok.Click += (o, e) => Commit();
            AcceptButton = ok;
            CancelButton = cancel;

            Controls.AddRange(new Control[] { gGeneral, gLook, gDev, ok, cancel });

            _blur.CheckedChanged += (o, e) => PushPreview();
            _opacity.ValueChanged += (o, e) => PushPreview();
            _scale.ValueChanged += (o, e) => PushPreview();
            _grid.CurrentCellDirtyStateChanged += (o, e) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            _grid.CellValueChanged += (o, e) => PushPreview();
            _grid.DataError += (o, e) => { e.ThrowException = false; };
            UpdateLabels();
            ResumeLayout(false);
        }

        void UpdateLabels()
        {
            _opacityLbl.Text = _opacity.Value + "%";
            _scaleLbl.Text = (_scale.Value * 5) + "%";
        }

        void Collect(AppSettings s)
        {
            s.RefreshMinutes = (int)_refresh.Value;
            s.LowBatteryNotify = _notify.Checked;
            s.Locked = _locked.Checked;
            s.Blur = _blur.Checked;
            s.Opacity = _opacity.Value;
            s.ScalePct = _scale.Value * 5;
            foreach (DataGridViewRow r in _grid.Rows)
            {
                var p = s.Pref((string)r.Tag);
                p.Hidden = !(r.Cells[0].Value is bool && (bool)r.Cells[0].Value);
                p.Name = ((r.Cells[2].Value as string) ?? "").Trim();
                int k = Array.IndexOf(KindNames, r.Cells[3].Value as string);
                p.Kind = k < 0 ? DeviceKind.Auto : (DeviceKind)k;
            }
        }

        void PushPreview()
        {
            UpdateLabels();
            Collect(_work);
            if (Preview != null) Preview(_work);
        }

        void Commit()
        {
            _grid.EndEdit();
            Collect(_work);
            Result = _work;
            AutoStartResult = _autoStart.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (Result == null && Preview != null) Preview(_orig); // 取消：恢复原样
            base.OnFormClosed(e);
        }
    }
}
