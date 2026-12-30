using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PvzTrainerGui
{
    internal static class Palette
    {
        // Botanical Obsidian — deep calm charcoal with warm sage & sun-amber accents
        public static readonly Color BgWindow      = Color.FromArgb(14, 17, 16);   // #0E1110
        public static readonly Color BgHeader      = Color.FromArgb(19, 23, 21);   // #131715
        public static readonly Color BgSidebar     = Color.FromArgb(17, 21, 19);   // #111513
        public static readonly Color BgCard        = Color.FromArgb(23, 28, 26);   // #171C1A
        public static readonly Color BgCardHover   = Color.FromArgb(29, 35, 32);   // #1D2320
        public static readonly Color BgInput       = Color.FromArgb(16, 20, 18);   // #101412
        public static Color BgNavActive            = Color.FromArgb(25, 36, 30);   // #19241E
        public static Color NavActiveBorder        = Color.FromArgb(40, 68, 52);

        public static readonly Color BorderOuter   = Color.FromArgb(46, 56, 51);   // #2E3833
        public static readonly Color BorderHair    = Color.FromArgb(34, 41, 38);   // #222926
        public static readonly Color BorderCard    = Color.FromArgb(40, 49, 45);   // #28312D
        public static readonly Color BorderHighlight = Color.FromArgb(50, 61, 56); // subtle top edge
        public static readonly Color BorderInput   = Color.FromArgb(49, 60, 55);   // #313C37

        // Brand logo keeps signature botanical emerald
        public static readonly Color BrandAccent   = Color.FromArgb(88, 168, 122);
        public static readonly Color BrandSoft     = Color.FromArgb(25, 44, 34);
        public static readonly Color BrandBorder   = Color.FromArgb(52, 92, 69);

        // Dynamic camp accent (Botanical Sage for Plant/Normal, Obsidian Violet for Zombie)
        public static Color Accent                 = Color.FromArgb(88, 168, 122); // #58A87A Sage
        public static Color AccentHover            = Color.FromArgb(104, 184, 138);// #68B88A
        public static Color AccentPressed          = Color.FromArgb(72, 146, 104);
        public static Color AccentSoft             = Color.FromArgb(25, 44, 34);   // #192C22
        public static Color AccentSoftHover        = Color.FromArgb(32, 58, 44);
        public static Color AccentBorder           = Color.FromArgb(52, 92, 69);   // #345C45
        public static Color AccentText             = Color.FromArgb(148, 220, 178);// #94DCB2

        public static readonly Color Gold          = Color.FromArgb(219, 170, 78); // #DBAA4E Sun Amber
        public static readonly Color SandGold      = Color.FromArgb(196, 178, 128);// #C4B280 Coin Sand
        public static readonly Color SlateBlue     = Color.FromArgb(124, 162, 178);// #7CA2B2 Unit Mist

        public static readonly Color Danger        = Color.FromArgb(204, 92, 85);  // #CC5C55
        public static readonly Color DangerSoft    = Color.FromArgb(48, 26, 25);   // #301A19
        public static readonly Color DangerBorder  = Color.FromArgb(110, 54, 50);
        public static readonly Color DangerText    = Color.FromArgb(238, 152, 146);

        public static readonly Color TextPrimary   = Color.FromArgb(236, 240, 238);// #ECF0EE
        public static readonly Color TextSecondary = Color.FromArgb(152, 164, 158);// #98A49E
        public static readonly Color TextMuted     = Color.FromArgb(102, 115, 109);// #66736D
        public static Color TextOnAccent           = Color.FromArgb(12, 20, 16);   // #0C1410

        public static readonly Color SwitchOffTrack  = Color.FromArgb(42, 51, 47);
        public static readonly Color SwitchOffBorder = Color.FromArgb(56, 68, 63);
        public static readonly Color SwitchThumb     = Color.FromArgb(238, 243, 240);

        public static bool IsZombieTheme { get; private set; }

        public static void SetZombieTheme(bool zombie)
        {
            IsZombieTheme = zombie;
            if (zombie)
            {
                // Obsidian Violet — deep regal purple for "I, Zombie" camp
                Accent          = Color.FromArgb(158, 110, 236); // #9E6EEC
                AccentHover     = Color.FromArgb(176, 130, 248);
                AccentPressed   = Color.FromArgb(136, 90, 212);
                AccentSoft      = Color.FromArgb(38, 26, 58);    // #261A3A
                AccentSoftHover = Color.FromArgb(50, 35, 76);
                AccentBorder    = Color.FromArgb(96, 66, 148);   // #604294
                AccentText      = Color.FromArgb(214, 186, 255); // #D6BAFF
                TextOnAccent    = Color.FromArgb(248, 244, 255);
                BgNavActive     = Color.FromArgb(35, 24, 54);    // #231836
                NavActiveBorder = Color.FromArgb(88, 60, 134);
            }
            else
            {
                // Botanical Sage — default plant camp
                Accent          = Color.FromArgb(88, 168, 122);
                AccentHover     = Color.FromArgb(104, 184, 138);
                AccentPressed   = Color.FromArgb(72, 146, 104);
                AccentSoft      = Color.FromArgb(25, 44, 34);
                AccentSoftHover = Color.FromArgb(32, 58, 44);
                AccentBorder    = Color.FromArgb(52, 92, 69);
                AccentText      = Color.FromArgb(148, 220, 178);
                TextOnAccent    = Color.FromArgb(12, 20, 16);
                BgNavActive     = Color.FromArgb(25, 36, 30);
                NavActiveBorder = Color.FromArgb(40, 68, 52);
            }
        }
    }

    internal static class Fonts
    {
        public static readonly Font Title     = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
        public static readonly Font Section   = new Font("Microsoft YaHei UI", 9.25f, FontStyle.Bold);
        public static readonly Font Body      = new Font("Microsoft YaHei UI", 9f, FontStyle.Regular);
        public static readonly Font BodyBold  = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
        public static readonly Font Caption   = new Font("Microsoft YaHei UI", 8f, FontStyle.Regular);
        public static readonly Font MetricVal = new Font("Segoe UI Semibold", 13f, FontStyle.Regular);
        public static readonly Font Mono      = new Font("Consolas", 9.5f, FontStyle.Regular);

        public static void DisposeAll()
        {
            try { Title.Dispose(); } catch { }
            try { Section.Dispose(); } catch { }
            try { Body.Dispose(); } catch { }
            try { BodyBold.Dispose(); } catch { }
            try { Caption.Dispose(); } catch { }
            try { MetricVal.Dispose(); } catch { }
            try { Mono.Dispose(); } catch { }
        }
    }

    internal static class NativeWin
    {
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 0x0002;
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int CS_DROPSHADOW = 0x00020000;
        public const int WM_HOTKEY = 0x0312;
        public const int WM_DPICHANGED = 0x02E0;
        public const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private const int SW_RESTORE = 9;

        public static void FocusGameWindow(string gameExePath)
        {
            try
            {
                string targetProcName = "";
                if (!string.IsNullOrWhiteSpace(gameExePath))
                {
                    try { targetProcName = System.IO.Path.GetFileNameWithoutExtension(gameExePath); } catch { }
                }

                int selfPid = System.Diagnostics.Process.GetCurrentProcess().Id;
                var procs = System.Diagnostics.Process.GetProcesses();
                IntPtr bestHwnd = IntPtr.Zero;
                for (int i = 0; i < procs.Length; i++)
                {
                    var p = procs[i];
                    try
                    {
                        if (p.Id == selfPid || p.MainWindowHandle == IntPtr.Zero) continue;
                        string pname = p.ProcessName ?? "";
                        if (pname.IndexOf("修改器", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (pname.IndexOf("PVZHE_Trainer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        string title = p.MainWindowTitle ?? "";
                        bool matchName = !string.IsNullOrEmpty(targetProcName)
                            && string.Equals(pname, targetProcName, StringComparison.OrdinalIgnoreCase);
                        bool matchHeuristic = pname.IndexOf("植物大战僵尸", StringComparison.OrdinalIgnoreCase) >= 0
                            || pname.IndexOf("PVZHE", StringComparison.OrdinalIgnoreCase) >= 0
                            || pname.IndexOf("PlantsVsZombies", StringComparison.OrdinalIgnoreCase) >= 0
                            || title.IndexOf("植物大战僵尸", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (matchName)
                        {
                            bestHwnd = p.MainWindowHandle;
                            break;
                        }
                        if (matchHeuristic && bestHwnd == IntPtr.Zero)
                        {
                            bestHwnd = p.MainWindowHandle;
                        }
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }

                if (bestHwnd != IntPtr.Zero)
                {
                    if (IsIconic(bestHwnd)) ShowWindow(bestHwnd, SW_RESTORE);
                    SetForegroundWindow(bestHwnd);
                }
            }
            catch { }
        }

        public static void BeginWindowDrag(Form form)
        {
            if (form == null || form.IsDisposed) return;
            ReleaseCapture();
            SendMessage(form.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
    }

    internal static class DrawUtil
    {
        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            if (radius <= 0 || bounds.Width < d || bounds.Height < d)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class CardPanel : Panel
    {
        public string HeaderText { get; set; }
        public string HeaderBadge { get; set; }
        public int CornerRadius { get; set; }
        public int DividerY { get; set; }

        public CardPanel()
        {
            CornerRadius = 8;
            DividerY = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.BgCard;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgWindow);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int r = (int)Math.Round(CornerRadius * s);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = DrawUtil.RoundedRect(rect, r))
            using (var fill = new SolidBrush(Palette.BgCard))
            using (var pen = new Pen(Palette.BorderCard, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            // Delicate top-edge highlight line for refined tactile separation
            using (var hi = new Pen(Palette.BorderHighlight, 1f))
            {
                g.DrawLine(hi, r, 1, Width - r - 1, 1);
            }

            if (!string.IsNullOrEmpty(HeaderText))
            {
                int px = (int)Math.Round(16 * s);
                int py = (int)Math.Round(10 * s);
                int sepY = (int)Math.Round(35 * s);
                TextRenderer.DrawText(g, HeaderText, Fonts.Section, new Point(px, py), Palette.TextPrimary);

                if (!string.IsNullOrEmpty(HeaderBadge))
                {
                    var sz = TextRenderer.MeasureText(HeaderBadge, Fonts.Caption);
                    TextRenderer.DrawText(g, HeaderBadge, Fonts.Caption, new Point(Width - sz.Width - (int)Math.Round(14 * s), (int)Math.Round(12 * s)), Palette.TextMuted);
                }

                using (var sep = new Pen(Palette.BorderHair, 1f))
                {
                    g.DrawLine(sep, (int)Math.Round(14 * s), sepY, Width - (int)Math.Round(15 * s), sepY);
                }
            }

            if (DividerY > 0)
            {
                int dy = (int)Math.Round(DividerY * s);
                using (var sep = new Pen(Palette.BorderHair, 1f))
                {
                    g.DrawLine(sep, (int)Math.Round(16 * s), dy, Width - (int)Math.Round(17 * s), dy);
                }
            }
        }
    }

    internal enum ButtonTone
    {
        Neutral,
        Primary,
        SoftAccent,
        Danger,
        Ghost,
        Chip
    }

    internal sealed class FlatButton : Control
    {
        public ButtonTone Tone { get; set; }
        public int CornerRadius { get; set; }
        public bool Active { get; set; }
        private bool _hover;
        private bool _pressed;

        public FlatButton()
        {
            Tone = ButtonTone.Neutral;
            CornerRadius = 6;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = Fonts.Body;
            Size = new Size(92, 30);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Color bg, border, fg;
            if (!Enabled)
            {
                bg = Palette.BgInput;
                border = Palette.BorderHair;
                fg = Palette.TextMuted;
            }
            else if (Tone == ButtonTone.Chip)
            {
                if (Active)
                {
                    bg = _hover ? Palette.AccentSoftHover : Palette.AccentSoft;
                    border = Palette.AccentBorder;
                    fg = Palette.AccentText;
                }
                else
                {
                    bg = _pressed ? Palette.BgInput : (_hover ? Palette.BgCardHover : Color.Transparent);
                    border = _hover ? Palette.BorderCard : Color.Transparent;
                    fg = _hover ? Palette.TextPrimary : Palette.TextSecondary;
                }
            }
            else if (Tone == ButtonTone.Ghost)
            {
                if (Active)
                {
                    bg = Palette.AccentSoft;
                    border = Palette.AccentBorder;
                    fg = Palette.AccentText;
                }
                else
                {
                    bg = _hover ? Palette.BgCardHover : Color.Transparent;
                    border = _hover ? Palette.BorderCard : Palette.BorderHair;
                    fg = _hover ? Palette.TextPrimary : Palette.TextSecondary;
                }
            }
            else if (Active || Tone == ButtonTone.Primary)
            {
                bg = _pressed ? Palette.AccentPressed : (_hover ? Palette.AccentHover : Palette.Accent);
                border = bg;
                fg = Palette.TextOnAccent;
            }
            else if (Tone == ButtonTone.SoftAccent)
            {
                bg = _pressed ? Palette.BgInput : (_hover ? Palette.AccentSoftHover : Palette.AccentSoft);
                border = Palette.AccentBorder;
                fg = Palette.AccentText;
            }
            else if (Tone == ButtonTone.Danger)
            {
                bg = _pressed ? Palette.BgInput : (_hover ? Color.FromArgb(64, 34, 32) : Palette.DangerSoft);
                border = Palette.DangerBorder;
                fg = Palette.DangerText;
            }
            else
            {
                bg = _pressed ? Palette.BgInput : (_hover ? Color.FromArgb(38, 46, 42) : Color.FromArgb(30, 36, 33));
                border = _hover ? Color.FromArgb(64, 77, 71) : Palette.BorderInput;
                fg = Palette.TextPrimary;
            }

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = DrawUtil.RoundedRect(rect, (int)Math.Round(CornerRadius * s)))
            {
                if (bg != Color.Transparent)
                {
                    using (var b = new SolidBrush(bg)) g.FillPath(b, path);
                }
                Color finalBorder = (Focused && Enabled) ? Palette.Accent : border;
                if (finalBorder != Color.Transparent)
                {
                    using (var p = new Pen(finalBorder, 1f)) g.DrawPath(p, path);
                }
            }

            int padX = (int)Math.Round(4 * s);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(padX, 0, Width - padX * 2, Height),
                fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal enum CaptionButtonKind
    {
        Minimize,
        Close
    }

    internal sealed class WindowCaptionButton : Control
    {
        public CaptionButtonKind Kind { get; set; }
        private bool _hover;
        private bool _pressed;

        public WindowCaptionButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Size = new Size(34, 28);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgHeader);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color bg = Color.Transparent;
            Color fg = Palette.TextSecondary;
            if (_hover || _pressed)
            {
                if (Kind == CaptionButtonKind.Close)
                {
                    bg = _pressed ? Color.FromArgb(148, 52, 48) : Color.FromArgb(182, 66, 60);
                    fg = Color.White;
                }
                else
                {
                    bg = _pressed ? Palette.BgInput : Palette.BgCardHover;
                    fg = Palette.TextPrimary;
                }
            }

            if (bg != Color.Transparent)
            {
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = DrawUtil.RoundedRect(rect, (int)Math.Round(5 * s)))
                using (var b = new SolidBrush(bg))
                {
                    g.FillPath(b, path);
                }
            }

            float cx = Width / 2f;
            float cy = Height / 2f;
            float r = 4.5f * s;
            using (var pen = new Pen(fg, 1.4f * s))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                if (Kind == CaptionButtonKind.Minimize)
                {
                    g.DrawLine(pen, cx - r, cy + 0.5f * s, cx + r, cy + 0.5f * s);
                }
                else
                {
                    g.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                    g.DrawLine(pen, cx + r, cy - r, cx - r, cy + r);
                }
            }
        }
    }

    internal enum NavIconKind
    {
        Smart,
        Resources,
        Combat,
        Speed,
        Garden,
        Unlocks,
        Setup
    }

    internal sealed class NavButton : Control
    {
        public bool Selected { get; set; }
        public bool ShowDot { get; set; }
        public NavIconKind IconKind { get; set; }
        private bool _hover;

        public NavButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = Fonts.Body;
            Size = new Size(136, 36);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgSidebar);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            if (Selected || _hover)
            {
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                using (var path = DrawUtil.RoundedRect(rect, (int)Math.Round(6 * s)))
                using (var b = new SolidBrush(Selected ? Palette.BgNavActive : Palette.BgCard))
                {
                    g.FillPath(b, path);
                }
                if (Selected)
                {
                    using (var path = DrawUtil.RoundedRect(rect, (int)Math.Round(6 * s)))
                    using (var p = new Pen(Palette.NavActiveBorder, 1f))
                    {
                        g.DrawPath(p, path);
                    }
                }
            }

            if (Selected)
            {
                int barW = Math.Max(3, (int)Math.Round(3 * s));
                int barY = (int)Math.Round(9 * s);
                using (var bar = new SolidBrush(Palette.Accent))
                using (var barPath = DrawUtil.RoundedRect(new Rectangle(0, barY, barW, Height - barY * 2), 1))
                {
                    g.FillPath(bar, barPath);
                }
            }

            Color iconColor = Selected ? Palette.AccentText : (_hover ? Palette.TextPrimary : Palette.TextMuted);
            Color fg = Selected ? Palette.TextPrimary : (_hover ? Palette.TextPrimary : Palette.TextSecondary);
            Font f = Selected ? Fonts.BodyBold : Fonts.Body;

            DrawNavIcon(g, IconKind, 18f * s, Height / 2f, 5.5f * s, iconColor, 1.35f * s);

            int tx = (int)Math.Round(34 * s);
            int rightPad = ShowDot ? (int)Math.Round(18 * s) : (int)Math.Round(6 * s);
            TextRenderer.DrawText(
                g,
                Text,
                f,
                new Rectangle(tx, 0, Width - tx - rightPad, Height),
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (ShowDot)
            {
                int d = Math.Max(6, (int)Math.Round(6 * s));
                using (var db = new SolidBrush(Palette.Gold))
                {
                    g.FillEllipse(db, Width - d - (int)Math.Round(10 * s), (Height - d) / 2, d, d);
                }
            }
        }

        private static void DrawNavIcon(Graphics g, NavIconKind kind, float cx, float cy, float r, Color color, float stroke)
        {
            using (var pen = new Pen(color, stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                switch (kind)
                {
                    case NavIconKind.Smart:
                        // Minimalist 4-point compass diamond
                        var star = new PointF[]
                        {
                            new PointF(cx, cy - r * 1.05f),
                            new PointF(cx + r * 0.34f, cy - r * 0.34f),
                            new PointF(cx + r * 1.05f, cy),
                            new PointF(cx + r * 0.34f, cy + r * 0.34f),
                            new PointF(cx, cy + r * 1.05f),
                            new PointF(cx - r * 0.34f, cy + r * 0.34f),
                            new PointF(cx - r * 1.05f, cy),
                            new PointF(cx - r * 0.34f, cy - r * 0.34f)
                        };
                        g.DrawPolygon(pen, star);
                        break;

                    case NavIconKind.Resources:
                        // Minimalist sun / coin ring with center dot
                        g.DrawEllipse(pen, cx - r * 0.72f, cy - r * 0.72f, r * 1.44f, r * 1.44f);
                        g.DrawLine(pen, cx, cy - r * 1.15f, cx, cy - r * 0.95f);
                        g.DrawLine(pen, cx, cy + r * 0.95f, cx, cy + r * 1.15f);
                        g.DrawLine(pen, cx - r * 1.15f, cy, cx - r * 0.95f, cy);
                        g.DrawLine(pen, cx + r * 0.95f, cy, cx + r * 1.15f, cy);
                        break;

                    case NavIconKind.Combat:
                        // Crisp minimalist shield
                        var pts = new PointF[]
                        {
                            new PointF(cx, cy - r),
                            new PointF(cx + r * 0.85f, cy - r * 0.55f),
                            new PointF(cx + r * 0.72f, cy + r * 0.30f),
                            new PointF(cx, cy + r),
                            new PointF(cx - r * 0.72f, cy + r * 0.30f),
                            new PointF(cx - r * 0.85f, cy - r * 0.55f)
                        };
                        g.DrawPolygon(pen, pts);
                        break;

                    case NavIconKind.Speed:
                        // Double fast-forward chevrons
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(cx - r * 0.85f, cy - r * 0.65f),
                            new PointF(cx - r * 0.15f, cy),
                            new PointF(cx - r * 0.85f, cy + r * 0.65f)
                        });
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(cx + r * 0.10f, cy - r * 0.65f),
                            new PointF(cx + r * 0.80f, cy),
                            new PointF(cx + r * 0.10f, cy + r * 0.65f)
                        });
                        break;

                    case NavIconKind.Garden:
                        // Minimalist leaf / sprout icon
                        g.DrawArc(pen, cx - r * 0.85f, cy - r * 0.85f, r * 1.7f, r * 1.7f, 180f, 120f);
                        g.DrawLine(pen, cx - r * 0.6f, cy + r * 0.65f, cx + r * 0.65f, cy - r * 0.6f);
                        g.DrawEllipse(pen, cx - r * 0.35f, cy - r * 0.35f, r * 0.7f, r * 0.7f);
                        break;

                    case NavIconKind.Unlocks:
                        // Minimalist 2x2 collection grid
                        float box = r * 0.72f;
                        float gap = r * 0.18f;
                        g.DrawRectangle(pen, cx - box - gap, cy - box - gap, box, box);
                        g.DrawRectangle(pen, cx + gap, cy - box - gap, box, box);
                        g.DrawRectangle(pen, cx - box - gap, cy + gap, box, box);
                        g.DrawRectangle(pen, cx + gap, cy + gap, box, box);
                        break;

                    case NavIconKind.Setup:
                        // Two minimalist slider bars
                        g.DrawLine(pen, cx - r * 0.9f, cy - r * 0.42f, cx + r * 0.9f, cy - r * 0.42f);
                        g.DrawLine(pen, cx - r * 0.9f, cy + r * 0.42f, cx + r * 0.9f, cy + r * 0.42f);
                        using (var fill = new SolidBrush(color))
                        {
                            float d = r * 0.46f;
                            g.FillEllipse(fill, cx - r * 0.35f - d / 2f, cy - r * 0.42f - d / 2f, d, d);
                            g.FillEllipse(fill, cx + r * 0.35f - d / 2f, cy + r * 0.42f - d / 2f, d, d);
                        }
                        break;
                }
            }
        }
    }

    internal sealed class StaticToggleRow : Control
    {
        public string ToggleKey { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }

        private bool _checked;
        private bool _hover;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                }
            }
        }

        public event Action<StaticToggleRow, bool> Toggled;

        public StaticToggleRow()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(292, 52);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter))
            {
                e.Handled = true;
                bool next = !_checked;
                _checked = next;
                Invalidate();
                if (Toggled != null) Toggled(this, next);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && Enabled)
            {
                bool next = !_checked;
                _checked = next;
                Invalidate();
                if (Toggled != null) Toggled(this, next);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var box = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = _checked ? Palette.AccentSoft : (_hover ? Palette.BgCardHover : Palette.BgInput);
            Color bd = _checked ? Palette.AccentBorder : (_hover ? Palette.BorderInput : Palette.BorderHair);

            using (var path = DrawUtil.RoundedRect(box, (int)Math.Round(6 * s)))
            using (var b = new SolidBrush(bg))
            using (var p = new Pen(bd, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }

            int swW = (int)Math.Round(36 * s);
            int swH = (int)Math.Round(20 * s);
            int pad = (int)Math.Round(12 * s);
            int swX = Width - swW - pad;
            int swY = (Height - swH) / 2;

            int textRight = swX - (int)Math.Round(8 * s);
            int titleH = (int)Math.Round(19 * s);
            int subH = (int)Math.Round(16 * s);
            TextRenderer.DrawText(
                g,
                Title ?? "",
                Fonts.BodyBold,
                new Rectangle(pad, (int)Math.Round(8 * s), Math.Max(10, textRight - pad), titleH),
                _checked ? Palette.AccentText : Palette.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (!string.IsNullOrEmpty(Subtitle))
            {
                TextRenderer.DrawText(
                    g,
                    Subtitle,
                    Fonts.Caption,
                    new Rectangle(pad, (int)Math.Round(28 * s), Math.Max(10, textRight - pad), subH),
                    _checked ? Palette.TextSecondary : Palette.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }

            var trackRect = new Rectangle(swX, swY, swW, swH);
            using (var tPath = DrawUtil.RoundedRect(trackRect, Math.Max(4, (swH - 2) / 2)))
            using (var tb = new SolidBrush(_checked ? Palette.Accent : Palette.SwitchOffTrack))
            {
                g.FillPath(tb, tPath);
                if (!_checked)
                {
                    using (var tp = new Pen(Palette.SwitchOffBorder, 1f))
                    {
                        g.DrawPath(tp, tPath);
                    }
                }
            }

            int inset = Math.Max(2, (int)Math.Round(3 * s));
            int knobSize = swH - inset * 2;
            int knobX = _checked ? (swX + swW - knobSize - inset) : (swX + inset);
            int knobY = swY + inset;
            using (var kb = new SolidBrush(Palette.SwitchThumb))
            {
                g.FillEllipse(kb, knobX, knobY, knobSize, knobSize);
            }
        }
    }

    internal sealed class MetricCard : Control
    {
        public string Label { get; set; }
        public string ValueText { get; set; }
        public string SubText { get; set; }
        public Color AccentColor { get; set; }
        public Color StripeColor { get; set; }
        public bool Highlighted { get; set; }

        public MetricCard()
        {
            ValueText = "--";
            SubText = "";
            AccentColor = Palette.TextPrimary;
            StripeColor = Palette.Accent;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(189, 54);
        }

        public void SetData(string valueText, string subText)
        {
            if (ValueText == valueText && SubText == subText) return;
            ValueText = valueText;
            SubText = subText;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgWindow);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            int rad = (int)Math.Round(7 * s);
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color cardFill = Highlighted ? Palette.AccentSoft : Palette.BgCard;
            Color cardBorder = Highlighted ? Palette.AccentBorder : Palette.BorderCard;
            using (var path = DrawUtil.RoundedRect(rect, rad))
            using (var b = new SolidBrush(cardFill))
            using (var p = new Pen(cardBorder, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }

            if (!Highlighted)
            {
                using (var hi = new Pen(Palette.BorderHighlight, 1f))
                {
                    g.DrawLine(hi, rad, 1, Width - rad - 1, 1);
                }
            }

            // Subtle left semantic stripe
            int stripeW = Math.Max(3, (int)Math.Round(3 * s));
            int stripeH = (int)Math.Round(26 * s);
            int stripeY = (Height - stripeH) / 2;
            using (var sb = new SolidBrush(StripeColor))
            using (var sp = DrawUtil.RoundedRect(new Rectangle((int)Math.Round(1 * s), stripeY, stripeW, stripeH), 1))
            {
                g.FillPath(sb, sp);
            }

            int padL = (int)Math.Round(14 * s);
            int padR = (int)Math.Round(11 * s);
            TextRenderer.DrawText(g, Label ?? "", Fonts.Caption, new Rectangle(padL, (int)Math.Round(7 * s), Width - padL - padR, (int)Math.Round(15 * s)), Palette.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, ValueText ?? "--", Fonts.MetricVal, new Rectangle(padL, (int)Math.Round(23 * s), Width - padL - padR, (int)Math.Round(25 * s)), AccentColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (!string.IsNullOrEmpty(SubText))
            {
                TextRenderer.DrawText(g, SubText, Fonts.Caption, new Rectangle(padL, (int)Math.Round(7 * s), Width - padL - padR, (int)Math.Round(15 * s)), Palette.TextSecondary, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    internal sealed class FlatTextBox : Panel
    {
        public TextBox Inner { get; private set; }
        private bool _focused;
        private float _dpiScale = 1f;

        public FlatTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Palette.BgInput;
            Size = new Size(130, 30);

            Inner = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Palette.BgInput,
                ForeColor = Palette.TextPrimary,
                Font = Fonts.Mono
            };
            Inner.GotFocus += (s, e) => { _focused = true; Invalidate(); };
            Inner.LostFocus += (s, e) => { _focused = false; Invalidate(); };
            Controls.Add(Inner);
        }

        public string InputText
        {
            get { return Inner.Text; }
            set { Inner.Text = value; }
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            PositionInner();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            PositionInner();
        }

        private void PositionInner()
        {
            if (Inner == null) return;
            float s = _dpiScale > 0.5f ? _dpiScale : 1f;
            int padX = (int)Math.Round(9 * s);
            int innerH = Inner.PreferredHeight;
            int y = Math.Max(2, (Height - innerH) / 2);
            Inner.SetBounds(padX, y, Math.Max(16, Width - padX * 2), innerH);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (Inner != null) Inner.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            if (Math.Abs(_dpiScale - s) > 0.01f)
            {
                _dpiScale = s;
                PositionInner();
            }
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = DrawUtil.RoundedRect(rect, (int)Math.Round(5 * s)))
            using (var b = new SolidBrush(Palette.BgInput))
            using (var p = new Pen(_focused ? Palette.Accent : Palette.BorderInput, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }
        }
    }

    internal sealed class SegmentedControl : Control
    {
        private string[] _items = new string[0];
        private int _selectedIndex;
        private int _hoverIndex = -1;

        public event Action<int> SelectedIndexChanged;

        public string[] Items
        {
            get { return _items; }
            set
            {
                _items = value ?? new string[0];
                if (_selectedIndex >= _items.Length) _selectedIndex = 0;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                if (_items.Length == 0) return;
                int clamped = Math.Max(0, Math.Min(_items.Length - 1, value));
                if (_selectedIndex != clamped)
                {
                    _selectedIndex = clamped;
                    Invalidate();
                    if (SelectedIndexChanged != null) SelectedIndexChanged(_selectedIndex);
                }
            }
        }

        public SegmentedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = Fonts.Body;
            Size = new Size(340, 30);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_items.Length == 0) return;
            if (e.KeyCode == Keys.Left && _selectedIndex > 0)
            {
                e.Handled = true;
                SelectedIndex = _selectedIndex - 1;
            }
            else if (e.KeyCode == Keys.Right && _selectedIndex < _items.Length - 1)
            {
                e.Handled = true;
                SelectedIndex = _selectedIndex + 1;
            }
        }

        private int HitIndex(int x)
        {
            if (_items.Length == 0 || Width <= 0) return -1;
            int idx = (int)((double)x / Width * _items.Length);
            if (idx < 0) idx = 0;
            if (idx >= _items.Length) idx = _items.Length - 1;
            return idx;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int idx = HitIndex(e.X);
            if (idx != _hoverIndex)
            {
                _hoverIndex = idx;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hoverIndex = -1;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitIndex(e.X);
                if (idx >= 0) SelectedIndex = idx;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var outer = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = DrawUtil.RoundedRect(outer, (int)Math.Round(6 * s)))
            using (var bg = new SolidBrush(Palette.BgInput))
            using (var bd = new Pen(Palette.BorderInput, 1f))
            {
                g.FillPath(bg, path);
                g.DrawPath(bd, path);
            }

            if (_items.Length == 0) return;
            int inset = Math.Max(2, (int)Math.Round(3 * s));
            float segW = (Width - inset * 2f) / _items.Length;
            int innerH = Height - inset * 2;

            for (int i = 0; i < _items.Length; i++)
            {
                int sx = (int)Math.Round(inset + i * segW);
                int sw = (int)Math.Round(inset + (i + 1) * segW) - sx;
                var segRect = new Rectangle(sx, inset, Math.Max(1, sw - 1), Math.Max(1, innerH - 1));

                bool sel = (i == _selectedIndex);
                bool hov = (i == _hoverIndex);

                if (sel || hov)
                {
                    using (var sp = DrawUtil.RoundedRect(segRect, (int)Math.Round(4 * s)))
                    using (var sb = new SolidBrush(sel ? Palette.AccentSoft : Palette.BgCardHover))
                    {
                        g.FillPath(sb, sp);
                        if (sel)
                        {
                            using (var bp = new Pen(Palette.AccentBorder, 1f)) g.DrawPath(bp, sp);
                        }
                    }
                }

                TextRenderer.DrawText(
                    g,
                    _items[i],
                    sel ? Fonts.BodyBold : Fonts.Caption,
                    new Rectangle(sx, 0, sw, Height),
                    sel ? Palette.AccentText : (hov ? Palette.TextPrimary : Palette.TextSecondary),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    internal sealed class FlatSlider : Control
    {
        public double Minimum { get; set; }
        public double Maximum { get; set; }
        public double Step { get; set; }

        private double _value = 1.5;
        private bool _dragging;
        private bool _hover;
        private float _dpiScale = 1f;

        public double Value
        {
            get { return _value; }
            set
            {
                double clamped = Math.Max(Minimum, Math.Min(Maximum, Math.Round(value / Step) * Step));
                if (Math.Abs(_value - clamped) > 0.001)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        public event Action<double> ValueCommitted;
        public event Action<double> ValueChanged;

        public FlatSlider()
        {
            Minimum = 1.0;
            Maximum = 8.0;
            Step = 0.1;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Size = new Size(500, 26);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Left || keyData == Keys.Right) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
            {
                e.Handled = true;
                double delta = e.KeyCode == Keys.Right ? Step : -Step;
                double next = Math.Max(Minimum, Math.Min(Maximum, Math.Round((_value + delta) / Step) * Step));
                if (Math.Abs(_value - next) > 0.001)
                {
                    _value = next;
                    Invalidate();
                    if (ValueChanged != null) ValueChanged(_value);
                    if (ValueCommitted != null) ValueCommitted(_value);
                }
            }
        }

        private void UpdateFromX(int x)
        {
            float s = _dpiScale > 0.5f ? _dpiScale : 1f;
            int pad = (int)Math.Round(10 * s);
            int span = Math.Max(1, Width - pad * 2);
            double ratio = Math.Max(0.0, Math.Min(1.0, (double)(x - pad) / span));
            double raw = Minimum + ratio * (Maximum - Minimum);
            double snapped = Math.Round(raw / Step) * Step;
            if (Math.Abs(_value - snapped) > 0.001)
            {
                _value = snapped;
                Invalidate();
                if (ValueChanged != null) ValueChanged(_value);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _dragging = true;
                UpdateFromX(e.X);
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging) UpdateFromX(e.X);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging)
            {
                _dragging = false;
                Invalidate();
                if (ValueCommitted != null) ValueCommitted(_value);
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            _dpiScale = s;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgCard);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int pad = (int)Math.Round(10 * s);
            int cy = Height / 2;
            int trackH = Math.Max(4, (int)Math.Round(5 * s));
            int trackW = Width - pad * 2;
            double ratio = (Maximum > Minimum) ? ((_value - Minimum) / (Maximum - Minimum)) : 0.0;
            int fillW = (int)Math.Round(trackW * ratio);
            int rad = Math.Max(2, (trackH - 1) / 2);

            using (var bgTrack = new SolidBrush(Palette.SwitchOffTrack))
            using (var pBg = DrawUtil.RoundedRect(new Rectangle(pad, cy - trackH / 2, trackW, trackH), rad))
            {
                g.FillPath(bgTrack, pBg);
            }

            if (fillW > 2)
            {
                using (var fgTrack = new SolidBrush(Palette.Accent))
                using (var pFg = DrawUtil.RoundedRect(new Rectangle(pad, cy - trackH / 2, Math.Max(trackH, fillW), trackH), rad))
                {
                    g.FillPath(fgTrack, pFg);
                }
            }

            int knobR = Math.Max(6, (int)Math.Round((_dragging || _hover ? 7.5 : 6.8) * s));
            int knobX = pad + fillW;
            using (var outer = new SolidBrush(Palette.SwitchThumb))
            using (var ring = new Pen(_dragging ? Palette.AccentHover : Palette.Accent, 2f * s))
            using (var core = new SolidBrush(Palette.Accent))
            {
                g.FillEllipse(outer, knobX - knobR, cy - knobR, knobR * 2, knobR * 2);
                g.DrawEllipse(ring, knobX - knobR, cy - knobR, knobR * 2, knobR * 2);
                int coreR = Math.Max(2, (int)Math.Round(2.2 * s));
                g.FillEllipse(core, knobX - coreR, cy - coreR, coreR * 2, coreR * 2);
            }
        }
    }

    internal sealed class StatusBadge : Control
    {
        private bool _connected;
        private string _label = "未连接游戏";

        public StatusBadge()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(148, 26);
        }

        public void SetState(bool connected, string label)
        {
            if (_connected == connected && _label == label) return;
            _connected = connected;
            _label = label;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgHeader);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color bg = _connected ? Palette.AccentSoft : Palette.BgInput;
            Color bd = _connected ? Palette.AccentBorder : Palette.BorderHair;
            Color dot = _connected ? Palette.Accent : Palette.TextMuted;
            Color fg = _connected ? Palette.AccentText : Palette.TextSecondary;

            using (var path = DrawUtil.RoundedRect(rect, Math.Max(6, (Height - 2) / 2)))
            using (var b = new SolidBrush(bg))
            using (var p = new Pen(bd, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(p, path);
            }

            int dotSize = Math.Max(6, (int)Math.Round(6.5 * s));
            int dotX = (int)Math.Round(10 * s);
            using (var db = new SolidBrush(dot))
            {
                g.FillEllipse(db, dotX, (Height - dotSize) / 2, dotSize, dotSize);
            }

            int tx = dotX + dotSize + (int)Math.Round(6 * s);
            TextRenderer.DrawText(
                g,
                _label,
                Fonts.Caption,
                new Rectangle(tx, 0, Width - tx - (int)Math.Round(8 * s), Height),
                fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class LeafBrandMark : Control
    {
        public LeafBrandMark()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(26, 26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float s = g.DpiX / 96f;
            g.Clear(Parent != null ? Parent.BackColor : Palette.BgHeader);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var bgPath = DrawUtil.RoundedRect(rect, (int)Math.Round(6 * s)))
            using (var bg = new SolidBrush(Palette.BrandSoft))
            using (var bd = new Pen(Palette.BrandBorder, 1f))
            {
                g.FillPath(bg, bgPath);
                g.DrawPath(bd, bgPath);
            }

            float w = Width, h = Height;
            using (var leaf = new GraphicsPath())
            {
                leaf.AddBezier(0.27f * w, 0.73f * h, 0.27f * w, 0.38f * h, 0.50f * w, 0.23f * h, 0.73f * w, 0.23f * h);
                leaf.AddBezier(0.73f * w, 0.23f * h, 0.73f * w, 0.54f * h, 0.54f * w, 0.73f * h, 0.27f * w, 0.73f * h);
                using (var fill = new SolidBrush(Palette.BrandAccent))
                {
                    g.FillPath(fill, leaf);
                }
            }
            using (var vein = new Pen(Palette.BgHeader, 1.3f * s))
            {
                g.DrawLine(vein, 0.31f * w, 0.69f * h, 0.62f * w, 0.38f * h);
            }
        }
    }
}
