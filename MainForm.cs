using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;

// Главное окно + трей. Управляет активным профилем, провизионингом и сервисом.
class MainForm : Form
{
    // --- профили ---
    List<Profile> _profiles;
    bool _suppressCombo = false;

    // --- UI ---
    Label _title = new Label();
    ComboBox _combo = new ComboBox();
    AccentButton _apply = new AccentButton();
    AccentButton _add = new AccentButton();
    AccentButton _edit = new AccentButton();
    AccentButton _del = new AccentButton();
    Label _dot = new Label();
    Label _status = new Label();
    Label _vramTxt = new Label();
    VramBar _vramBar = new VramBar();
    Label _models = new Label();
    AccentButton _btn = new AccentButton();
    AccentButton _setup = new AccentButton();
    Label _footer = new Label();
    Color _dotColor = Theme.Subtle;

    // --- трей ---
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
        _profiles = ProfileStore.Load();
        BuildIcons();
        BuildUi();
        BuildTray();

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
        ClientSize = new Size(380, 420);
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
        catch { Icon = _icGray; }

        _title.Text = "Llama Server";
        _title.Font = new Font("Segoe UI Semibold", 16f, FontStyle.Bold);
        _title.AutoSize = false; _title.TextAlign = ContentAlignment.MiddleCenter;
        _title.SetBounds(0, 12, ClientSize.Width, 30);
        Controls.Add(_title);

        // профиль + Применить
        _combo.DropDownStyle = ComboBoxStyle.DropDownList;
        _combo.FlatStyle = FlatStyle.Flat;
        _combo.BackColor = Theme.Card; _combo.ForeColor = Theme.Text;
        _combo.SetBounds(16, 50, 224, 24);
        _combo.SelectedIndexChanged += OnComboChanged;
        Controls.Add(_combo);

        _apply.Text = "Применить"; _apply.Base = Theme.Green;
        _apply.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
        _apply.SetBounds(248, 48, 116, 28);
        _apply.Click += delegate { ApplyActive(); };
        Controls.Add(_apply);

        // Add / Edit / Delete
        _add.Text = "Добавить"; _add.Base = Theme.Track; _add.SetBounds(16, 84, 112, 26);
        _add.Click += delegate { AddProfile(); };
        _edit.Text = "Изменить"; _edit.Base = Theme.Track; _edit.SetBounds(136, 84, 112, 26);
        _edit.Click += delegate { EditProfile(); };
        _del.Text = "Удалить"; _del.Base = Theme.Track; _del.SetBounds(256, 84, 108, 26);
        _del.Click += delegate { DeleteProfile(); };
        foreach (var b in new[] { _add, _edit, _del }) b.Font = new Font("Segoe UI", 9f);
        Controls.Add(_add); Controls.Add(_edit); Controls.Add(_del);

