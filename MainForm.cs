using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;

namespace LlamaToggle
{
    // Main window + tray. Manages the active profile, provisioning and the service.
    class MainForm : Form
    {
        List<Profile> _profiles;
        AppSettings _settings;
        bool _suppressCombo = false;
        bool _suppressLang = false;

        // top bar
        Label _title = new Label();
        ComboBox _lang = new ComboBox();
        // profile bar
        ComboBox _combo = new ComboBox();
        AccentButton _apply = new AccentButton();
        AccentButton _add = new AccentButton();
        AccentButton _edit = new AccentButton();
        AccentButton _del = new AccentButton();
        // status
        Label _dot = new Label();
        Label _status = new Label();
        // stats card
        CardPanel _card = new CardPanel();
        Label _gpu = new Label();
        Label _vramTxt = new Label();
        VramBar _vramBar = new VramBar();
        Label _stats = new Label();
        // actions
        Label _models = new Label();
        AccentButton _btn = new AccentButton();
        AccentButton _setup = new AccentButton();
        Label _footer = new Label();
        Color _dotColor = Theme.Subtle;
        ToolTip _tip = new ToolTip();

        // tray
        NotifyIcon _tray = new NotifyIcon();
        ContextMenuStrip _menu = new ContextMenuStrip();
        ToolStripMenuItem _miShow, _miToggle, _miAuto, _miSetup, _miExit;

        System.Windows.Forms.Timer _poll = new System.Windows.Forms.Timer();
        Icon _icGreen, _icGray, _icOrange;
        int _tick = 0;
        bool _busy = false;
        bool _reallyExit = false;
        bool _startHidden = false;
        bool _modelsBusy = false;

        Profile Active() { return ProfileStore.Active(_profiles); }

        public MainForm(bool startHidden)
        {
            _startHidden = startHidden;
            _settings = SettingsStore.Load();
            Lang.Cur = (_settings.Language == "ru") ? "ru" : "en";
            _profiles = ProfileStore.Load();
            _tip.AutoPopDelay = 15000; _tip.InitialDelay = 400; _tip.ReshowDelay = 100;

            BuildIcons();
            BuildUi();
            BuildTray();
            Localize();

            _poll.Interval = 2000;
            _poll.Tick += delegate
            {
                if (!_busy) RefreshUI();
                _tick++;
                if (_tick % 15 == 0) RefreshModelsAsync();
            };
            _poll.Start();

            ReloadCombo();
            RefreshUI();
            RefreshModelsAsync();
        }

        // ---------- UI ----------
        void BuildUi()
        {
            Text = "Llama Server";
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(400, 500);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { Icon = _icGray; }

            _title.Text = "Llama Server";
            _title.Font = new Font("Segoe UI Semibold", 15f, FontStyle.Bold);
            _title.AutoSize = false; _title.TextAlign = ContentAlignment.MiddleLeft;
            _title.SetBounds(16, 14, 220, 28);
            Controls.Add(_title);

            _lang.DropDownStyle = ComboBoxStyle.DropDownList;
            _lang.FlatStyle = FlatStyle.Flat;
            _lang.BackColor = Theme.Card; _lang.ForeColor = Theme.Text;
            _lang.SetBounds(280, 15, 104, 24);
            foreach (var n in Lang.Names) _lang.Items.Add(n);
            _lang.SelectedIndexChanged += OnLangChanged;
            Controls.Add(_lang);

            // profile + Apply
            _combo.DropDownStyle = ComboBoxStyle.DropDownList;
            _combo.FlatStyle = FlatStyle.Flat;
            _combo.BackColor = Theme.Card; _combo.ForeColor = Theme.Text;
            _combo.SetBounds(16, 52, 236, 26);
            _combo.SelectedIndexChanged += OnComboChanged;
            Controls.Add(_combo);

            _apply.Base = Theme.Green;
            _apply.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            _apply.SetBounds(260, 51, 124, 28);
            _apply.Click += delegate { ApplyActive(); };
            Controls.Add(_apply);

            _add.Base = Theme.Track; _add.SetBounds(16, 86, 114, 26);
            _add.Click += delegate { AddProfile(); };
            _edit.Base = Theme.Track; _edit.SetBounds(138, 86, 114, 26);
            _edit.Click += delegate { EditProfile(); };
            _del.Base = Theme.Track; _del.SetBounds(260, 86, 124, 26);
            _del.Click += delegate { DeleteProfile(); };
            foreach (var b in new[] { _add, _edit, _del }) b.Font = new Font("Segoe UI", 9f);
            Controls.Add(_add); Controls.Add(_edit); Controls.Add(_del);

            // status (dot + text)
            _status.Font = new Font("Segoe UI", 12f);
            _status.AutoSize = false; _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.SetBounds(0, 120, ClientSize.Width, 26); _status.ForeColor = Theme.Subtle;
            Controls.Add(_status);
            _dot.AutoSize = false; _dot.Size = new Size(14, 14);
            Controls.Add(_dot);
            _dot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(_dotColor)) e.Graphics.FillEllipse(b, 1, 1, 11, 11);
            };

