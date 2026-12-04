using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.WinForms;

namespace Calendarium
{
    /// <summary>
    /// The desktop widget: a borderless window owned by the desktop
    /// (Progman), so it stays below normal windows and survives
    /// "Show desktop". "Move/resize" in the tray menu gives it a frame.
    /// </summary>
    internal sealed class WidgetForm : Form
    {
        private readonly WindowSettings _cfg;
        private readonly WebView2 _view = new WebView2 { Dock = DockStyle.Fill };
        private int _contentHeight;

        public WebView2 View => _view;

        /// <summary>The widget page finished loading (also after every reload).</summary>
        public event Action<WidgetForm> PageReady;

        /// <summary>Set by the tray before a real close; any other close is refused.</summary>
        public bool Exiting;

        public WidgetForm(WindowSettings cfg)
        {
            _cfg = cfg;
            _cfg.Locked = true;   // always start as a widget; the saved bounds are frameless
            Text = "Calendarium";
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            // Never changed at runtime: that would recreate the window handle
            // and leave WebView2 blank. The frame is toggled in CreateParams.
            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(0x1b, 0x1b, 0x1f);
            MinimumSize = new Size(200, 120);
            Icon = Program.AppIcon;
            Bounds = SafeBounds(new Rectangle(cfg.X, cfg.Y, cfg.Width, cfg.Height));
            Opacity = cfg.OpacityPercent / 100.0;
            Controls.Add(_view);
            _view.DefaultBackgroundColor = BackColor;
            UpdateCaption();
        }

        public async void Start()
        {
            _view.NavigationCompleted += (s, e) => { if (e.IsSuccess) PageReady?.Invoke(this); };
            try { await WebPage.InitAsync(_view, "widget", "newtab.html"); }
            catch (Exception ex) when (!IsDisposed) { Program.FatalWebView(ex, true); }
            catch (Exception) { /* window replaced while starting */ }
        }

        /// <summary>The desktop window this widget was created under (Zero = none).</summary>
        public IntPtr OwnerAtCreation { get; private set; }

        // Owner = desktop window; tool window = not in Alt+Tab; caption and
        // sizing border only while unlocked (no system menu = no close box).
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                if (_cfg != null && _cfg.DesktopOwner && !IsHandleCreated)
                {
                    var desktop = Native.Desktop();
                    if (desktop != IntPtr.Zero) cp.Parent = desktop;
                    OwnerAtCreation = desktop;
                }
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                if (_cfg != null && !_cfg.Locked) cp.Style |= Native.WS_CAPTION | Native.WS_THICKFRAME;
                return cp;
            }
        }

        // While locked, keep the widget at the bottom of the Z order even
        // when clicked; while moving it, behave like a normal window.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_WINDOWPOSCHANGING && _cfg.Locked)
            {
                var wp = Marshal.PtrToStructure<Native.WINDOWPOS>(m.LParam);
                wp.hwndInsertAfter = Native.HWND_BOTTOM;
                wp.flags &= ~Native.SWP_NOZORDER;
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
            base.WndProc(ref m);
        }

        public bool Locked
        {
            get => _cfg.Locked;
            set
            {
                if (_cfg.Locked == value) return;
                var client = RectangleToScreen(ClientRectangle);
                _cfg.Locked = value;
                UpdateStyles();               // SetWindowLong + SWP_FRAMECHANGED, same handle
                UpdateCaption();
                // keep the page where it was on screen; the frame grows outwards
                var frame = RectangleToScreen(ClientRectangle);
                Bounds = new Rectangle(Left + client.Left - frame.Left, Top + client.Top - frame.Top,
                                       Width + client.Width - frame.Width, Height + client.Height - frame.Height);
                if (value) { SaveBounds(); FitHeight(); }
                else Activate();
            }
        }

        public bool AutoHeight
        {
            get => _cfg.AutoHeight;
            set { _cfg.AutoHeight = value; FitHeight(); SaveBounds(); }
        }

        public int OpacityPercent
        {
            get => _cfg.OpacityPercent;
            set { _cfg.OpacityPercent = value; Opacity = value / 100.0; _cfg.Save(); }
        }

        private void UpdateCaption()
        {
            Text = _cfg.Locked ? "Calendarium" : "Calendarium — trascina per spostare, poi Blocca dal menu";
        }

        /// <summary>The page reports its content height (physical px).</summary>
        public void OnContentHeight(int px)
        {
            _contentHeight = px;
            FitHeight();
        }

        private void FitHeight()
        {
            if (!_cfg.AutoHeight || _contentHeight <= 0) return;
            var area = Screen.FromRectangle(Bounds).WorkingArea;
            int frame = Height - ClientSize.Height;
            int h = Math.Min(_contentHeight + 2, area.Height - frame);
            ClientSize = new Size(ClientSize.Width, h);
            if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - h - frame);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            SaveBounds();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Alt+F4 & co.: the widget is closed only from the tray ("Esci"),
            // or by Windows logging off.
            if (!Exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Locked = true;
                return;
            }
            SaveBounds();
            base.OnFormClosing(e);
        }

        public void SaveBounds()
        {
            if (WindowState != FormWindowState.Normal || !IsHandleCreated) return;
            // stored without the move frame, so the locked widget keeps its place
            var r = _cfg.Locked ? Bounds : RectangleToScreen(ClientRectangle);
            _cfg.X = r.Left; _cfg.Y = r.Top; _cfg.Width = r.Width; _cfg.Height = r.Height;
            _cfg.Save();
        }

        /// <summary>Saved position if it is still on a screen, else top-right of the primary screen.</summary>
        private static Rectangle SafeBounds(Rectangle r)
        {
            foreach (var s in Screen.AllScreens)
            {
                var vis = Rectangle.Intersect(s.WorkingArea, r);
                if (vis.Width >= 100 && vis.Height >= 60) return r;
            }
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(r.Width, wa.Width), h = Math.Min(r.Height, wa.Height);
            return new Rectangle(wa.Right - w - 24, wa.Top + 24, w, h);
        }
    }

    /// <summary>The extension's own options page in a normal window.</summary>
    internal sealed class OptionsForm : Form
    {
        private readonly WebView2 _view = new WebView2 { Dock = DockStyle.Fill };
        public WebView2 View => _view;

        public OptionsForm()
        {
            Text = "Calendarium — Impostazioni";
            Icon = Program.AppIcon;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(980, 800);
            MinimumSize = new Size(600, 400);
            Controls.Add(_view);
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try { await WebPage.InitAsync(_view, "options", "options.html"); }
            catch (Exception ex) when (!IsDisposed) { Program.FatalWebView(ex, false); Close(); }
            catch (Exception) { /* closed while starting */ }
        }
    }
}