        // статус (точка + текст)
        _status.Font = new Font("Segoe UI", 12f);
        _status.AutoSize = false; _status.TextAlign = ContentAlignment.MiddleLeft;
        _status.SetBounds(0, 122, ClientSize.Width, 26); _status.ForeColor = Theme.Subtle;
        Controls.Add(_status);
        _dot.AutoSize = false; _dot.Size = new Size(14, 14);
        Controls.Add(_dot);
        _dot.Paint += delegate(object s, PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(_dotColor)) e.Graphics.FillEllipse(b, 1, 1, 11, 11);
        };

        _vramTxt.Font = new Font("Segoe UI", 9.5f); _vramTxt.ForeColor = Theme.Subtle;
        _vramTxt.AutoSize = false; _vramTxt.TextAlign = ContentAlignment.MiddleCenter;
        _vramTxt.SetBounds(0, 154, ClientSize.Width, 20);
        Controls.Add(_vramTxt);

        _vramBar.SetBounds(40, 178, ClientSize.Width - 80, 14);
        Controls.Add(_vramBar);

        _models.Font = new Font("Segoe UI", 8.5f); _models.ForeColor = Theme.Subtle;
        _models.AutoSize = false; _models.TextAlign = ContentAlignment.MiddleCenter;
        _models.SetBounds(0, 198, ClientSize.Width, 18); _models.Cursor = Cursors.Hand;
        _models.Text = "Models: …";
        _models.Click += delegate { try { Process.Start("explorer.exe", Config.ModelsDir); } catch { } };
        Controls.Add(_models);

        _btn.Font = new Font("Segoe UI Semibold", 14f, FontStyle.Bold);
        _btn.SetBounds(40, 224, ClientSize.Width - 80, 54);
        _btn.Click += OnToggle;
        Controls.Add(_btn);

        _setup.Text = "Установить / Починить"; _setup.Base = Theme.Orange;
        _setup.Font = new Font("Segoe UI Semibold", 10f, FontStyle.Bold);
        _setup.SetBounds(40, 286, ClientSize.Width - 80, 34);
        _setup.Click += delegate { RunSetup(); };
        Controls.Add(_setup);

        _footer.Font = new Font("Segoe UI", 8f); _footer.ForeColor = Theme.Subtle;
        _footer.AutoSize = false; _footer.TextAlign = ContentAlignment.MiddleCenter;
        _footer.SetBounds(0, ClientSize.Height - 26, ClientSize.Width, 18);
        Controls.Add(_footer);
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

    // ---------- combo / профили ----------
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

        var ans = MessageBox.Show(this,
            "Активный профиль переключён на \"" + name + "\".\nПрименить сейчас (остановить и перенастроить сервер)?",
            "Переключение профиля", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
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
            bool wasActive = cur.IsActive;
            ed.Result.IsActive = wasActive;
            ProfileStore.Upsert(_profiles, ed.Result, ed.OriginalName);
            ProfileStore.Save(_profiles);
            ReloadCombo(); RefreshUI();
        }
    }

    void DeleteProfile()
    {
        if (_profiles.Count <= 1)
        {
            MessageBox.Show(this, "Нельзя удалить единственный профиль.", "Удаление",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Profile cur = Selected();
        if (cur == null) return;
        var ans = MessageBox.Show(this, "Удалить профиль \"" + cur.Name + "\"?\n(сервис и модель не трогаются)",
            "Удаление", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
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

    // ---------- провизионинг ----------
    void RunSetup()
    {
        Profile p = Active();
        var dlg = new ProvisionForm("Установка — " + p.Name,
            delegate(Provisioner prov) { prov.Provision(p); });
        dlg.ShowDialog(this);
        RefreshUI(); RefreshModelsAsync();
    }

    void ApplyActive()
    {
        Profile p = Active();
        var dlg = new ProvisionForm("Применение профиля — " + p.Name,
            delegate(Provisioner prov) { prov.ApplyProfile(p); });
        dlg.ShowDialog(this);
        RefreshUI(); RefreshModelsAsync();
    }

    // ---------- трей ----------
    void BuildTray()
    {
        _miShow   = new ToolStripMenuItem("Открыть", null, delegate { ShowFromTray(); });
        _miToggle = new ToolStripMenuItem("Запустить / Остановить", null, OnToggle);
        _miSetup  = new ToolStripMenuItem("Установить / Починить", null, delegate { ShowFromTray(); RunSetup(); });
        _miAuto   = new ToolStripMenuItem("Автозапуск при входе", null, delegate { ToggleAutostart(); });
        _miExit   = new ToolStripMenuItem("Выход", null, delegate { _reallyExit = true; Close(); });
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

    // ---------- автозапуск ----------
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
            int rc = RunSchtasks("/Create /TN \"" + Config.TaskName + "\" /TR \"\\\"" + exe + "\\\" /tray\""
                                 + " /SC ONLOGON /RL HIGHEST /F");
            if (rc != 0)
                MessageBox.Show(this, "Не удалось создать задачу автозапуска (код " + rc + ").",
                    "Автозапуск", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        RefreshUI();
    }

    // ---------- отрисовка ----------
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
            _dotColor = Theme.Red; _status.Text = ready ? "Сервис не установлен" : "Не установлено — нажми «Установить»";
            _status.ForeColor = Theme.Red;
            _btn.Text = "—"; _btn.Enabled = false; _btn.Base = Theme.Track;
            _tray.Icon = _icGray; _tray.Text = "Llama: не установлен";
        }
        else if (run)
        {
            _dotColor = Theme.Green; _status.Text = "Работает"; _status.ForeColor = Theme.Text;
            _btn.Text = "ОСТАНОВИТЬ"; _btn.Enabled = !_busy; _btn.Base = Theme.Red;
            _tray.Icon = _icGreen; _tray.Text = "Llama: работает (" + p.Name + ")";
        }
        else
        {
            _dotColor = Theme.Subtle; _status.Text = "Остановлен"; _status.ForeColor = Theme.Subtle;
            _btn.Text = "ЗАПУСТИТЬ"; _btn.Enabled = !_busy; _btn.Base = Theme.Green;
            _tray.Icon = _icGray; _tray.Text = "Llama: остановлен (" + p.Name + ")";
        }
        _btn.Invalidate();
        LayoutStatus();

        int v = ServiceOps.VramMB();
        _vramBar.Total = p.VramTotalMB; _vramBar.Used = v; _vramBar.Invalidate();
        if (v >= 0)
        {
            int pct = (int)Math.Round(v / (double)p.VramTotalMB * 100);
            _vramTxt.Text = "VRAM   " + v + " / " + p.VramTotalMB + " MB   (" + pct + "%)";
        }
        else _vramTxt.Text = "VRAM   N/A";

        _miAuto.Checked = AutostartEnabled();
        _footer.Text = p.ServiceName + "  ·  127.0.0.1:" + p.Port;
        _dot.Invalidate();
    }

    void LayoutStatus()
    {
        Size sz = TextRenderer.MeasureText(_status.Text, _status.Font);
        int total = 14 + 8 + sz.Width;
        int x = (ClientSize.Width - total) / 2;
        _dot.Location = new Point(x, 128);
        _status.SetBounds(x + 22, 122, sz.Width + 20, 26);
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
                    _models.Text = "Models: " + ServiceOps.HumanSize(bytes) + "  ·  " + Config.ModelsDir;
                    _modelsBusy = false;
                });
            }
            catch { _modelsBusy = false; }
        });
        t.IsBackground = true; t.Start();
    }

    // ---------- старт/стоп ----------
    void OnToggle(object sender, EventArgs e)
    {
        Profile p = Active();
        if (_busy || !ServiceOps.ServiceExists(p.ServiceName)) return;
        bool run = ServiceOps.IsRunning(p.ServiceName);
        if (run)
        {
            var ans = MessageBox.Show(this, "Остановить сервер " + p.ServiceName + "?",
                "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (ans != DialogResult.Yes) return;
        }
        _busy = true; _btn.Enabled = false;
        _dotColor = Theme.Orange; _tray.Icon = _icOrange;
        _status.Text = run ? "Останавливаю…" : "Запускаю…"; _status.ForeColor = Theme.Orange;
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
                    result = "Остановлен";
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
                    result = up ? "Работает" : "Запущен (загрузка модели…)";
                }
            }
        }
        catch (Exception ex)
        {
            result = (stopIt ? "Ошибка остановки: " : "Ошибка запуска: ") + ex.Message;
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
