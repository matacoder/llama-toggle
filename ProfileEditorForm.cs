using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LlamaToggle
{
    // Modal profile editor with a live preview of the llama-server argument string.
    class ProfileEditorForm : Form
    {
        TextBox _name, _svc, _disp, _repo, _quant, _extra, _preview;
        NumericUpDown _ctx, _ngl, _port, _vram;
        List<string> _allNames;
        string _original;
        ToolTip _tip = new ToolTip();

        public Profile Result;

        public ProfileEditorForm(Profile existing, List<string> allNames)
        {
            _allNames = allNames ?? new List<string>();
            _original = existing != null ? existing.Name : null;
            _tip.AutoPopDelay = 15000; _tip.InitialDelay = 400; _tip.ReshowDelay = 100;

            Text = Lang.T(existing == null ? "ed_title_new" : "ed_title_edit");
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(520, 560);
            StartPosition = FormStartPosition.CenterParent;

            int y = 16;
            _name  = Row("ed_name",    "tip_ed_name",    ref y);
            _svc   = Row("ed_service", "tip_ed_service", ref y);
            _disp  = Row("ed_display", null,             ref y);
            _repo  = Row("ed_repo",    "tip_ed_repo",    ref y);
            _quant = Row("ed_quant",   "tip_ed_quant",   ref y);
            _ctx   = RowNum("ed_ctx",  "tip_ed_ctx",  ref y, 256, 1048576, 4096);
            _ngl   = RowNum("ed_ngl",  "tip_ed_ngl",  ref y, 0, 999, 1);
            _port  = RowNum("ed_port", "tip_ed_port", ref y, 1, 65535, 1);
            _vram  = RowNum("ed_vram", "tip_ed_vram", ref y, 1024, 262144, 1024);

            AddLabel(Lang.T("ed_extra"), y + 4);
            _extra = new TextBox();
            StyleText(_extra); _extra.Multiline = true; _extra.ScrollBars = ScrollBars.Vertical;
            _extra.SetBounds(135, y, 365, 64);
            _tip.SetToolTip(_extra, Lang.T("tip_ed_extra"));
            Controls.Add(_extra);
            y += 72;

            AddLabel(Lang.T("ed_args"), y + 4);
            _preview = new TextBox();
            StyleText(_preview); _preview.Multiline = true; _preview.ReadOnly = true;
            _preview.ScrollBars = ScrollBars.Vertical; _preview.BackColor = Theme.Bg;
            _preview.ForeColor = Theme.Subtle; _preview.Font = new Font("Consolas", 8.5f);
            _preview.SetBounds(135, y, 365, 70);
            Controls.Add(_preview);
            y += 80;

            var ok = new AccentButton(); ok.Text = Lang.T("ok"); ok.Base = Theme.Green;
            ok.Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
            ok.SetBounds(ClientSize.Width - 230, y, 100, 36); ok.Click += OnOk;
            Controls.Add(ok);
            var cancel = new AccentButton(); cancel.Text = Lang.T("cancel"); cancel.Base = Theme.Track;
            cancel.Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
            cancel.SetBounds(ClientSize.Width - 120, y, 100, 36);
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);

            Profile p = existing ?? Defaults();
            _name.Text = p.Name; _svc.Text = p.ServiceName; _disp.Text = p.DisplayName;
            _repo.Text = p.Repo; _quant.Text = p.Quant; _extra.Text = p.ExtraArgs;
            _ctx.Value = Clamp(p.ContextSize, _ctx); _ngl.Value = Clamp(p.Ngl, _ngl);
            _port.Value = Clamp(p.Port, _port); _vram.Value = Clamp(p.VramTotalMB, _vram);

            EventHandler upd = delegate { UpdatePreview(); };
            _name.TextChanged += upd; _svc.TextChanged += upd; _repo.TextChanged += upd;
            _quant.TextChanged += upd; _extra.TextChanged += upd;
            _ctx.ValueChanged += upd; _ngl.ValueChanged += upd; _port.ValueChanged += upd;
            UpdatePreview();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle);
        }

        static Profile Defaults()
        {
            return new Profile
            {
                Name = "", ServiceName = "MyModel", DisplayName = "llama.cpp server",
                Repo = "", Quant = "Q4_K_M", ContextSize = 32768, Ngl = 99, Port = 8080,
                VramTotalMB = 24576, ExtraArgs = "--no-mmap -fa on --jinja --metrics", IsActive = false
            };
        }

        static decimal Clamp(int v, NumericUpDown n)
        {
            if (v < n.Minimum) return n.Minimum;
            if (v > n.Maximum) return n.Maximum;
            return v;
        }

        void AddLabel(string text, int y)
        {
            var l = new Label();
            l.Text = text; l.ForeColor = Theme.Subtle; l.AutoSize = false;
            l.TextAlign = ContentAlignment.MiddleLeft;
            l.SetBounds(16, y, 115, 22);
            Controls.Add(l);
        }

        void StyleText(TextBox t)
        {
            t.BackColor = Theme.Card; t.ForeColor = Theme.Text; t.BorderStyle = BorderStyle.FixedSingle;
        }

        TextBox Row(string labelKey, string tipKey, ref int y)
        {
            AddLabel(Lang.T(labelKey), y + 2);
            var t = new TextBox(); StyleText(t);
            t.SetBounds(135, y, 365, 24);
            if (tipKey != null) _tip.SetToolTip(t, Lang.T(tipKey));
            Controls.Add(t);
            y += 32;
            return t;
        }

        NumericUpDown RowNum(string labelKey, string tipKey, ref int y, int min, int max, int step)
        {
            AddLabel(Lang.T(labelKey), y + 2);
            var n = new NumericUpDown();
            n.BackColor = Theme.Card; n.ForeColor = Theme.Text; n.BorderStyle = BorderStyle.FixedSingle;
            n.Minimum = min; n.Maximum = max; n.Increment = step; n.ThousandsSeparator = true;
            n.SetBounds(135, y, 160, 24);
            if (tipKey != null) _tip.SetToolTip(n, Lang.T(tipKey));
            Controls.Add(n);
            y += 32;
            return n;
        }

        Profile Build()
        {
            return new Profile
            {
                Name = _name.Text.Trim(),
                ServiceName = _svc.Text.Trim(),
                DisplayName = _disp.Text.Trim(),
                Repo = _repo.Text.Trim(),
                Quant = _quant.Text.Trim(),
                ContextSize = (int)_ctx.Value,
                Ngl = (int)_ngl.Value,
                Port = (int)_port.Value,
                VramTotalMB = (int)_vram.Value,
                ExtraArgs = _extra.Text.Trim(),
                IsActive = false
            };
        }

        void UpdatePreview()
        {
            try { _preview.Text = Build().PreviewArgs(); }
            catch { _preview.Text = ""; }
        }

        void OnOk(object sender, EventArgs e)
        {
            Profile p = Build();
            if (p.Name.Length == 0) { Warn(Lang.T("v_name")); return; }
            if (p.ServiceName.Length == 0) { Warn(Lang.T("v_service")); return; }
            if (p.Repo.Length == 0) { Warn(Lang.T("v_repo")); return; }
            foreach (var n in _allNames)
            {
                if (string.Equals(n, _original, StringComparison.Ordinal)) continue;
                if (string.Equals(n, p.Name, StringComparison.Ordinal))
                { Warn(string.Format(Lang.T("v_dup"), p.Name)); return; }
            }
            Result = p;
            DialogResult = DialogResult.OK;
            Close();
        }

        void Warn(string s)
        {
            MessageBox.Show(this, s, Lang.T("v_title"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public string OriginalName { get { return _original; } }
    }
}