            // stats card
            _card.SetBounds(16, 152, 368, 118);
            Controls.Add(_card);

            _gpu.AutoSize = false; _gpu.TextAlign = ContentAlignment.MiddleCenter;
            _gpu.BackColor = Theme.Card; _gpu.ForeColor = Theme.Text;
            _gpu.Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
            _gpu.SetBounds(8, 8, _card.Width - 16, 18);
            _card.Controls.Add(_gpu);

            _vramTxt.AutoSize = false; _vramTxt.TextAlign = ContentAlignment.MiddleCenter;
            _vramTxt.BackColor = Theme.Card; _vramTxt.ForeColor = Theme.Subtle;
            _vramTxt.Font = new Font("Segoe UI", 9f);
            _vramTxt.SetBounds(8, 30, _card.Width - 16, 18);
            _card.Controls.Add(_vramTxt);

            _vramBar.SetBounds(20, 54, _card.Width - 40, 12);
            _card.Controls.Add(_vramBar);

            _stats.AutoSize = false; _stats.TextAlign = ContentAlignment.MiddleCenter;
            _stats.BackColor = Theme.Card; _stats.ForeColor = Theme.Subtle;
            _stats.Font = new Font("Segoe UI", 9.5f);
            _stats.SetBounds(8, 74, _card.Width - 16, 22);
            _card.Controls.Add(_stats);

            _models.Font = new Font("Segoe UI", 8.5f); _models.ForeColor = Theme.Subtle;
            _models.AutoSize = false; _models.TextAlign = ContentAlignment.MiddleCenter;
            _models.SetBounds(0, 278, ClientSize.Width, 18); _models.Cursor = Cursors.Hand;
            _models.Click += delegate { try { Process.Start("explorer.exe", Config.ModelsDir); } catch { } };
            Controls.Add(_models);

            _btn.Font = new Font("Segoe UI Semibold", 14f, FontStyle.Bold);
            _btn.SetBounds(40, 304, ClientSize.Width - 80, 54);
            _btn.Click += OnToggle;
            Controls.Add(_btn);

            _setup.Base = Theme.Orange;
            _setup.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
            _setup.SetBounds(40, 366, ClientSize.Width - 80, 36);
            _setup.Click += delegate { RunSetup(); };
            Controls.Add(_setup);

