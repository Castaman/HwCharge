using System;
using System.Drawing;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HwCharge
{
    internal sealed class MainForm : Form
    {
        private readonly EventWaitHandle _showEvent;
        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _trayStatusItem;
        private readonly ToolStripMenuItem[] _trayPresetItems;
        private readonly int[] _presetValues = new int[] { 70, 80, 90, 100 };

        private readonly Label _batteryLabel;
        private readonly Label _limitLabel;
        private readonly Label _statusNoteLabel;
        private readonly Button[] _presetButtons;
        private readonly NumericUpDown _upperInput;
        private readonly NumericUpDown _lowerInput;
        private readonly CheckBox _autoLowerCheck;
        private readonly Button _applyButton;
        private readonly Button _refreshButton;
        private readonly CheckBox _autoStartCheck;
        private readonly CheckBox _reapplySleepCheck;
        private readonly System.Windows.Forms.Timer _pollTimer;

        private bool _allowClose;
        private bool _suppressEvents;
        private bool _startHidden;
        private Icon _currentTrayIcon;
        private Icon _appIcon;
        private readonly float _dpiScale;

        public MainForm(bool startHidden, EventWaitHandle showEvent)
        {
            _startHidden = startHidden;
            _showEvent = showEvent;

            using (Graphics screen = Graphics.FromHwnd(IntPtr.Zero))
            {
                _dpiScale = Math.Max(1f, screen.DpiX / 96f);
            }

            // Static application icon (embedded via /win32icon at build time).
            try
            {
                _appIcon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                _appIcon = null;
            }

            Text = "HwCharge";
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.FromArgb(248, 250, 252);
            ClientSize = SZ(376, 338);

            // Status card
            Panel card = new Panel();
            card.Location = P(14, 14);
            card.Size = SZ(348, 72);
            card.BackColor = Color.White;
            card.BorderStyle = BorderStyle.FixedSingle;
            Controls.Add(card);

            _batteryLabel = new Label();
            _batteryLabel.Location = P(12, 10);
            _batteryLabel.Size = SZ(322, 22);
            _batteryLabel.Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            _batteryLabel.ForeColor = Color.FromArgb(71, 85, 105);
            _batteryLabel.Text = "Battery: reading...";
            card.Controls.Add(_batteryLabel);

            _limitLabel = new Label();
            _limitLabel.Location = P(12, 36);
            _limitLabel.Size = SZ(322, 26);
            _limitLabel.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold, GraphicsUnit.Point);
            _limitLabel.ForeColor = Color.FromArgb(15, 23, 42);
            _limitLabel.Text = "Charge limit: --";
            card.Controls.Add(_limitLabel);

            // Presets
            Label presetsTitle = new Label();
            presetsTitle.Location = P(14, 98);
            presetsTitle.Size = SZ(200, 20);
            presetsTitle.ForeColor = Color.FromArgb(51, 65, 85);
            presetsTitle.Text = "Quick Presets";
            Controls.Add(presetsTitle);

            _presetButtons = new Button[_presetValues.Length];
            for (int i = 0; i < _presetValues.Length; i++)
            {
                int val = _presetValues[i];
                Button btn = new Button();
                btn.Text = val + "%";
                btn.Tag = val;
                btn.Location = P(14 + i * 89, 122);
                btn.Size = SZ(81, 34);
                btn.FlatStyle = FlatStyle.Flat;
                btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                btn.BackColor = Color.White;
                btn.Cursor = Cursors.Hand;
                btn.Click += OnPresetClicked;
                Controls.Add(btn);
                _presetButtons[i] = btn;
            }

            // Custom range
            Label customTitle = new Label();
            customTitle.Location = P(14, 170);
            customTitle.Size = SZ(200, 20);
            customTitle.ForeColor = Color.FromArgb(51, 65, 85);
            customTitle.Text = "Custom Threshold";
            Controls.Add(customTitle);

            Label lowerLbl = new Label();
            lowerLbl.Location = P(14, 198);
            lowerLbl.Size = SZ(46, 22);
            lowerLbl.Text = "Start:";
            Controls.Add(lowerLbl);

            _lowerInput = new NumericUpDown();
            _lowerInput.Location = P(62, 195);
            _lowerInput.Size = SZ(64, 24);
            _lowerInput.Minimum = 40;
            _lowerInput.Maximum = 99;
            _lowerInput.Value = 75;
            _lowerInput.Enabled = false;
            Controls.Add(_lowerInput);

            Label upperLbl = new Label();
            upperLbl.Location = P(140, 198);
            upperLbl.Size = SZ(46, 22);
            upperLbl.Text = "Stop:";
            Controls.Add(upperLbl);

            _upperInput = new NumericUpDown();
            _upperInput.Location = P(188, 195);
            _upperInput.Size = SZ(64, 24);
            _upperInput.Minimum = 45;
            _upperInput.Maximum = 100;
            _upperInput.Value = 80;
            _upperInput.ValueChanged += OnUpperChanged;
            Controls.Add(_upperInput);

            _autoLowerCheck = new CheckBox();
            _autoLowerCheck.Location = P(262, 196);
            _autoLowerCheck.Size = SZ(106, 24);
            _autoLowerCheck.Text = "Auto (-5%)";
            _autoLowerCheck.Checked = true;
            _autoLowerCheck.CheckedChanged += OnAutoLowerChanged;
            Controls.Add(_autoLowerCheck);

            _applyButton = new Button();
            _applyButton.Location = P(14, 230);
            _applyButton.Size = SZ(168, 32);
            _applyButton.Text = "Apply";
            _applyButton.FlatStyle = FlatStyle.Flat;
            _applyButton.FlatAppearance.BorderSize = 0;
            _applyButton.BackColor = Color.FromArgb(37, 99, 235);
            _applyButton.ForeColor = Color.White;
            _applyButton.Font = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point);
            _applyButton.Cursor = Cursors.Hand;
            _applyButton.Click += OnApplyClicked;
            Controls.Add(_applyButton);

            _refreshButton = new Button();
            _refreshButton.Location = P(194, 230);
            _refreshButton.Size = SZ(168, 32);
            _refreshButton.Text = "Refresh";
            _refreshButton.FlatStyle = FlatStyle.Flat;
            _refreshButton.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            _refreshButton.BackColor = Color.White;
            _refreshButton.Cursor = Cursors.Hand;
            _refreshButton.Click += delegate { RefreshState(); };
            Controls.Add(_refreshButton);

            // Startup & sleep options
            _autoStartCheck = new CheckBox();
            _autoStartCheck.Location = P(14, 274);
            _autoStartCheck.Size = SZ(210, 22);
            _autoStartCheck.Text = "Start with Windows (no UAC)";
            _autoStartCheck.CheckedChanged += OnAutoStartChanged;
            Controls.Add(_autoStartCheck);

            _reapplySleepCheck = new CheckBox();
            _reapplySleepCheck.Location = P(226, 274);
            _reapplySleepCheck.Size = SZ(146, 22);
            _reapplySleepCheck.Text = "Re-apply after sleep";
            _reapplySleepCheck.CheckedChanged += OnReapplySleepChanged;
            Controls.Add(_reapplySleepCheck);

            _statusNoteLabel = new Label();
            _statusNoteLabel.Location = P(14, 304);
            _statusNoteLabel.Size = SZ(348, 22);
            _statusNoteLabel.Font = new Font("Segoe UI", 8f, FontStyle.Regular, GraphicsUnit.Point);
            _statusNoteLabel.ForeColor = Color.FromArgb(100, 116, 139);
            _statusNoteLabel.Text = "Direct ACPI-WMI control (no Huawei PC Manager required).";
            Controls.Add(_statusNoteLabel);

            // Tray menu & icon
            _trayMenu = new ContextMenuStrip();
            _trayStatusItem = new ToolStripMenuItem("Limit: --");
            _trayStatusItem.Enabled = false;
            _trayMenu.Items.Add(_trayStatusItem);
            _trayMenu.Items.Add(new ToolStripSeparator());

            _trayPresetItems = new ToolStripMenuItem[_presetValues.Length];
            string[] labels = new string[] { "70% (Home)", "80% (Office)", "90% (Travel)", "100% (Full)" };
            for (int i = 0; i < _presetValues.Length; i++)
            {
                int val = _presetValues[i];
                ToolStripMenuItem item = new ToolStripMenuItem(labels[i]);
                item.Tag = val;
                item.Click += OnPresetClicked;
                _trayMenu.Items.Add(item);
                _trayPresetItems[i] = item;
            }

            _trayMenu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem openItem = new ToolStripMenuItem("Open");
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowFromTray(); };
            _trayMenu.Items.Add(openItem);

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate
            {
                _allowClose = true;
                Close();
            };
            _trayMenu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon();
            _trayIcon.Text = "HwCharge";
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.MouseClick += OnTrayMouseClick;
            _trayIcon.DoubleClick += delegate { ShowFromTray(); };

            UpdateIcon(80, false);
            Icon = _currentTrayIcon != null ? _currentTrayIcon : _appIcon;

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 15000;
            _pollTimer.Tick += delegate { RefreshPowerLabelOnly(); };
            _pollTimer.Start();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            StartShowListenerThread();

            LoadInitialOptions();
            RefreshState();
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && value)
            {
                _startHidden = false;
                if (!IsHandleCreated)
                {
                    CreateHandle();
                }
                base.SetVisibleCore(false);
                return;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _pollTimer.Stop();
            _pollTimer.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            if (_currentTrayIcon != null)
            {
                _currentTrayIcon.Dispose();
                _currentTrayIcon = null;
            }
            if (_appIcon != null)
            {
                _appIcon.Dispose();
                _appIcon = null;
            }

            base.OnFormClosing(e);
        }

        private void StartShowListenerThread()
        {
            if (_showEvent == null)
            {
                return;
            }

            Thread listener = new Thread(delegate()
            {
                while (true)
                {
                    try
                    {
                        _showEvent.WaitOne();
                        if (IsDisposed)
                        {
                            break;
                        }
                        BeginInvoke((Action)ShowFromTray);
                    }
                    catch
                    {
                        break;
                    }
                }
            });
            listener.IsBackground = true;
            listener.Start();
        }

        private void LoadInitialOptions()
        {
            _suppressEvents = true;
            try
            {
                _reapplySleepCheck.Checked = SettingsStore.GetReapplyAfterSleep();
                try
                {
                    _autoStartCheck.Checked = TaskSchedulerHelper.IsAutoStartEnabled();
                }
                catch
                {
                    _autoStartCheck.Checked = false;
                }
            }
            finally
            {
                _suppressEvents = false;
            }
        }

        private void ShowFromTray()
        {
            _startHidden = false;
            Show();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Activate();
            RefreshState();
        }

        private void OnTrayMouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (Visible && WindowState != FormWindowState.Minimized)
                {
                    Hide();
                }
                else
                {
                    ShowFromTray();
                }
            }
        }

        private void OnUpperChanged(object sender, EventArgs e)
        {
            if (_suppressEvents)
            {
                return;
            }

            if (_autoLowerCheck.Checked)
            {
                int targetLower = Math.Max(40, (int)_upperInput.Value - 5);
                _lowerInput.Value = targetLower;
            }
        }

        private void OnAutoLowerChanged(object sender, EventArgs e)
        {
            _lowerInput.Enabled = !_autoLowerCheck.Checked;
            if (_autoLowerCheck.Checked)
            {
                _lowerInput.Value = Math.Max(40, (int)_upperInput.Value - 5);
            }
        }

        private void OnPresetClicked(object sender, EventArgs e)
        {
            int upper = 80;
            Control ctrl = sender as Control;
            ToolStripItem menuItem = sender as ToolStripItem;
            if (ctrl != null && ctrl.Tag is int)
            {
                upper = (int)ctrl.Tag;
            }
            else if (menuItem != null && menuItem.Tag is int)
            {
                upper = (int)menuItem.Tag;
            }

            int lower = Math.Max(40, upper - 5);
            ApplyThreshold((byte)lower, (byte)upper);
        }

        private void OnApplyClicked(object sender, EventArgs e)
        {
            int lower = (int)_lowerInput.Value;
            int upper = (int)_upperInput.Value;

            string err;
            if (!WmiBatteryClient.ValidateThresholds(lower, upper, out err))
            {
                SetStatusNote(err, true);
                return;
            }

            ApplyThreshold((byte)lower, (byte)upper);
        }

        private void OnAutoStartChanged(object sender, EventArgs e)
        {
            if (_suppressEvents)
            {
                return;
            }

            try
            {
                TaskSchedulerHelper.SetAutoStart(_autoStartCheck.Checked, Application.ExecutablePath);
                SetStatusNote(
                    _autoStartCheck.Checked
                        ? "Autostart registered in Task Scheduler (runs to tray)."
                        : "Autostart removed from Task Scheduler.",
                    false);
            }
            catch (Exception ex)
            {
                _suppressEvents = true;
                _autoStartCheck.Checked = !_autoStartCheck.Checked;
                _suppressEvents = false;
                SetStatusNote(ex.Message, true);
            }
        }

        private void OnReapplySleepChanged(object sender, EventArgs e)
        {
            if (_suppressEvents)
            {
                return;
            }
            SettingsStore.SetReapplyAfterSleep(_reapplySleepCheck.Checked);
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode != PowerModes.Resume || !_reapplySleepCheck.Checked)
            {
                return;
            }

            BeginInvoke((Action)delegate
            {
                byte lower;
                byte upper;
                if (SettingsStore.TryGetLastLimit(out lower, out upper))
                {
                    try
                    {
                        ChargeLimit current = WmiBatteryClient.GetLimit();
                        if (current.Lower != lower || current.Upper != upper)
                        {
                            WmiBatteryClient.SetLimit(lower, upper);
                        }
                    }
                    catch
                    {
                        // Best-effort on resume; next refresh will surface errors if any.
                    }
                }
                RefreshState();
            });
        }

        private void ApplyThreshold(byte lower, byte upper)
        {
            try
            {
                ChargeLimit updated = WmiBatteryClient.SetLimit(lower, upper);
                SettingsStore.SaveLastLimit(updated.Lower, updated.Upper);
                UpdateLimitDisplay(updated);
                SetStatusNote(string.Format("Applied: stop {1}%, resume {0}%.", updated.Lower, updated.Upper), false);
            }
            catch (Exception ex)
            {
                UpdateIcon(-1, true);
                SetStatusNote(WmiBatteryClient.FormatFriendlyError(ex), true);
            }
        }

        private void RefreshPowerLabelOnly()
        {
            BatteryPowerStatus power = WmiBatteryClient.GetBatteryPowerStatus();
            if (power.Available && power.Percent >= 0)
            {
                string state = power.OnAc ? (power.IsCharging ? "AC, charging" : "AC, idle") : "On battery";
                _batteryLabel.Text = string.Format("Battery: {0}% ({1})", power.Percent, state);
            }
            else
            {
                _batteryLabel.Text = "Battery: unavailable";
            }

            if (_trayIcon.Tag is ChargeLimit)
            {
                ChargeLimit lim = (ChargeLimit)_trayIcon.Tag;
                UpdateTrayTooltip(lim, power);
            }
        }

        private void RefreshState()
        {
            RefreshPowerLabelOnly();
            try
            {
                ChargeLimit limit = WmiBatteryClient.GetLimit();
                SettingsStore.SaveLastLimit(limit.Lower, limit.Upper);
                UpdateLimitDisplay(limit);
                SetStatusNote("BIOS WMI ready.", false);
            }
            catch (Exception ex)
            {
                _limitLabel.Text = "Charge limit: unavailable";
                _trayStatusItem.Text = "Limit: unavailable";
                UpdateIcon(-1, true);
                SetStatusNote(WmiBatteryClient.FormatFriendlyError(ex), true);
            }
        }

        private void UpdateLimitDisplay(ChargeLimit limit)
        {
            _limitLabel.Text = string.Format("Charge limit: {1}%  (resume at {0}%)", limit.Lower, limit.Upper);
            _trayStatusItem.Text = string.Format("Limit: stop {1}% / resume {0}%", limit.Lower, limit.Upper);
            _trayIcon.Tag = limit;

            _suppressEvents = true;
            try
            {
                int clampedUpper = Math.Max(45, Math.Min(100, (int)limit.Upper));
                int clampedLower = Math.Max(40, Math.Min(99, (int)limit.Lower));
                _upperInput.Value = clampedUpper;
                _lowerInput.Value = clampedLower;
                _autoLowerCheck.Checked = (clampedLower == Math.Max(40, clampedUpper - 5));
                _lowerInput.Enabled = !_autoLowerCheck.Checked;
            }
            finally
            {
                _suppressEvents = false;
            }

            for (int i = 0; i < _presetButtons.Length; i++)
            {
                bool active = (_presetValues[i] == limit.Upper);
                _presetButtons[i].BackColor = active ? Color.FromArgb(219, 234, 254) : Color.White;
                _presetButtons[i].ForeColor = active ? Color.FromArgb(29, 78, 216) : Color.FromArgb(15, 23, 42);
                _trayPresetItems[i].Checked = active;
            }

            UpdateIcon(limit.Upper, false);
            UpdateTrayTooltip(limit, WmiBatteryClient.GetBatteryPowerStatus());
        }

        private void UpdateTrayTooltip(ChargeLimit limit, BatteryPowerStatus power)
        {
            string tip;
            if (power.Available && power.Percent >= 0)
            {
                string src = power.OnAc ? "AC" : "Battery";
                tip = string.Format("HwCharge: stop {1}% (resume {0}%) | Bat: {2}% ({3})", limit.Lower, limit.Upper, power.Percent, src);
            }
            else
            {
                tip = string.Format("HwCharge: stop {1}% (resume {0}%)", limit.Lower, limit.Upper);
            }

            if (tip.Length > 63)
            {
                tip = tip.Substring(0, 63);
            }
            _trayIcon.Text = tip;
        }

        private void UpdateIcon(int upperPercent, bool hasError)
        {
            Icon nextIcon = TrayIconRenderer.CreateBadgeIcon(upperPercent, hasError);
            Icon prevIcon = _currentTrayIcon;
            _currentTrayIcon = nextIcon;
            _trayIcon.Icon = nextIcon;
            Icon = nextIcon;
            if (prevIcon != null)
            {
                prevIcon.Dispose();
            }
        }

        private void SetStatusNote(string message, bool isError)
        {
            _statusNoteLabel.ForeColor = isError ? Color.FromArgb(185, 28, 28) : Color.FromArgb(100, 116, 139);
            _statusNoteLabel.Text = message;
        }

        // --- DPI scaling helpers (design coordinates are 96-DPI pixels) ---

        private Point P(int x, int y)
        {
            return new Point((int)Math.Round(x * _dpiScale), (int)Math.Round(y * _dpiScale));
        }

        private Size SZ(int w, int h)
        {
            return new Size((int)Math.Round(w * _dpiScale), (int)Math.Round(h * _dpiScale));
        }
    }
}
