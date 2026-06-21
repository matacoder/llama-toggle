using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace LlamaToggle
{
    // Provisioning progress window: phase + progress bar + log + Cancel/Close.
    // The Provisioner runs on a worker thread; UI updates via BeginInvoke.
    class ProvisionForm : Form
    {
        Label _phase = new Label();
        VramBar _bar = new VramBar();
        TextBox _log = new TextBox();
        AccentButton _btn = new AccentButton();

        Provisioner _prov = new Provisioner();
        Action<Provisioner> _work;
        Thread _thread;
        bool _done = false;
        bool _failed = false;

        public ProvisionForm(string title, Action<Provisioner> work)
        {
            _work = work;

            Text = title;
            BackColor = Theme.Bg; ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false; MinimizeBox = false;
            ClientSize = new Size(540, 420);
            StartPosition = FormStartPosition.CenterParent;

            _phase.Text = Lang.T("prep");
            _phase.Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
            _phase.AutoSize = false; _phase.TextAlign = ContentAlignment.MiddleLeft;
            _phase.SetBounds(16, 14, ClientSize.Width - 32, 24);
            Controls.Add(_phase);

            _bar.Total = 100; _bar.Used = 0;
            _bar.SetBounds(16, 44, ClientSize.Width - 32, 14);
            Controls.Add(_bar);

            _log.Multiline = true; _log.ReadOnly = true; _log.ScrollBars = ScrollBars.Vertical;
            _log.BackColor = Theme.Card; _log.ForeColor = Theme.Text; _log.BorderStyle = BorderStyle.FixedSingle;
            _log.Font = new Font("Consolas", 9f);
            _log.SetBounds(16, 70, ClientSize.Width - 32, ClientSize.Height - 70 - 64);
            Controls.Add(_log);

            _btn.Text = Lang.T("cancel"); _btn.Base = Theme.Track;
            _btn.Font = new Font("Segoe UI Semibold", 11f, FontStyle.Bold);
            _btn.SetBounds(ClientSize.Width - 156, ClientSize.Height - 50, 140, 36);
            _btn.Click += OnBtn;
            Controls.Add(_btn);

            _prov.OnPhase    = delegate(string s) { UI(delegate { _phase.Text = s; _bar.Used = 0; _bar.Invalidate(); }); };
            _prov.OnLog      = delegate(string s) { UI(delegate { Append(s); }); };
            _prov.OnProgress = delegate(int p)    { UI(delegate { _bar.Used = p; _bar.Invalidate(); }); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _thread = new Thread(Worker);
            _thread.IsBackground = true;
            _thread.Start();
        }

        void Worker()
        {
            try
            {
                _work(_prov);
                _done = true;
                UI(delegate { Finish(true); });
            }
            catch (Exception ex)
            {
                _failed = true; _done = true;
                UI(delegate { Append("ERROR: " + ex.Message); Finish(false); });
            }
        }

        void Finish(bool ok)
        {
            _phase.Text = Lang.T(ok ? "prov_done" : "prov_failed");
            _phase.ForeColor = ok ? Theme.Green : Theme.Red;
            _bar.Used = 100; _bar.Invalidate();
            _btn.Text = Lang.T("close"); _btn.Base = ok ? Theme.Green : Theme.Track;
        }

        void OnBtn(object sender, EventArgs e)
        {
            if (_done) { Close(); return; }
            _prov.Cancel = true;
            _btn.Enabled = false;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_done) { e.Cancel = true; _prov.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        void Append(string s) { _log.AppendText(s + "\r\n"); }

        void UI(Action a)
        {
            if (!IsHandleCreated) return;
            try { BeginInvoke(a); } catch { }
        }

        public bool Failed { get { return _failed; } }
    }
}