            _footer.Font = new Font("Segoe UI", 8f); _footer.ForeColor = Theme.Subtle;
            _footer.AutoSize = false; _footer.TextAlign = ContentAlignment.MiddleCenter;
            _footer.SetBounds(0, ClientSize.Height - 26, ClientSize.Width, 18);
            Controls.Add(_footer);
        }

        // Apply all localized texts + tooltips. Safe to call repeatedly.
        void Localize()
        {
            _suppressLang = true;
            _lang.SelectedIndex = (Lang.Cur == "ru") ? 1 : 0;
            _suppressLang = false;

            _apply.Text = Lang.T("apply"); _apply.Invalidate();
            _add.Text = Lang.T("add"); _add.Invalidate();
            _edit.Text = Lang.T("edit"); _edit.Invalidate();
            _del.Text = Lang.T("delete"); _del.Invalidate();
            _setup.Text = Lang.T("setup"); _setup.Invalidate();

            _tip.SetToolTip(_lang, Lang.T("tip_lang"));
            _tip.SetToolTip(_combo, Lang.T("tip_profile"));
            _tip.SetToolTip(_apply, Lang.T("tip_apply"));
            _tip.SetToolTip(_add, Lang.T("tip_add"));
            _tip.SetToolTip(_edit, Lang.T("tip_edit"));
            _tip.SetToolTip(_del, Lang.T("tip_delete"));
            _tip.SetToolTip(_setup, Lang.T("tip_setup"));
            _tip.SetToolTip(_btn, Lang.T("tip_toggle"));
            _tip.SetToolTip(_vramBar, Lang.T("tip_vram"));
            _tip.SetToolTip(_stats, Lang.T("tip_stats"));
            _tip.SetToolTip(_gpu, Lang.T("tip_gpu"));
            _tip.SetToolTip(_models, Lang.T("tip_models"));

            if (_miShow != null)
            {
                _miShow.Text = Lang.T("tray_open");
                _miToggle.Text = Lang.T("tray_toggle");
                _miSetup.Text = Lang.T("tray_setup");
                _miAuto.Text = Lang.T("tray_autostart");
                _miExit.Text = Lang.T("tray_exit");
            }
        }

        void OnLangChanged(object sender, EventArgs e)
        {
            if (_suppressLang || _lang.SelectedIndex < 0) return;
            Lang.Cur = Lang.Codes[_lang.SelectedIndex];
            _settings.Language = Lang.Cur;
            SettingsStore.Save(_settings);
            Localize();
            RefreshUI();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle);
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startHidden) HideToTray();
        }
        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && !IsHandleCreated) { CreateHandle(); value = false; }
            base.SetVisibleCore(value);
        }

        // ---------- combo / profiles ----------
        void ReloadCombo()
        {
            _suppressCombo = true;
            _combo.Items.Clear();
            int sel = 0;
            for (int i = 0; i < _profiles.Count; i++)
            {
                _combo.Items.Add(_profiles[i].Name);
                if (_profiles[i].IsActive) sel = i;
            }
            if (_combo.Items.Count > 0) _combo.SelectedIndex = sel;
            _suppressCombo = false;
        }

        void OnComboChanged(object sender, EventArgs e)
        {
            if (_suppressCombo || _combo.SelectedIndex < 0) return;
            string name = _combo.Items[_combo.SelectedIndex].ToString();
            if (string.Equals(Active().Name, name, StringComparison.Ordinal)) return;

            ProfileStore.SetActive(_profiles, name);
            ProfileStore.Save(_profiles);
            RefreshUI();

            var ans = MessageBox.Show(this, string.Format(Lang.T("switch_msg"), name),
                Lang.T("switch_title"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (ans == DialogResult.Yes) ApplyActive();
        }

        void AddProfile()
        {
            var ed = new ProfileEditorForm(null, NameList());
            if (ed.ShowDialog(this) == DialogResult.OK)
            {
                ProfileStore.Upsert(_profiles, ed.Result, null);
                ProfileStore.Save(_profiles);
                ReloadCombo(); RefreshUI();
            }
        }

        void EditProfile()
        {
            Profile cur = Selected();
            if (cur == null) return;
            var ed = new ProfileEditorForm(cur, NameList());
            if (ed.ShowDialog(this) == DialogResult.OK)
            {
                ed.Result.IsActive = cur.IsActive;
                ProfileStore.Upsert(_profiles, ed.Result, ed.OriginalName);
                ProfileStore.Save(_profiles);
                ReloadCombo(); RefreshUI();
            }
        }

        void DeleteProfile()
        {
            if (_profiles.Count <= 1)
            {
                MessageBox.Show(this, Lang.T("del_last"), Lang.T("del_title"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Profile cur = Selected();
            if (cur == null) return;
            var ans = MessageBox.Show(this, string.Format(Lang.T("del_msg"), cur.Name),
                Lang.T("del_title"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ans != DialogResult.Yes) return;
            ProfileStore.Delete(_profiles, cur.Name);
            ProfileStore.Save(_profiles);
            ReloadCombo(); RefreshUI();
        }

        Profile Selected()
        {
            if (_combo.SelectedIndex < 0) return null;
            return ProfileStore.Get(_profiles, _combo.Items[_combo.SelectedIndex].ToString());
        }
        List<string> NameList()
        {
            var l = new List<string>();
            foreach (var p in _profiles) l.Add(p.Name);
            return l;
        }

        // ---------- provisioning ----------
        void RunSetup()
        {
            Profile p = Active();
            var dlg = new ProvisionForm(Lang.T("setup") + " — " + p.Name,
                delegate(Provisioner prov) { prov.Provision(p); });
            dlg.ShowDialog(this);
            RefreshUI(); RefreshModelsAsync();
        }

        void ApplyActive()
        {
            Profile p = Active();
            var dlg = new ProvisionForm(Lang.T("apply") + " — " + p.Name,
                delegate(Provisioner prov) { prov.ApplyProfile(p); });
            dlg.ShowDialog(this);
            RefreshUI(); RefreshModelsAsync();
        }

        // ---------- tray ----------
        void BuildTray()
        {
            _miShow   = new ToolStripMenuItem("", null, delegate { ShowFromTray(); });
            _miToggle = new ToolStripMenuItem("", null, OnToggle);
            _miSetup  = new ToolStripMenuItem("", null, delegate { ShowFromTray(); RunSetup(); });
            _miAuto   = new ToolStripMenuItem("", null, delegate { ToggleAutostart(); });
            _miExit   = new ToolStripMenuItem("", null, delegate { _reallyExit = true; Close(); });
            _menu.Items.Add(_miShow);
            _menu.Items.Add(_miToggle);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miSetup);
            _menu.Items.Add(_miAuto);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miExit);

            _tray.Icon = _icGray; _tray.Text = "Llama Server"; _tray.Visible = true;
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { if (Visible) HideToTray(); else ShowFromTray(); };
        }
        void HideToTray() { Hide(); ShowInTaskbar = false; }
        void ShowFromTray() { Show(); ShowInTaskbar = true; WindowState = FormWindowState.Normal; Activate(); BringToFront(); }
        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized) HideToTray();
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); return; }
            _tray.Visible = false;
            base.OnFormClosing(e);
        }

        void BuildIcons()
        {
            _icGreen = MakeIcon(Theme.Green); _icGray = MakeIcon(Theme.Subtle); _icOrange = MakeIcon(Theme.Orange);
        }
        static Icon MakeIcon(Color c)
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Color.Transparent);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, 5, 5, 22, 22);
                    using (var p = new Pen(Color.FromArgb(60, 0, 0, 0), 2)) g.DrawEllipse(p, 5, 5, 22, 22);
                }
                return Icon.FromHandle(bmp.GetHicon());
            }
        }

        // ---------- autostart (Task Scheduler) ----------
        static int RunSchtasks(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("schtasks", args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
                using (var p = Process.Start(psi)) { p.WaitForExit(8000); return p.ExitCode; }
            }
            catch { return -1; }
        }
        static bool AutostartEnabled() { return RunSchtasks("/Query /TN \"" + Config.TaskName + "\"") == 0; }
        void ToggleAutostart()
        {
            if (AutostartEnabled()) RunSchtasks("/Delete /TN \"" + Config.TaskName + "\" /F");
            else
            {
                string exe = Application.ExecutablePath;
                // RL HIGHEST => starts elevated at logon without a UAC prompt.
                int rc = RunSchtasks("/Create /TN \"" + Config.TaskName + "\" /TR \"\\\"" + exe + "\\\" /tray\""
                                     + " /SC ONLOGON /RL HIGHEST /F");
                if (rc != 0)
                    MessageBox.Show(this, "schtasks failed (" + rc + ").",
                        Lang.T("tray_autostart"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            RefreshUI();
        }

        // ---------- rendering ----------
        void RefreshUI()
        {
            Profile p = Active();
            bool exists = ServiceOps.ServiceExists(p.ServiceName);
            bool run = exists && ServiceOps.IsRunning(p.ServiceName);
            bool ready = Provisioner.LlamaPresent() && Provisioner.NssmPresent();

            _apply.Enabled = !_busy && ready;
            _edit.Enabled = _add.Enabled = _del.Enabled = !_busy;
            _setup.Enabled = !_busy;
            _combo.Enabled = !_busy;

            if (!exists)
            {
                _dotColor = Theme.Red; _status.Text = ready ? Lang.T("not_installed") : Lang.T("not_provisioned");
                _status.ForeColor = Theme.Red;
                _btn.Text = "—"; _btn.Enabled = false; _btn.Base = Theme.Track;
                _tray.Icon = _icGray; _tray.Text = "Llama: " + Lang.T("not_installed");
            }
            else if (run)
            {
                _dotColor = Theme.Green; _status.Text = Lang.T("running"); _status.ForeColor = Theme.Text;
                _btn.Text = Lang.T("stop"); _btn.Enabled = !_busy; _btn.Base = Theme.Red;
                _tray.Icon = _icGreen; _tray.Text = "Llama: " + Lang.T("running") + " (" + p.Name + ")";
            }
            else
            {
                _dotColor = Theme.Subtle; _status.Text = Lang.T("stopped"); _status.ForeColor = Theme.Subtle;
                _btn.Text = Lang.T("start"); _btn.Enabled = !_busy; _btn.Base = Theme.Green;
                _tray.Icon = _icGray; _tray.Text = "Llama: " + Lang.T("stopped") + " (" + p.Name + ")";
            }
            _btn.Invalidate();
            LayoutStatus();

            // GPU stats (one nvidia-smi call) + live tok/s
            GpuStats g = ServiceOps.Gpu();
            _gpu.Text = g.Ok ? g.Name : Lang.T("gpu_na");
            _vramBar.Total = p.VramTotalMB; _vramBar.Used = g.Ok ? g.MemUsedMB : -1; _vramBar.Invalidate();
            if (g.Ok)
            {
                int pct = (int)Math.Round(g.MemUsedMB / (double)p.VramTotalMB * 100);
                _vramTxt.Text = Lang.T("vram") + "   " + g.MemUsedMB + " / " + p.VramTotalMB + " MB   (" + pct + "%)";
                string s = g.UtilPct + "%   ·   " + g.TempC + "°C   ·   " + g.PowerW.ToString("0", CultureInfo.InvariantCulture) + " W";
                if (run)
                {
                    double t = ServiceOps.TokensPerSec(p.Port);
                    if (t > 0) s += "   ·   " + t.ToString("0.0", CultureInfo.InvariantCulture) + " " + Lang.T("tok_s");
                }
                _stats.Text = s;
            }
            else { _vramTxt.Text = Lang.T("vram") + "   N/A"; _stats.Text = Lang.T("gpu_na"); }

            _miAuto.Checked = AutostartEnabled();
            _footer.Text = p.ServiceName + "   ·   127.0.0.1:" + p.Port;
            _dot.Invalidate();
        }

        void LayoutStatus()
        {
            Size sz = TextRenderer.MeasureText(_status.Text, _status.Font);
            int total = 14 + 8 + sz.Width;
            int x = (ClientSize.Width - total) / 2;
            _dot.Location = new Point(x, 126);
            _status.SetBounds(x + 22, 120, sz.Width + 20, 26);
        }

        void RefreshModelsAsync()
        {
            if (_modelsBusy) return;
            _modelsBusy = true;
            var t = new Thread(delegate ()
            {
                long bytes = ServiceOps.DirSizeBytes(Config.ModelsDir);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _models.Text = Lang.T("models") + ": " + ServiceOps.HumanSize(bytes) + "   ·   " + Config.ModelsDir;
                        _modelsBusy = false;
                    });
                }
                catch { _modelsBusy = false; }
            });
            t.IsBackground = true; t.Start();
        }

        // ---------- start/stop ----------
        void OnToggle(object sender, EventArgs e)
        {
            Profile p = Active();
            if (_busy || !ServiceOps.ServiceExists(p.ServiceName)) return;
            bool run = ServiceOps.IsRunning(p.ServiceName);
            if (run)
            {
                var ans = MessageBox.Show(this, string.Format(Lang.T("stop_confirm"), p.ServiceName),
                    Lang.T("confirm"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (ans != DialogResult.Yes) return;
            }
            _busy = true; _btn.Enabled = false;
            _dotColor = Theme.Orange; _tray.Icon = _icOrange;
            _status.Text = run ? Lang.T("stopping") : Lang.T("starting"); _status.ForeColor = Theme.Orange;
            LayoutStatus(); _dot.Invalidate();

            var t = new Thread(delegate () { DoToggle(p, run); });
            t.IsBackground = true; t.Start();
        }

        void DoToggle(Profile p, bool stopIt)
        {
            string result;
            try
            {
                using (var sc = new ServiceController(p.ServiceName))
                {
                    if (stopIt)
                    {
                        sc.Stop();
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(Config.StopTimeoutSec));
                        result = Lang.T("stopped");
                    }
                    else
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                        bool up = false;
                        var deadline = DateTime.UtcNow.AddSeconds(Config.StartTimeoutSec);
                        while (DateTime.UtcNow < deadline)
                        {
                            if (ServiceOps.HealthOk(p.Port)) { up = true; break; }
                            Thread.Sleep(1500);
                        }
                        result = up ? Lang.T("running") : Lang.T("started_loading");
                    }
                }
            }
            catch (Exception ex)
            {
                result = Lang.T(stopIt ? "err_stop" : "err_start") + ex.Message;
            }
            BeginInvoke((MethodInvoker)delegate
            {
                _busy = false; _status.Text = result; RefreshUI();
            });
        }

        [STAThread]
        static void Main(string[] args)
        {
            bool hidden = false;
            foreach (var a in args)
                if (a.Equals("/tray", StringComparison.OrdinalIgnoreCase) ||
                    a.Equals("-tray", StringComparison.OrdinalIgnoreCase)) hidden = true;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(hidden));
        }
    }
}
