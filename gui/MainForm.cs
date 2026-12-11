using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace PvzTrainerGui
{
    internal sealed class MainForm : Form
    {
        private readonly Dictionary<string, StaticToggleRow> _toggleControls =
            new Dictionary<string, StaticToggleRow>(StringComparer.OrdinalIgnoreCase);

        private readonly List<NavButton> _navButtons = new List<NavButton>();
        private readonly List<Panel> _pages = new List<Panel>();

        private readonly float _dpi;

        private StatusBadge _statusBadge;
        private FlatButton _btnTopMost;
        private FlatButton _btnSmartNoPause;
        private bool _smartNoPauseOn;
        private ToolTip _toolTip;
        private MetricCard _metricSun;
        private MetricCard _metricCoin;
        private MetricCard _metricWave;
        private MetricCard _metricUnits;

        private FlatTextBox _txtSun;
        private FlatTextBox _txtCoin;
        private FlatTextBox _txtCrystal;

        private CardPanel _cardAccelSpeed;
        private FlatSlider _accelSlider;
        private Label _lblAccelValue;
        private readonly List<FlatButton> _accelPresetBtns = new List<FlatButton>();
        private FlatTextBox _txtTargetWave;
        private FlatTextBox _txtTargetRound;
        private Label _lblSurvivalInfo;

        // Smart Scene page controls
        private CardPanel _cardSmartToggles;
        private CardPanel _cardSmartActions;
        private readonly List<StaticToggleRow> _smartToggleRows = new List<StaticToggleRow>();
        private string _lastSmartSignature = "";

        private Label _lblModStatus;
        private Label _lblModPath;
        private FlatTextBox _txtGameExe;
        private SegmentedControl _segRenderer;
        private FlatButton _btnSetupLaunch;

        // Preferences, Save Backup & Global Hotkeys
        private TrainerSettings _settings;
        private CardPanel _cardSaveBackup;
        private StaticToggleRow _toggleHotkeys;
        private bool _hotkeysEnabled;
        private bool _hotkeysRegistered;
        private bool _wasConnected;
        private bool _isZombieTheme;
        private volatile bool _applyingSavedPrefs;

        private const int HotkeyIdSun = 101;
        private const int HotkeyIdCooldown = 102;
        private const int HotkeyIdInvincible = 103;
        private const int HotkeyIdFire = 104;
        private const int HotkeyIdAddSun = 105;
        private const int HotkeyIdClearEnemy = 106;

        private Label _lblFooterMsg;
        private System.Windows.Forms.Timer _pollTimer;
        private int _requestInFlight;
        private bool _syncingUi;
        private bool _draggingAccelSlider;
        private GameStatus _lastStatus = new GameStatus();
        private bool _initializedInputsFromGame;

        private int S(int px) { return (int)Math.Round(px * _dpi); }
        private Rectangle R(int x, int y, int w, int h) { return new Rectangle(S(x), S(y), S(w), S(h)); }
        private Size Sz(int w, int h) { return new Size(S(w), S(h)); }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= NativeWin.WS_MINIMIZEBOX;
                cp.ClassStyle |= NativeWin.CS_DROPSHADOW;
                return cp;
            }
        }

        public MainForm()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                _dpi = g.DpiX / 96f;
            }
            if (_dpi < 0.75f || _dpi > 4.0f) _dpi = 1.0f;

            _settings = TrainerSettings.Load();
            _smartNoPauseOn = _settings.SmartNoPause;
            _hotkeysEnabled = _settings.HotkeysEnabled;

            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            Text = "植物大战僵尸杂交版 · 修改器";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = Sz(820, 600);
            BackColor = Palette.BgWindow;
            ForeColor = Palette.TextPrimary;
            Font = Fonts.Body;
            DoubleBuffered = true;

            _syncingUi = true;
            BuildLayout();
            ApplyLoadedSettingsToUi();
            _syncingUi = false;
            ResumeLayout(false);
            PerformLayout();

            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            RefreshModInstallView();
            RefreshSaveBackupBadge();
            SelectPage(0);

            _pollTimer = new System.Windows.Forms.Timer { Interval = 1500 };
            _pollTimer.Tick += (s, e) =>
            {
                if (WindowState != FormWindowState.Minimized)
                {
                    RequestAsync(BridgeClient.QueryStatus, false);
                }
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Palette.BorderOuter, 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SyncHotkeys(false);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterAllHotkeys();
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeWin.WM_HOTKEY)
            {
                HandleGlobalHotkey(m.WParam.ToInt32());
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SyncHotkeys(false);
            RequestAsync(BridgeClient.QueryStatus, false);
            _pollTimer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            UnregisterAllHotkeys();
            SaveSettings();
            if (_pollTimer != null)
            {
                _pollTimer.Stop();
                _pollTimer.Dispose();
            }
            if (_smartNoPauseOn)
            {
                try { BridgeClient.SetToggle("smartNoPause", false); } catch { }
            }
            if (_toolTip != null)
            {
                _toolTip.Dispose();
            }
            base.OnFormClosed(e);
        }

        private void ApplyLoadedSettingsToUi()
        {
            if (_settings == null) return;

            TopMost = _settings.TopMost;
            if (_btnTopMost != null)
            {
                _btnTopMost.Active = TopMost;
                _btnTopMost.Invalidate();
            }

            _smartNoPauseOn = _settings.SmartNoPause;
            if (_btnSmartNoPause != null)
            {
                _btnSmartNoPause.Active = _smartNoPauseOn;
                _btnSmartNoPause.Invalidate();
            }

            if (_accelSlider != null)
            {
                _accelSlider.Value = _settings.AccelSpeed;
                _lblAccelValue.Text = _settings.AccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "x";
                HighlightAccelPreset(_settings.AccelSpeed);
            }

            if (_segRenderer != null)
            {
                _segRenderer.SelectedIndex = _settings.RendererIndex;
            }

            if (_txtGameExe != null)
            {
                string exePath = !string.IsNullOrEmpty(_settings.GameExePath) && File.Exists(_settings.GameExePath)
                    ? _settings.GameExePath
                    : ModInstaller.DetectGameExe();
                _txtGameExe.InputText = exePath;
            }

            _hotkeysEnabled = _settings.HotkeysEnabled;
            if (_toggleHotkeys != null)
            {
                _toggleHotkeys.Checked = _hotkeysEnabled;
            }
        }

        private void SaveSettings()
        {
            if (_syncingUi || _settings == null) return;
            _settings.TopMost = TopMost;
            _settings.SmartNoPause = _smartNoPauseOn;
            if (_accelSlider != null) _settings.AccelSpeed = _accelSlider.Value;
            if (_segRenderer != null) _settings.RendererIndex = _segRenderer.SelectedIndex;
            if (_txtGameExe != null) _settings.GameExePath = _txtGameExe.InputText.Trim();
            _settings.HotkeysEnabled = _hotkeysEnabled;
            TrainerSettings.Save(_settings);
        }

        private void SyncHotkeys(bool showFeedback)
        {
            UnregisterAllHotkeys();
            if (!_hotkeysEnabled || !IsHandleCreated || IsDisposed)
            {
                if (showFeedback) SetFooter("已关闭全局快捷键");
                return;
            }

            int okCount = 0;
            uint[] vks = { 0x70, 0x71, 0x72, 0x73, 0x74, 0x75 }; // F1 - F6
            int[] ids = { HotkeyIdSun, HotkeyIdCooldown, HotkeyIdInvincible, HotkeyIdFire, HotkeyIdAddSun, HotkeyIdClearEnemy };
            for (int i = 0; i < ids.Length; i++)
            {
                if (NativeWin.RegisterHotKey(Handle, ids[i], NativeWin.MOD_NOREPEAT, vks[i]))
                {
                    okCount++;
                }
            }
            _hotkeysRegistered = okCount > 0;
            if (showFeedback)
            {
                SetFooter(okCount == ids.Length
                    ? "已启用全局快捷键（F1 - F6）"
                    : ("全局快捷键已启用（" + okCount + "/" + ids.Length + " 个可用，部分按键被其他软件占用）"));
            }
        }

        private void UnregisterAllHotkeys()
        {
            if (!_hotkeysRegistered || !IsHandleCreated) return;
            int[] ids = { HotkeyIdSun, HotkeyIdCooldown, HotkeyIdInvincible, HotkeyIdFire, HotkeyIdAddSun, HotkeyIdClearEnemy };
            for (int i = 0; i < ids.Length; i++)
            {
                try { NativeWin.UnregisterHotKey(Handle, ids[i]); } catch { }
            }
            _hotkeysRegistered = false;
        }

        private void ToggleByKey(string key)
        {
            bool cur = false;
            if (_lastStatus != null && _lastStatus.Toggles != null)
            {
                _lastStatus.Toggles.TryGetValue(key, out cur);
            }
            bool next = !cur;
            RequestAsync(() => BridgeClient.SetToggle(key, next), true);
        }

        private void HandleGlobalHotkey(int id)
        {
            if (!_hotkeysEnabled) return;
            if (_lastStatus == null || !_lastStatus.Connected)
            {
                SetFooter("尚未连接到游戏，快捷键暂不可用");
                return;
            }

            bool zombieSide = _lastStatus.InBattle && (HasTrait(_lastStatus.Traits, "side_zombie") || HasTrait(_lastStatus.Traits, "feat_izm") || HasTrait(_lastStatus.Traits, "feat_izm2"));
            switch (id)
            {
                case HotkeyIdSun:
                    ToggleByKey("sunMax");
                    break;
                case HotkeyIdCooldown:
                    ToggleByKey("noCooldown");
                    break;
                case HotkeyIdInvincible:
                    ToggleByKey(zombieSide ? "zombieInvincible" : "plantInvincible");
                    break;
                case HotkeyIdFire:
                    ToggleByKey(zombieSide ? "zombieSpeed" : "unlimitedFire");
                    break;
                case HotkeyIdAddSun:
                    AddDeltaSun(500);
                    break;
                case HotkeyIdClearEnemy:
                    RequestAsync(() => BridgeClient.RunAction(zombieSide ? "kill_plants" : "kill_zombies"), true);
                    break;
            }
        }

        private void SyncPreferencesToGame()
        {
            if (_settings == null) return;
            bool needNoPause = _settings.SmartNoPause;
            double savedAccel = _settings.AccelSpeed;
            bool needAccel = Math.Abs(savedAccel - 1.5) > 0.04;
            if (!needNoPause && !needAccel) return;

            _applyingSavedPrefs = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                GameStatus latest = null;
                try
                {
                    if (needNoPause)
                    {
                        latest = BridgeClient.SetToggle("smartNoPause", true);
                    }
                    if (needAccel)
                    {
                        latest = BridgeClient.SetAccelSpeed(savedAccel);
                    }
                }
                catch
                {
                }
                finally
                {
                    _applyingSavedPrefs = false;
                }

                if (latest != null && !IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke((Action)(() => ApplyStatusToUi(latest, false)));
                    }
                    catch { }
                }
            });
        }

        private void BindDrag(Control ctrl)
        {
            ctrl.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    NativeWin.BeginWindowDrag(this);
                }
            };
        }

        private void BuildLayout()
        {
            // Inner root container inset by 1px so outer crisp 1px window border always stays visible
            var root = new Panel
            {
                Bounds = new Rectangle(1, 1, ClientSize.Width - 2, ClientSize.Height - 2),
                BackColor = Palette.BgWindow
            };
            Controls.Add(root);

            int rw = root.Width;
            int headerH = S(52);
            int metricH = S(76);
            int footerH = S(32);
            int bodyY = headerH + metricH;
            int bodyH = root.Height - bodyY - footerH;
            int sideW = S(158);
            int contentW = rw - sideW;

            // 1. Unified Custom Title & Header Bar
            var header = new Panel
            {
                Bounds = new Rectangle(0, 0, rw, headerH),
                BackColor = Palette.BgHeader
            };
            header.Paint += (s, e) =>
            {
                using (var pen = new Pen(Palette.BorderHair, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
                    int divX = S(724);
                    e.Graphics.DrawLine(pen, divX, S(15), divX, header.Height - S(15));
                }
            };
            BindDrag(header);
            root.Controls.Add(header);

            var brand = new LeafBrandMark { Bounds = R(16, 13, 26, 26) };
            BindDrag(brand);
            header.Controls.Add(brand);

            var lblTitle = new Label
            {
                Text = "杂交版修改器",
                Font = Fonts.Title,
                ForeColor = Palette.TextPrimary,
                BackColor = Color.Transparent,
                Bounds = R(50, 13, 106, 26),
                TextAlign = ContentAlignment.MiddleLeft
            };
            BindDrag(lblTitle);
            header.Controls.Add(lblTitle);

            var lblVer = new Label
            {
                Text = "0.34",
                Font = Fonts.Caption,
                ForeColor = Palette.TextMuted,
                BackColor = Color.Transparent,
                Bounds = R(156, 15, 36, 22),
                TextAlign = ContentAlignment.MiddleLeft
            };
            BindDrag(lblVer);
            header.Controls.Add(lblVer);

            _statusBadge = new StatusBadge { Bounds = R(202, 13, 196, 26) };
            BindDrag(_statusBadge);
            header.Controls.Add(_statusBadge);

            _btnTopMost = new FlatButton
            {
                Text = "置顶",
                Tone = ButtonTone.Ghost,
                Bounds = R(444, 11, 56, 30)
            };
            _btnTopMost.Click += (s, e) =>
            {
                TopMost = !TopMost;
                _btnTopMost.Active = TopMost;
                _btnTopMost.Invalidate();
                SaveSettings();
                SetFooter(TopMost ? "已开启窗口置顶" : "已取消窗口置顶");
            };
            header.Controls.Add(_btnTopMost);

            var btnReset = new FlatButton
            {
                Text = "全部重置",
                Tone = ButtonTone.Neutral,
                Bounds = R(508, 11, 82, 30)
            };
            btnReset.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("reset_all"), true);
            header.Controls.Add(btnReset);

            _btnSmartNoPause = new FlatButton
            {
                Text = "操作不暂停",
                Tone = ButtonTone.Ghost,
                Bounds = R(598, 11, 112, 30)
            };
            _btnSmartNoPause.Click += (s, e) =>
            {
                bool next = !_smartNoPauseOn;
                _smartNoPauseOn = next;
                _btnSmartNoPause.Active = next;
                _btnSmartNoPause.Invalidate();
                SaveSettings();
                if (_lastStatus != null && _lastStatus.Connected)
                {
                    RequestAsync(() => BridgeClient.SetToggle("smartNoPause", next), true);
                }
                else
                {
                    SetFooter(next ? "已记住「操作不暂停」，启动游戏连接后自动生效" : "已关闭「操作不暂停」");
                }
            };
            _toolTip = new ToolTip { InitialDelay = 300, AutoPopDelay = 6000 };
            _toolTip.SetToolTip(_btnSmartNoPause, "开启后：切换到本修改器操作时游戏不暂停；切换到其他窗口仍自动暂停");
            header.Controls.Add(_btnSmartNoPause);

            var btnMin = new WindowCaptionButton
            {
                Kind = CaptionButtonKind.Minimize,
                Bounds = R(736, 12, 34, 28)
            };
            btnMin.Click += (s, e) => { WindowState = FormWindowState.Minimized; };
            header.Controls.Add(btnMin);

            var btnClose = new WindowCaptionButton
            {
                Kind = CaptionButtonKind.Close,
                Bounds = R(774, 12, 34, 28)
            };
            btnClose.Click += (s, e) => { Close(); };
            header.Controls.Add(btnClose);

            // 2. Telemetry Strip
            var metricHost = new Panel
            {
                Bounds = new Rectangle(0, headerH, rw, metricH),
                BackColor = Palette.BgWindow
            };
            metricHost.Paint += (s, e) =>
            {
                using (var pen = new Pen(Palette.BorderHair, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, metricHost.Height - 1, metricHost.Width, metricHost.Height - 1);
                }
            };
            root.Controls.Add(metricHost);

            _metricSun = new MetricCard
            {
                Label = "当前阳光",
                AccentColor = Palette.Gold,
                StripeColor = Palette.Gold,
                Bounds = R(16, 11, 189, 54)
            };
            _metricCoin = new MetricCard
            {
                Label = "金币 / 钻石",
                AccentColor = Palette.TextPrimary,
                StripeColor = Palette.SandGold,
                Bounds = R(215, 11, 189, 54)
            };
            _metricWave = new MetricCard
            {
                Label = "波次进度",
                AccentColor = Palette.AccentText,
                StripeColor = Palette.Accent,
                Bounds = R(414, 11, 189, 54)
            };
            _metricUnits = new MetricCard
            {
                Label = "场内单位",
                AccentColor = Palette.TextPrimary,
                StripeColor = Palette.SlateBlue,
                Bounds = R(613, 11, 189, 54)
            };

            metricHost.Controls.Add(_metricSun);
            metricHost.Controls.Add(_metricCoin);
            metricHost.Controls.Add(_metricWave);
            metricHost.Controls.Add(_metricUnits);

            // 3. Left Sidebar Navigation Rail
            var sidebar = new Panel
            {
                Bounds = new Rectangle(0, bodyY, sideW, bodyH),
                BackColor = Palette.BgSidebar
            };
            sidebar.Paint += (s, e) =>
            {
                using (var pen = new Pen(Palette.BorderHair, 1f))
                {
                    e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
                }
            };
            root.Controls.Add(sidebar);

            AddNavItem(sidebar, 0, NavIconKind.Smart, "智能场景");
            AddNavItem(sidebar, 1, NavIconKind.Resources, "资源与卡牌");
            AddNavItem(sidebar, 2, NavIconKind.Combat, "战斗辅助");
            AddNavItem(sidebar, 3, NavIconKind.Speed, "波次与倍速");
            AddNavItem(sidebar, 4, NavIconKind.Unlocks, "进度与解锁");
            AddNavItem(sidebar, 5, NavIconKind.Setup, "模组与连接");

            // 4. Right Content Area
            var contentHost = new Panel
            {
                Bounds = new Rectangle(sideW, bodyY, contentW, bodyH),
                BackColor = Palette.BgWindow
            };
            root.Controls.Add(contentHost);

            _pages.Add(BuildPageSmart());
            _pages.Add(BuildPageResources());
            _pages.Add(BuildPageCombat());
            _pages.Add(BuildPageWaveSpeed());
            _pages.Add(BuildPageUnlocks());
            _pages.Add(BuildPageModSetup());

            foreach (var p in _pages)
            {
                p.Bounds = new Rectangle(0, 0, contentHost.Width, contentHost.Height);
                p.Visible = false;
                contentHost.Controls.Add(p);
            }

            // 5. Minimal Footer Bar
            var footer = new Panel
            {
                Bounds = new Rectangle(0, root.Height - footerH, rw, footerH),
                BackColor = Palette.BgHeader
            };
            footer.Paint += (s, e) =>
            {
                using (var pen = new Pen(Palette.BorderHair, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
                }
            };
            root.Controls.Add(footer);

            _lblFooterMsg = new Label
            {
                Text = "就绪",
                Font = Fonts.Caption,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(16, 6, 786, 20),
                TextAlign = ContentAlignment.MiddleLeft
            };
            footer.Controls.Add(_lblFooterMsg);
        }

        private void AddNavItem(Panel sidebar, int index, NavIconKind icon, string title)
        {
            var btn = new NavButton
            {
                IconKind = icon,
                Text = title,
                Bounds = R(11, 14 + index * 42, 136, 36)
            };
            btn.Click += (s, e) => SelectPage(index);
            _navButtons.Add(btn);
            sidebar.Controls.Add(btn);
        }

        private void SelectPage(int idx)
        {
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = (i == idx);
                _navButtons[i].Selected = (i == idx);
                _navButtons[i].Invalidate();
            }
            if (idx == 0 && (_lastStatus == null || !_lastStatus.Connected)) RefreshSmartPage(_lastStatus);
            if (idx == 4) RefreshSaveBackupBadge();
            if (idx == 5) RefreshModInstallView();
        }

        private FlatTextBox CreateFlatBox(string text, int x, int y, int w, int h)
        {
            return new FlatTextBox
            {
                InputText = text,
                Bounds = R(x, y, w, h)
            };
        }

        // ==================== PAGE 0: 智能场景 ====================
        private sealed class SmartToggleSpec
        {
            public string Key;
            public string Title;
            public string Subtitle;
            public SmartToggleSpec(string key, string title, string subtitle)
            {
                Key = key;
                Title = title;
                Subtitle = subtitle;
            }
        }

        private sealed class SmartActionSpec
        {
            public string Id;
            public string Text;
            public ButtonTone Tone;
            public Action Handler;
            public SmartActionSpec(string id, string text, ButtonTone tone, Action handler)
            {
                Id = id;
                Text = text;
                Tone = tone;
                Handler = handler;
            }
        }

        private Panel BuildPageSmart()
        {
            var page = new Panel { BackColor = Palette.BgWindow };

            // Fixed reserved geometry: never resizes or shifts regardless of how many items match
            _cardSmartToggles = new CardPanel
            {
                HeaderText = "当前适用功能",
                HeaderBadge = "",
                Bounds = R(16, 12, 628, 280)
            };
            page.Controls.Add(_cardSmartToggles);

            _cardSmartActions = new CardPanel
            {
                HeaderText = "快捷操作",
                HeaderBadge = "",
                Bounds = R(16, 302, 628, 126)
            };
            page.Controls.Add(_cardSmartActions);

            RefreshSmartPage(new GameStatus { Connected = false });
            return page;
        }

        private static bool HasTrait(List<string> traits, string key)
        {
            if (traits == null) return false;
            for (int i = 0; i < traits.Count; i++)
            {
                if (string.Equals(traits[i], key, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void AddUniqueToggle(List<SmartToggleSpec> list, HashSet<string> seen, string key, string title, string sub)
        {
            if (list.Count >= 8 || !seen.Add(key)) return;
            list.Add(new SmartToggleSpec(key, title, sub));
        }

        private static void AddUniqueAction(List<SmartActionSpec> list, HashSet<string> seen, string id, string text, ButtonTone tone, Action handler)
        {
            if (list.Count >= 6 || !seen.Add(id)) return;
            list.Add(new SmartActionSpec(id, text, tone, handler));
        }

        private void RefreshSmartPage(GameStatus st)
        {
            if (_cardSmartToggles == null) return;

            bool connected = st != null && st.Connected;
            var traits = connected && st.Traits != null ? st.Traits : new List<string>();

            var recToggles = new List<SmartToggleSpec>();
            var seenT = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var recActions = new List<SmartActionSpec>();
            var seenA = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!connected)
            {
                // Offline / first-time mode: centered one-click launch in main card, minimal utility actions below
                AddUniqueAction(recActions, seenA, "reconnect", "重新检测连接", ButtonTone.Neutral, () => RequestAsync(BridgeClient.QueryStatus, true));
                AddUniqueAction(recActions, seenA, "open_mods", "打开 Mods 目录", ButtonTone.Neutral, () =>
                {
                    try { ModInstaller.OpenFolder(ModInstaller.ModsDir); SetFooter("已打开 Mods 目录"); }
                    catch (Exception ex) { SetFooter("打开失败：" + ex.Message); }
                });
            }
            else if (st.InBattle)
            {
                bool isZombieSide = HasTrait(traits, "side_zombie") || HasTrait(traits, "feat_izm") || HasTrait(traits, "feat_izm2");
                bool isPickStage = HasTrait(traits, "stage_pick");

                if (isPickStage)
                {
                    // Card selection stage: only show card-selection relevant switches
                    AddUniqueToggle(recToggles, seenT, "packetSelect", "自由选卡", "解除关卡选卡限制");
                    AddUniqueToggle(recToggles, seenT, "packetOpenAll", "全植物与道具解锁", "解锁全部卡牌、铲子与推车");
                    AddUniqueToggle(recToggles, seenT, "expandSlots", "扩展卡槽上限", "卡槽扩至 14 格，可多带卡牌");
                    if (HasTrait(traits, "feat_sun"))
                    {
                        AddUniqueToggle(recToggles, seenT, "sunMax", isZombieSide ? "无限脑光" : "无限阳光",
                            isZombieSide ? "放置僵尸 0 消耗，脑光不足也能放" : "种植 0 消耗，阳光不足也能种");
                    }
                    if (HasTrait(traits, "feat_sun"))
                    {
                        AddUniqueAction(recActions, seenA, isZombieSide ? "add_brain_sun" : "add_sun",
                            isZombieSide ? "+500 脑光" : "+500 阳光", ButtonTone.Neutral, () => AddDeltaSun(500));
                    }
                }
                else
                {
                    // Active combat: strictly match ONLY active traits of this level (official or custom)
                    if (HasTrait(traits, "feat_fog"))
                    {
                        AddUniqueToggle(recToggles, seenT, "clearFog", "驱散迷雾", "隐藏迷雾视野并吹散魔雾效果");
                    }
                    if (HasTrait(traits, "feat_vase"))
                    {
                        AddUniqueToggle(recToggles, seenT, "vaseXray", "罐子透视", "直接透视场上所有罐子内容");
                    }
                    if (HasTrait(traits, "feat_conveyor"))
                    {
                        AddUniqueToggle(recToggles, seenT, "conveyorFast", "传送带加速", "大幅加快传送带发牌间隔");
                    }
                    if (HasTrait(traits, "feat_slot"))
                    {
                        AddUniqueToggle(recToggles, seenT, "slotFree", "免费无CD拉霸", "老虎机 0 阳光消耗且无冷却");
                    }
                    if (HasTrait(traits, "feat_gemmatch"))
                    {
                        AddUniqueToggle(recToggles, seenT, "gemFree", "宝石迷阵免费", "填坑与刷新棋盘 0 阳光消耗");
                    }

                    if (isZombieSide)
                    {
                        if (HasTrait(traits, "feat_sun"))
                        {
                            AddUniqueToggle(recToggles, seenT, "sunMax", "无限脑光", "放置僵尸 0 消耗，脑光不足也能放");
                        }
                        if (HasTrait(traits, "feat_seedbank"))
                        {
                            AddUniqueToggle(recToggles, seenT, "noCooldown", "卡牌无冷却", "放置僵尸后立即可再次放置");
                        }
                        AddUniqueToggle(recToggles, seenT, "zombieInvincible", "僵尸无敌", "己方僵尸与靶子免疫植物伤害");
                        AddUniqueToggle(recToggles, seenT, "oneHitKillPlant", "植物一击必杀", "己方僵尸攻击直接秒杀敌方植物");
                        AddUniqueToggle(recToggles, seenT, "zombieSpeed", "僵尸狂暴加速", "己方僵尸移动与啃咬 3 倍速");
                        if (HasTrait(traits, "feat_sun"))
                        {
                            AddUniqueToggle(recToggles, seenT, "autoCollectSun", "自动收集脑光", "自动收取场上掉落的脑光与阳光");
                        }

                        // Zombie-side actions (strictly on demand, up to 6)
                        if (HasTrait(traits, "feat_conveyor"))
                        {
                            AddUniqueAction(recActions, seenA, "conveyor_spawn", "传送带立即发牌", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("conveyor_spawn"), true));
                        }
                        if (HasTrait(traits, "feat_vase"))
                        {
                            AddUniqueAction(recActions, seenA, "break_all_vases", "一键砸开全部罐子", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("break_all_vases"), true));
                        }
                        if (HasTrait(traits, "has_obstacles"))
                        {
                            AddUniqueAction(recActions, seenA, "clear_obstacles", "清理场地障碍", ButtonTone.Neutral, () => RequestAsync(() => BridgeClient.RunAction("clear_obstacles"), true));
                        }
                        AddUniqueAction(recActions, seenA, "kill_plants", "清空敌方植物", ButtonTone.Danger, () => RequestAsync(() => BridgeClient.RunAction("kill_plants"), true));
                        if (HasTrait(traits, "feat_mower"))
                        {
                            AddUniqueAction(recActions, seenA, "remove_mowers", "移除敌方小推车", ButtonTone.Neutral, () => RequestAsync(() => BridgeClient.RunAction("remove_mowers"), true));
                        }
                        if (HasTrait(traits, "feat_sun"))
                        {
                            AddUniqueAction(recActions, seenA, "add_brain_sun", "+500 脑光", ButtonTone.Neutral, () => AddDeltaSun(500));
                        }
                        AddUniqueAction(recActions, seenA, "instant_win", "直接本关胜利", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("instant_win"), true));
                    }
                    else
                    {
                        if (HasTrait(traits, "feat_brain"))
                        {
                            AddUniqueToggle(recToggles, seenT, "brainInvincible", "大脑无敌", "保护大脑免受伤害");
                        }
                        if (HasTrait(traits, "feat_sun"))
                        {
                            AddUniqueToggle(recToggles, seenT, "sunMax", "无限阳光", "种植 0 消耗，阳光不足也能种");
                        }
                        if (HasTrait(traits, "feat_seedbank"))
                        {
                            AddUniqueToggle(recToggles, seenT, "noCooldown", "卡牌无冷却", "种植后立即可再次放置");
                        }
                        if (HasTrait(traits, "feat_wave") || HasTrait(traits, "has_plants") || HasTrait(traits, "feat_conveyor") || HasTrait(traits, "feat_vase") || HasTrait(traits, "feat_gemmatch") || HasTrait(traits, "feat_lookstar"))
                        {
                            AddUniqueToggle(recToggles, seenT, "plantInvincible", "植物无敌", "免疫啃咬与碾压（不影响自爆）");
                            AddUniqueToggle(recToggles, seenT, "unlimitedFire", "无限火力", "全植物 6 倍攻速与射击频率");
                        }
                        if (HasTrait(traits, "feat_wave") || HasTrait(traits, "has_zombies") || HasTrait(traits, "feat_vase") || HasTrait(traits, "feat_hammer"))
                        {
                            AddUniqueToggle(recToggles, seenT, "oneHitKill", "僵尸一击必杀", "任意攻击直接秒杀僵尸及护甲");
                        }
                        if (HasTrait(traits, "feat_sun") || HasTrait(traits, "feat_survival"))
                        {
                            AddUniqueToggle(recToggles, seenT, "autoCollectSun", "自动收集阳光", "自动收取场上全部阳光");
                        }
                        if (HasTrait(traits, "map_day") && HasTrait(traits, "feat_seedbank"))
                        {
                            AddUniqueToggle(recToggles, seenT, "noSleep", "植物不睡觉", "白天自动唤醒夜行蘑菇");
                        }

                        // Plant-side actions (strictly on demand, up to 6)
                        if (HasTrait(traits, "feat_vase"))
                        {
                            AddUniqueAction(recActions, seenA, "break_all_vases", "一键砸开全部罐子", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("break_all_vases"), true));
                        }
                        if (HasTrait(traits, "feat_conveyor"))
                        {
                            AddUniqueAction(recActions, seenA, "conveyor_spawn", "传送带立即发牌", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("conveyor_spawn"), true));
                        }
                        if (HasTrait(traits, "feat_rain"))
                        {
                            AddUniqueAction(recActions, seenA, "rain_spawn", "立即掉落卡牌", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("rain_spawn"), true));
                        }
                        if (HasTrait(traits, "has_obstacles"))
                        {
                            AddUniqueAction(recActions, seenA, "clear_obstacles", "清理场地障碍", ButtonTone.Neutral, () => RequestAsync(() => BridgeClient.RunAction("clear_obstacles"), true));
                        }
                        if (HasTrait(traits, "feat_sun"))
                        {
                            AddUniqueAction(recActions, seenA, "add_sun", "+500 阳光", ButtonTone.Neutral, () => AddDeltaSun(500));
                            AddUniqueAction(recActions, seenA, "collect_all", "一键收集掉落", ButtonTone.Neutral, () => RequestAsync(() => BridgeClient.RunAction("collect_all"), true));
                        }
                        if (HasTrait(traits, "feat_wave") || HasTrait(traits, "has_zombies") || HasTrait(traits, "feat_vase") || HasTrait(traits, "feat_hammer"))
                        {
                            AddUniqueAction(recActions, seenA, "kill_zombies", "秒杀全屏僵尸", ButtonTone.Danger, () => RequestAsync(() => BridgeClient.RunAction("kill_zombies"), true));
                        }
                        if (HasTrait(traits, "feat_mower"))
                        {
                            AddUniqueAction(recActions, seenA, "restore_mowers", "恢复所有小推车", ButtonTone.Neutral, () => RequestAsync(() => BridgeClient.RunAction("restore_mowers"), true));
                        }
                        if (HasTrait(traits, "feat_brain"))
                        {
                            AddUniqueAction(recActions, seenA, "reset_brains", "重置所有大脑", ButtonTone.Neutral, () => RequestAsync(() => BridgeClient.RunAction("reset_brains"), true));
                        }
                        AddUniqueAction(recActions, seenA, "instant_win", "直接本关胜利", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("instant_win"), true));
                    }
                }
            }
            else
            {
                // Non-battle UI scenes: strictly show ONLY what is useful here (no filler!)
                if (HasTrait(traits, "scene_almanac"))
                {
                    AddUniqueToggle(recToggles, seenT, "openAllCustom", "解锁全部图鉴与装扮", "即时刷新植物、僵尸与装扮图鉴");
                }
                else if (HasTrait(traits, "scene_shop"))
                {
                    AddUniqueToggle(recToggles, seenT, "coinMax", "无限金币", "商店购买无上限");
                    AddUniqueAction(recActions, seenA, "add_coin", "+10 万金币", ButtonTone.Neutral, () => AddDeltaCoin(100000));
                    AddUniqueAction(recActions, seenA, "add_crystal", "+1000 钻石", ButtonTone.Neutral, () => AddDeltaCrystal(1000));
                }
                else if (HasTrait(traits, "scene_zengarden"))
                {
                    AddUniqueToggle(recToggles, seenT, "coinMax", "无限金币", "花园购买与培养无上限");
                    AddUniqueToggle(recToggles, seenT, "autoCollectCoin", "自动收集金币", "自动收取掉落金币与银币");
                    AddUniqueAction(recActions, seenA, "add_coin", "+10 万金币", ButtonTone.Neutral, () => AddDeltaCoin(100000));
                    AddUniqueAction(recActions, seenA, "add_crystal", "+1000 钻石", ButtonTone.Neutral, () => AddDeltaCrystal(1000));
                }
                else if (HasTrait(traits, "scene_levelchoose"))
                {
                    AddUniqueToggle(recToggles, seenT, "openAllLevel", "解锁全部关卡", "所有章节与模式直接可进（重进选关生效）");
                    AddUniqueToggle(recToggles, seenT, "packetOpenAll", "全植物与道具解锁", "解锁全部卡牌、铲子与推车");
                    AddUniqueToggle(recToggles, seenT, "packetSelect", "自由选卡", "解除关卡选卡限制");
                    AddUniqueToggle(recToggles, seenT, "openGlove", "开启植物手套", "进关后自由移动已种植植物");
                    AddUniqueAction(recActions, seenA, "unlock_glove", "永久解锁手套", ButtonTone.SoftAccent, () => RequestAsync(() => BridgeClient.RunAction("unlock_glove_save"), true));
                }
                else if (HasTrait(traits, "scene_editor"))
                {
                    AddUniqueToggle(recToggles, seenT, "packetOpenAll", "全植物与道具解锁", "自制关测试可用全部植物与道具");
                    AddUniqueToggle(recToggles, seenT, "openAllCustom", "解锁全部图鉴与装扮", "解锁全部装扮与图鉴");
                    AddUniqueToggle(recToggles, seenT, "debugPanel", "官方调试面板", "开启游戏内置调试面板");
                }
                else
                {
                    AddUniqueToggle(recToggles, seenT, "openAllLevel", "解锁全部关卡", "所有章节与模式直接可进");
                    AddUniqueToggle(recToggles, seenT, "openAllCustom", "解锁全部图鉴与装扮", "解锁植物、僵尸、道具图鉴与装扮");
                    AddUniqueToggle(recToggles, seenT, "openGlove", "开启植物手套", "进关后自由移动已种植植物");
                    AddUniqueAction(recActions, seenA, "add_coin", "+10 万金币", ButtonTone.Neutral, () => AddDeltaCoin(100000));
                    AddUniqueAction(recActions, seenA, "add_crystal", "+1000 钻石", ButtonTone.Neutral, () => AddDeltaCrystal(1000));
                }
            }

            bool modReady = false;
            if (!connected)
            {
                var ms = ModInstaller.GetState();
                modReady = ms.FileInstalled && ms.Enabled;
            }
            bool smartZombieMode = connected && st.InBattle && (HasTrait(traits, "side_zombie") || HasTrait(traits, "feat_izm") || HasTrait(traits, "feat_izm2"));

            // Only rebuild Smart page controls when mode or matched items actually change (zero flicker / zero jump)
            var sigBuilder = new System.Text.StringBuilder(256);
            sigBuilder.Append(connected ? (smartZombieMode ? "ON_Z|" : "ON_P|") : (modReady ? "OFF_READY|" : "OFF_NEED|"));
            for (int i = 0; i < recToggles.Count; i++) sigBuilder.Append(recToggles[i].Key).Append(':').Append(recToggles[i].Title).Append('|');
            sigBuilder.Append('#');
            for (int i = 0; i < recActions.Count; i++) sigBuilder.Append(recActions[i].Id).Append('|');
            string sig = sigBuilder.ToString();

            if (sig != _lastSmartSignature)
            {
                _lastSmartSignature = sig;

                _cardSmartToggles.SuspendLayout();
                _cardSmartToggles.Controls.Clear();
                _smartToggleRows.Clear();

                if (!connected)
                {
                    _cardSmartToggles.HeaderText = "快速开始";
                    _cardSmartToggles.HeaderBadge = modReady ? "模组已就绪" : "首次使用";

                    var lblHero = new Label
                    {
                        Text = modReady ? "游戏未运行" : "尚未安装桥接模组",
                        Font = Fonts.Title,
                        ForeColor = Palette.TextPrimary,
                        BackColor = Color.Transparent,
                        TextAlign = ContentAlignment.MiddleCenter,
                        Bounds = R(64, 92, 500, 26)
                    };
                    var lblSub = new Label
                    {
                        Text = modReady
                            ? "桥接模组已安装并启用，点击下方直接启动游戏"
                            : "点击下方自动安装并启用桥接模组，默认以 OpenGL 渲染启动",
                        Font = Fonts.Caption,
                        ForeColor = Palette.TextSecondary,
                        BackColor = Color.Transparent,
                        TextAlign = ContentAlignment.MiddleCenter,
                        Bounds = R(64, 122, 500, 20)
                    };
                    var btnOneClick = new FlatButton
                    {
                        Text = modReady ? "开启游戏" : "一键安装并启动",
                        Tone = ButtonTone.Primary,
                        Font = Fonts.BodyBold,
                        Bounds = R(204, 158, 220, 40)
                    };
                    btnOneClick.Click += (s, e) => DoLaunchGame();

                    _cardSmartToggles.Controls.Add(lblHero);
                    _cardSmartToggles.Controls.Add(lblSub);
                    _cardSmartToggles.Controls.Add(btnOneClick);
                }
                else
                {
                    _cardSmartToggles.HeaderText = smartZombieMode ? "智能场景 · 僵尸阵营" : "当前适用功能";
                    _cardSmartToggles.HeaderBadge = smartZombieMode
                        ? (recToggles.Count > 0 ? ("僵尸阵营 · " + recToggles.Count + " 项匹配") : "僵尸阵营")
                        : (recToggles.Count > 0 ? (recToggles.Count + " 项匹配") : "");

                    for (int i = 0; i < recToggles.Count; i++)
                    {
                        var spec = recToggles[i];
                        int col = i % 2;
                        int rowIdx = i / 2;
                        int x = col == 0 ? 16 : 320;
                        int y = 44 + rowIdx * 58;
                        var row = new StaticToggleRow
                        {
                            ToggleKey = spec.Key,
                            Title = spec.Title,
                            Subtitle = spec.Subtitle,
                            Bounds = R(x, y, 292, 52)
                        };
                        string capturedKey = spec.Key;
                        row.Toggled += (ctrl, val) =>
                        {
                            if (_syncingUi) return;
                            RequestAsync(() => BridgeClient.SetToggle(capturedKey, val), true);
                        };
                        _smartToggleRows.Add(row);
                        _cardSmartToggles.Controls.Add(row);
                    }
                }

                _cardSmartToggles.ResumeLayout(true);
                _cardSmartToggles.Invalidate();

                _cardSmartActions.SuspendLayout();
                _cardSmartActions.Controls.Clear();
                _cardSmartActions.HeaderBadge = recActions.Count > 0 ? (recActions.Count + " 项") : "";
                for (int i = 0; i < recActions.Count; i++)
                {
                    var act = recActions[i];
                    int col = i % 3;
                    int rowIdx = i / 3;
                    var btn = new FlatButton
                    {
                        Text = act.Text,
                        Tone = act.Tone,
                        Bounds = R(16 + col * 203, 44 + rowIdx * 40, 190, 32)
                    };
                    Action h = act.Handler;
                    btn.Click += (s, e) => h();
                    _cardSmartActions.Controls.Add(btn);
                }
                _cardSmartActions.ResumeLayout(true);
                _cardSmartActions.Invalidate();
            }

            // Always sync checked states for smart toggles
            if (connected && st.Toggles != null)
            {
                for (int i = 0; i < _smartToggleRows.Count; i++)
                {
                    var row = _smartToggleRows[i];
                    bool val;
                    if (st.Toggles.TryGetValue(row.ToggleKey, out val))
                    {
                        row.Checked = val;
                    }
                }
            }
        }

        // ==================== PAGE 1: 资源与卡牌 ====================
        private Panel BuildPageResources()
        {
            var page = new Panel { BackColor = Palette.BgWindow };

            var cardNum = new CardPanel
            {
                HeaderText = "数值修改",
                Bounds = R(16, 12, 628, 148)
            };
            page.Controls.Add(cardNum);

            _txtSun = AddResourceRow(cardNum, 42, "阳光数量", "9990",
                "+500", () => AddDeltaSun(500),
                "9990", () => { _txtSun.InputText = "9990"; ApplySun(); },
                ApplySun);

            _txtCoin = AddResourceRow(cardNum, 78, "金币数量", "999999",
                "+10万", () => AddDeltaCoin(100000),
                "9999万", () => { _txtCoin.InputText = "99999999"; ApplyCoin(); },
                ApplyCoin);

            _txtCrystal = AddResourceRow(cardNum, 114, "钻石数量", "9999",
                "+1000", () => AddDeltaCrystal(1000),
                "99999", () => { _txtCrystal.InputText = "99999"; ApplyCrystal(); },
                ApplyCrystal);

            var cardToggles = new CardPanel
            {
                HeaderText = "经济与卡牌",
                Bounds = R(16, 170, 628, 258)
            };
            page.Controls.Add(cardToggles);

            AddToggle(cardToggles, "sunMax", "无限阳光", "种植 0 消耗，阳光不足也能种", 16, 42, 48);
            AddToggle(cardToggles, "coinMax", "无限金币", "锁定金币为最大值", 320, 42, 48);
            AddToggle(cardToggles, "noCooldown", "卡牌无冷却", "种植后立即可再次放置", 16, 96, 48);
            AddToggle(cardToggles, "expandSlots", "扩展卡槽上限", "卡槽扩至 14 格（选卡阶段生效）", 320, 96, 48);
            AddToggle(cardToggles, "packetOpenAll", "全植物与道具解锁", "解锁全部卡牌、铲子与推车", 16, 150, 48);
            AddToggle(cardToggles, "packetSelect", "自由选卡", "解除关卡选卡限制", 320, 150, 48);
            AddToggle(cardToggles, "freePlace", "无视地形自由种", "水池、屋顶、裸地均可直接种植", 16, 204, 48);
            AddToggle(cardToggles, "noSleep", "植物不睡觉", "白天自动唤醒全部夜行蘑菇", 320, 204, 48);

            return page;
        }

        private FlatTextBox AddResourceRow(
            CardPanel card, int y, string label, string defaultVal,
            string quick1Text, Action quick1,
            string quick2Text, Action quick2,
            Action applyAction)
        {
            card.Controls.Add(new Label
            {
                Text = label,
                Font = Fonts.BodyBold,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(16, y, 76, 30),
                TextAlign = ContentAlignment.MiddleLeft
            });

            var box = CreateFlatBox(defaultVal, 96, y, 174, 30);
            box.Inner.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    applyAction();
                }
            };
            card.Controls.Add(box);

            var b1 = new FlatButton { Text = quick1Text, Tone = ButtonTone.Neutral, Bounds = R(282, y, 88, 30) };
            b1.Click += (s, e) => quick1();
            card.Controls.Add(b1);

            var b2 = new FlatButton { Text = quick2Text, Tone = ButtonTone.Neutral, Bounds = R(378, y, 96, 30) };
            b2.Click += (s, e) => quick2();
            card.Controls.Add(b2);

            var bApply = new FlatButton { Text = "应用", Tone = ButtonTone.SoftAccent, Bounds = R(486, y, 126, 30) };
            bApply.Click += (s, e) => applyAction();
            card.Controls.Add(bApply);

            return box;
        }

        private void ApplySun()
        {
            long v;
            if (!long.TryParse(_txtSun.InputText.Trim(), out v) || v < 0) { SetFooter("请输入有效的非负整数阳光值"); return; }
            RequestAsync(() => BridgeClient.SetSun(v), true);
        }

        private void AddDeltaSun(long delta)
        {
            long cur = _lastStatus.Sun >= 0 ? _lastStatus.Sun : 0;
            long next = cur + delta;
            _txtSun.InputText = next.ToString(CultureInfo.InvariantCulture);
            RequestAsync(() => BridgeClient.SetSun(next), true);
        }

        private void ApplyCoin()
        {
            long v;
            if (!long.TryParse(_txtCoin.InputText.Trim(), out v) || v < 0) { SetFooter("请输入有效的非负整数金币值"); return; }
            RequestAsync(() => BridgeClient.SetCoin(v), true);
        }

        private void AddDeltaCoin(long delta)
        {
            long cur = _lastStatus.Coin >= 0 ? _lastStatus.Coin : 0;
            long next = cur + delta;
            _txtCoin.InputText = next.ToString(CultureInfo.InvariantCulture);
            RequestAsync(() => BridgeClient.SetCoin(next), true);
        }

        private void ApplyCrystal()
        {
            int v;
            if (!int.TryParse(_txtCrystal.InputText.Trim(), out v) || v < 0) { SetFooter("请输入有效的非负整数钻石值"); return; }
            RequestAsync(() => BridgeClient.SetCrystal(v), true);
        }

        private void AddDeltaCrystal(int delta)
        {
            int cur = _lastStatus.Crystal >= 0 ? _lastStatus.Crystal : 0;
            int next = cur + delta;
            _txtCrystal.InputText = next.ToString(CultureInfo.InvariantCulture);
            RequestAsync(() => BridgeClient.SetCrystal(next), true);
        }

        // ==================== PAGE 2: 战斗辅助 ====================
        private Panel BuildPageCombat()
        {
            var page = new Panel { BackColor = Palette.BgWindow };

            var cardSurvival = new CardPanel
            {
                HeaderText = "生存与火力",
                Bounds = R(16, 12, 628, 258)
            };
            page.Controls.Add(cardSurvival);

            AddToggle(cardSurvival, "plantInvincible", "植物无敌", "免疫啃咬与碾压（不影响自爆）", 16, 42, 48);
            AddToggle(cardSurvival, "unlimitedFire", "无限火力", "全植物 6 倍攻速与射击频率", 320, 42, 48);
            AddToggle(cardSurvival, "oneHitKill", "僵尸一击必杀", "任意攻击直接秒杀僵尸及护甲", 16, 96, 48);
            AddToggle(cardSurvival, "noLose", "战斗不失败", "僵尸进屋或特殊条件均不判负", 320, 96, 48);
            AddToggle(cardSurvival, "zombieInvincible", "僵尸无敌", "我是僵尸模式己方僵尸与靶子免伤", 16, 150, 48);
            AddToggle(cardSurvival, "oneHitKillPlant", "植物一击必杀", "我是僵尸模式直接秒杀敌方植物", 320, 150, 48);
            AddToggle(cardSurvival, "zombieSpeed", "僵尸狂暴加速", "我是僵尸模式己方僵尸 3 倍速", 16, 204, 48);
            AddToggle(cardSurvival, "brainInvincible", "大脑无敌", "保护大脑免受伤害", 320, 204, 48);

            var cardAssist = new CardPanel
            {
                HeaderText = "收集与战局",
                Bounds = R(16, 280, 628, 148)
            };
            page.Controls.Add(cardAssist);

            AddToggle(cardAssist, "autoCollectSun", "自动收集阳光", "自动收取场上全部阳光与脑光", 16, 42, 48);
            AddToggle(cardAssist, "autoCollectCoin", "自动收集金币", "自动收取场上金币与银币", 320, 42, 48);

            var btnCollect = new FlatButton { Text = "一键收集掉落", Tone = ButtonTone.Neutral, Bounds = R(16, 102, 143, 32) };
            btnCollect.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("collect_all"), true);
            cardAssist.Controls.Add(btnCollect);

            var btnKill = new FlatButton { Text = "秒杀全屏僵尸", Tone = ButtonTone.Danger, Bounds = R(167, 102, 143, 32) };
            btnKill.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("kill_zombies"), true);
            cardAssist.Controls.Add(btnKill);

            var btnKillPlants = new FlatButton { Text = "清空敌方植物", Tone = ButtonTone.Danger, Bounds = R(318, 102, 143, 32) };
            btnKillPlants.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("kill_plants"), true);
            cardAssist.Controls.Add(btnKillPlants);

            var btnWin = new FlatButton { Text = "直接本关胜利", Tone = ButtonTone.SoftAccent, Bounds = R(469, 102, 143, 32) };
            btnWin.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("instant_win"), true);
            cardAssist.Controls.Add(btnWin);

            return page;
        }

        // ==================== PAGE 3: 波次与倍速 ====================
        private Panel BuildPageWaveSpeed()
        {
            var page = new Panel { BackColor = Palette.BgWindow };

            _cardAccelSpeed = new CardPanel
            {
                HeaderText = "内置「加速」按钮倍率",
                HeaderBadge = "原版默认 1.5x",
                Bounds = R(16, 12, 628, 118)
            };
            page.Controls.Add(_cardAccelSpeed);

            _accelSlider = new FlatSlider
            {
                Minimum = 1.0,
                Maximum = 8.0,
                Step = 0.1,
                Value = 1.5,
                Bounds = R(16, 43, 502, 26)
            };
            _accelSlider.MouseDown += (s, e) => { _draggingAccelSlider = true; };
            _accelSlider.MouseUp += (s, e) => { _draggingAccelSlider = false; };
            _accelSlider.ValueChanged += v =>
            {
                _lblAccelValue.Text = v.ToString("F1", CultureInfo.InvariantCulture) + "x";
                HighlightAccelPreset(v);
            };
            _accelSlider.ValueCommitted += v =>
            {
                _draggingAccelSlider = false;
                SaveSettings();
                if (_lastStatus != null && _lastStatus.Connected)
                {
                    RequestAsync(() => BridgeClient.SetAccelSpeed(v), true);
                }
                else
                {
                    SetFooter("已记住默认加速倍率 " + v.ToString("F1", CultureInfo.InvariantCulture) + "x，连接游戏后自动生效");
                }
            };
            _cardAccelSpeed.Controls.Add(_accelSlider);

            _lblAccelValue = new Label
            {
                Text = "1.5x",
                Font = Fonts.MetricVal,
                ForeColor = Palette.AccentText,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleRight,
                Bounds = R(526, 41, 86, 28)
            };
            _cardAccelSpeed.Controls.Add(_lblAccelValue);

            double[] accelPresets = { 1.5, 2.0, 2.5, 3.0, 4.0, 5.0, 8.0 };
            for (int i = 0; i < accelPresets.Length; i++)
            {
                double spd = accelPresets[i];
                var btn = new FlatButton
                {
                    Text = spd.ToString("0.#", CultureInfo.InvariantCulture) + "x",
                    Tone = ButtonTone.Neutral,
                    Tag = spd,
                    Bounds = R(16 + i * 86, 76, 78, 28)
                };
                btn.Click += (s, e) =>
                {
                    _accelSlider.Value = spd;
                    _lblAccelValue.Text = spd.ToString("F1", CultureInfo.InvariantCulture) + "x";
                    HighlightAccelPreset(spd);
                    SaveSettings();
                    if (_lastStatus != null && _lastStatus.Connected)
                    {
                        RequestAsync(() => BridgeClient.SetAccelSpeed(spd), true);
                    }
                    else
                    {
                        SetFooter("已记住默认加速倍率 " + spd.ToString("F1", CultureInfo.InvariantCulture) + "x，连接游戏后自动生效");
                    }
                };
                _accelPresetBtns.Add(btn);
                _cardAccelSpeed.Controls.Add(btn);
            }
            HighlightAccelPreset(1.5);

            var cardWave = new CardPanel
            {
                HeaderText = "波次与无尽轮数",
                Bounds = R(16, 140, 628, 186)
            };
            page.Controls.Add(cardWave);

            AddToggle(cardWave, "wavePaused", "暂停波次计时", "冻结波次倒计时，不再推进", 16, 42, 48);
            AddToggle(cardWave, "noZombieSpawn", "禁止生成僵尸", "阻止后续波次刷出新僵尸", 320, 42, 48);

            cardWave.Controls.Add(new Label
            {
                Text = "目标波次",
                Font = Fonts.BodyBold,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(16, 100, 68, 30),
                TextAlign = ContentAlignment.MiddleLeft
            });

            _txtTargetWave = CreateFlatBox("10", 88, 100, 82, 30);
            cardWave.Controls.Add(_txtTargetWave);

            var btnJumpWave = new FlatButton { Text = "跳至该波", Tone = ButtonTone.SoftAccent, Bounds = R(180, 100, 110, 30) };
            btnJumpWave.Click += (s, e) =>
            {
                int w;
                if (!int.TryParse(_txtTargetWave.InputText.Trim(), out w) || w < 1) { SetFooter("请输入大于 0 的波次数"); return; }
                RequestAsync(() => BridgeClient.RunAction("skip_to_wave", w), true);
            };
            cardWave.Controls.Add(btnJumpWave);

            var btnSkipWait = new FlatButton { Text = "跳过波次等待", Tone = ButtonTone.Neutral, Bounds = R(304, 100, 148, 30) };
            btnSkipWait.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("skip_wave_wait"), true);
            cardWave.Controls.Add(btnSkipWait);

            var btnFinalWave = new FlatButton { Text = "直跳最终波", Tone = ButtonTone.Neutral, Bounds = R(464, 100, 148, 30) };
            btnFinalWave.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("skip_final_wave"), true);
            cardWave.Controls.Add(btnFinalWave);

            cardWave.Controls.Add(new Label
            {
                Text = "无尽轮数",
                Font = Fonts.BodyBold,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(16, 142, 68, 30),
                TextAlign = ContentAlignment.MiddleLeft
            });

            _txtTargetRound = CreateFlatBox("20", 88, 142, 82, 30);
            cardWave.Controls.Add(_txtTargetRound);

            var btnJumpRound = new FlatButton { Text = "跳至该轮", Tone = ButtonTone.SoftAccent, Bounds = R(180, 142, 110, 30) };
            btnJumpRound.Click += (s, e) =>
            {
                int r;
                if (!int.TryParse(_txtTargetRound.InputText.Trim(), out r) || r < 1) { SetFooter("请输入大于 0 的目标轮数"); return; }
                RequestAsync(() => BridgeClient.RunAction("set_survival_round", r), true);
            };
            cardWave.Controls.Add(btnJumpRound);

            _lblSurvivalInfo = new Label
            {
                Text = "进入无尽 / 生存模式后可直接跳轮",
                Font = Fonts.Caption,
                ForeColor = Palette.TextMuted,
                BackColor = Color.Transparent,
                Bounds = R(304, 142, 308, 30),
                TextAlign = ContentAlignment.MiddleLeft
            };
            cardWave.Controls.Add(_lblSurvivalInfo);

            var cardField = new CardPanel
            {
                HeaderText = "场地与障碍",
                Bounds = R(16, 336, 628, 92)
            };
            page.Controls.Add(cardField);

            var btnClearObs = new FlatButton { Text = "清理障碍物", Tone = ButtonTone.SoftAccent, Bounds = R(16, 46, 143, 32) };
            btnClearObs.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("clear_obstacles"), true);
            cardField.Controls.Add(btnClearObs);

            var btnRestoreMower = new FlatButton { Text = "恢复小推车", Tone = ButtonTone.Neutral, Bounds = R(167, 46, 143, 32) };
            btnRestoreMower.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("restore_mowers"), true);
            cardField.Controls.Add(btnRestoreMower);

            var btnRemoveMower = new FlatButton { Text = "移除小推车", Tone = ButtonTone.Danger, Bounds = R(318, 46, 143, 32) };
            btnRemoveMower.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("remove_mowers"), true);
            cardField.Controls.Add(btnRemoveMower);

            var btnResetBrains = new FlatButton { Text = "重置所有大脑", Tone = ButtonTone.Neutral, Bounds = R(469, 46, 143, 32) };
            btnResetBrains.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("reset_brains"), true);
            cardField.Controls.Add(btnResetBrains);

            return page;
        }

        private void HighlightAccelPreset(double current)
        {
            foreach (var b in _accelPresetBtns)
            {
                double val = (double)b.Tag;
                bool active = Math.Abs(val - current) < 0.05;
                if (b.Active != active)
                {
                    b.Active = active;
                    b.Invalidate();
                }
            }
        }

        // ==================== PAGE 4: 进度与解锁 ====================
        private Panel BuildPageUnlocks()
        {
            var page = new Panel { BackColor = Palette.BgWindow };

            var cardTemp = new CardPanel
            {
                HeaderText = "全解锁开关",
                HeaderBadge = "关闭即还原",
                Bounds = R(16, 12, 628, 156)
            };
            page.Controls.Add(cardTemp);

            AddToggle(cardTemp, "openAllLevel", "解锁全部关卡", "所有章节与模式直接可进（重进选关生效）", 16, 42, 48);
            AddToggle(cardTemp, "openAllCustom", "解锁全部图鉴与装扮", "解锁植物、僵尸、道具图鉴与装扮", 320, 42, 48);
            AddToggle(cardTemp, "openGlove", "开启植物手套", "关卡内自由移动已种植植物", 16, 96, 48);
            AddToggle(cardTemp, "debugPanel", "官方调试面板", "开启游戏内置调试面板", 320, 96, 48);

            _cardSaveBackup = new CardPanel
            {
                HeaderText = "存档与备份",
                HeaderBadge = "尚无备份",
                Bounds = R(16, 178, 628, 96)
            };
            page.Controls.Add(_cardSaveBackup);

            var btnBackup = new FlatButton { Text = "一键备份存档", Tone = ButtonTone.SoftAccent, Bounds = R(16, 48, 143, 34) };
            btnBackup.Click += (s, e) => DoBackupSave();
            _cardSaveBackup.Controls.Add(btnBackup);

            var btnRestore = new FlatButton { Text = "恢复最近备份", Tone = ButtonTone.Danger, Bounds = R(167, 48, 143, 34) };
            btnRestore.Click += (s, e) => DoRestoreSave();
            _cardSaveBackup.Controls.Add(btnRestore);

            var btnSaveGlove = new FlatButton { Text = "永久解锁手套", Tone = ButtonTone.Neutral, Bounds = R(318, 48, 143, 34) };
            btnSaveGlove.Click += (s, e) => RequestAsync(() => BridgeClient.RunAction("unlock_glove_save"), true);
            _cardSaveBackup.Controls.Add(btnSaveGlove);

            var btnOpenSave = new FlatButton { Text = "打开存档目录", Tone = ButtonTone.Neutral, Bounds = R(469, 48, 143, 34) };
            btnOpenSave.Click += (s, e) =>
            {
                try { ModInstaller.OpenFolder(ModInstaller.SaveDir); SetFooter("已打开游戏存档目录"); }
                catch (Exception ex) { SetFooter("打开失败：" + ex.Message); }
            };
            _cardSaveBackup.Controls.Add(btnOpenSave);

            var cardHotkeys = new CardPanel
            {
                HeaderText = "全局快捷键",
                HeaderBadge = "自动记忆偏好设置",
                Bounds = R(16, 284, 628, 144)
            };
            page.Controls.Add(cardHotkeys);

            _toggleHotkeys = new StaticToggleRow
            {
                Title = "启用全局快捷键（F1 - F6）",
                Subtitle = "游戏内随时按键触发，自动区分植物与僵尸阵营；关闭后释放热键",
                Checked = _hotkeysEnabled,
                Bounds = R(16, 42, 596, 48)
            };
            _toggleHotkeys.Toggled += (ctrl, val) =>
            {
                if (_syncingUi) return;
                _hotkeysEnabled = val;
                SaveSettings();
                SyncHotkeys(true);
            };
            cardHotkeys.Controls.Add(_toggleHotkeys);

            cardHotkeys.Controls.Add(new Label
            {
                Text = "F1 无限阳光/脑光     ·     F2 卡牌无冷却     ·     F3 己方无敌",
                Font = Fonts.Caption,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(18, 96, 592, 18),
                TextAlign = ContentAlignment.MiddleLeft
            });

            cardHotkeys.Controls.Add(new Label
            {
                Text = "F4 无限火力/狂暴     ·     F5 +500 阳光/脑光     ·     F6 一键清敌",
                Font = Fonts.Caption,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(18, 116, 592, 18),
                TextAlign = ContentAlignment.MiddleLeft
            });

            return page;
        }

        private void RefreshSaveBackupBadge()
        {
            if (_cardSaveBackup == null) return;
            var latest = ModInstaller.GetLatestSaveBackup();
            string badge = latest != null ? ("最近备份 " + latest.ShortTime) : "尚无备份";
            if (_cardSaveBackup.HeaderBadge != badge)
            {
                _cardSaveBackup.HeaderBadge = badge;
                _cardSaveBackup.Invalidate();
            }
        }

        private void DoBackupSave()
        {
            try
            {
                string msg = ModInstaller.CreateSaveBackup();
                RefreshSaveBackupBadge();
                SetFooter(msg);
            }
            catch (Exception ex)
            {
                SetFooter("备份失败：" + ex.Message);
            }
        }

        private void DoRestoreSave()
        {
            var latest = ModInstaller.GetLatestSaveBackup();
            if (latest == null)
            {
                SetFooter("尚无存档备份，请先点击「一键备份存档」");
                return;
            }

            var dr = MessageBox.Show(
                this,
                "确定要恢复到以下时间点的存档备份吗？当前未备份的进度将被覆盖。\n\n备份时间：" + latest.FullTime,
                "确认恢复存档",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (dr != DialogResult.Yes) return;

            try
            {
                string msg = ModInstaller.RestoreLatestSaveBackup();
                SetFooter(msg);
            }
            catch (Exception ex)
            {
                SetFooter("恢复失败：" + ex.Message);
            }
        }

        // ==================== PAGE 5: 模组与连接 ====================
        private Panel BuildPageModSetup()
        {
            var page = new Panel { BackColor = Palette.BgWindow };

            var cardMod = new CardPanel
            {
                HeaderText = "桥接模组",
                Bounds = R(16, 14, 628, 156)
            };
            page.Controls.Add(cardMod);

            _lblModStatus = new Label
            {
                Text = "正在检测模组状态...",
                Font = Fonts.BodyBold,
                ForeColor = Palette.TextPrimary,
                BackColor = Color.Transparent,
                Bounds = R(16, 46, 596, 22),
                TextAlign = ContentAlignment.MiddleLeft
            };
            cardMod.Controls.Add(_lblModStatus);

            _lblModPath = new Label
            {
                Text = ModInstaller.PmodPath,
                Font = Fonts.Caption,
                ForeColor = Palette.TextMuted,
                BackColor = Color.Transparent,
                AutoEllipsis = true,
                Bounds = R(16, 70, 596, 20),
                TextAlign = ContentAlignment.MiddleLeft
            };
            cardMod.Controls.Add(_lblModPath);

            var btnInstall = new FlatButton { Text = "安装并启用", Tone = ButtonTone.Primary, Bounds = R(16, 104, 142, 34) };
            btnInstall.Click += (s, e) => DoInstallMod();
            cardMod.Controls.Add(btnInstall);

            var btnDisable = new FlatButton { Text = "禁用模组", Tone = ButtonTone.Neutral, Bounds = R(170, 104, 126, 34) };
            btnDisable.Click += (s, e) =>
            {
                try
                {
                    SetFooter(ModInstaller.SetEnabled(false));
                    RefreshModInstallView();
                }
                catch (Exception ex) { SetFooter("禁用失败：" + ex.Message); }
            };
            cardMod.Controls.Add(btnDisable);

            var btnUninstall = new FlatButton { Text = "彻底卸载", Tone = ButtonTone.Danger, Bounds = R(308, 104, 126, 34) };
            btnUninstall.Click += (s, e) =>
            {
                try
                {
                    SetFooter(ModInstaller.Uninstall());
                    RefreshModInstallView();
                }
                catch (Exception ex) { SetFooter("卸载失败：" + ex.Message); }
            };
            cardMod.Controls.Add(btnUninstall);

            var btnOpenMods = new FlatButton { Text = "打开 Mods 目录", Tone = ButtonTone.Neutral, Bounds = R(446, 104, 166, 34) };
            btnOpenMods.Click += (s, e) =>
            {
                try { ModInstaller.OpenFolder(ModInstaller.ModsDir); SetFooter("已打开 Mods 目录"); }
                catch (Exception ex) { SetFooter("打开失败：" + ex.Message); }
            };
            cardMod.Controls.Add(btnOpenMods);

            var cardLaunch = new CardPanel
            {
                HeaderText = "启动与渲染",
                Bounds = R(16, 184, 628, 192)
            };
            page.Controls.Add(cardLaunch);

            cardLaunch.Controls.Add(new Label
            {
                Text = "游戏程序",
                Font = Fonts.BodyBold,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(16, 48, 68, 30),
                TextAlign = ContentAlignment.MiddleLeft
            });

            _txtGameExe = CreateFlatBox(ModInstaller.DetectGameExe(), 88, 48, 430, 30);
            _txtGameExe.Inner.Leave += (s, e) => SaveSettings();
            cardLaunch.Controls.Add(_txtGameExe);

            var btnBrowse = new FlatButton { Text = "浏览...", Tone = ButtonTone.Neutral, Bounds = R(528, 48, 84, 30) };
            btnBrowse.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "游戏可执行文件 (*.exe)|*.exe" })
                {
                    if (File.Exists(_txtGameExe.InputText))
                    {
                        dlg.InitialDirectory = Path.GetDirectoryName(_txtGameExe.InputText);
                    }
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtGameExe.InputText = dlg.FileName;
                        SaveSettings();
                    }
                }
            };
            cardLaunch.Controls.Add(btnBrowse);

            cardLaunch.Controls.Add(new Label
            {
                Text = "图形接口",
                Font = Fonts.BodyBold,
                ForeColor = Palette.TextSecondary,
                BackColor = Color.Transparent,
                Bounds = R(16, 94, 68, 30),
                TextAlign = ContentAlignment.MiddleLeft
            });

            _segRenderer = new SegmentedControl
            {
                Items = new[] { "默认", "Vulkan", "DX12", "OpenGL", "Angle" },
                SelectedIndex = 3,
                Bounds = R(88, 94, 524, 30)
            };
            _segRenderer.SelectedIndexChanged += idx => SaveSettings();
            cardLaunch.Controls.Add(_segRenderer);

            _btnSetupLaunch = new FlatButton { Text = "开启游戏", Tone = ButtonTone.Primary, Bounds = R(88, 140, 156, 34) };
            _btnSetupLaunch.Click += (s, e) => DoLaunchGame();
            cardLaunch.Controls.Add(_btnSetupLaunch);

            var btnReconnect = new FlatButton { Text = "重新检测连接", Tone = ButtonTone.Neutral, Bounds = R(256, 140, 148, 34) };
            btnReconnect.Click += (s, e) => RequestAsync(BridgeClient.QueryStatus, true);
            cardLaunch.Controls.Add(btnReconnect);

            return page;
        }

        private void AddToggle(CardPanel card, string key, string title, string subtitle, int x, int y, int height = 52)
        {
            var row = new StaticToggleRow
            {
                ToggleKey = key,
                Title = title,
                Subtitle = subtitle,
                Bounds = R(x, y, 292, height)
            };
            row.Toggled += (ctrl, val) =>
            {
                if (_syncingUi) return;
                RequestAsync(() => BridgeClient.SetToggle(key, val), true);
            };
            _toggleControls[key] = row;
            card.Controls.Add(row);
        }

        private void DoInstallMod()
        {
            try
            {
                string msg = ModInstaller.InstallAndEnable();
                SetFooter(msg);
                RefreshModInstallView();
            }
            catch (Exception ex)
            {
                SetFooter("安装失败：" + ex.Message);
            }
        }

        private bool PromptSelectGameExe()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "请选择《植物大战僵尸杂交版》游戏主程序 (.exe)",
                Filter = "游戏可执行文件 (*.exe)|*.exe"
            })
            {
                string current = _txtGameExe != null ? _txtGameExe.InputText.Trim() : "";
                if (!string.IsNullOrEmpty(current) && File.Exists(current))
                {
                    dlg.InitialDirectory = Path.GetDirectoryName(current);
                }
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    if (_txtGameExe != null) _txtGameExe.InputText = dlg.FileName;
                    SaveSettings();
                    SetFooter("已指定游戏程序路径：" + Path.GetFileName(dlg.FileName));
                    return true;
                }
            }
            return false;
        }

        private void DoLaunchGame()
        {
            try
            {
                string exePath = _txtGameExe != null ? _txtGameExe.InputText.Trim() : "";
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
                {
                    SetFooter("同目录未找到游戏程序，请手动指定游戏主程序");
                    if (!PromptSelectGameExe())
                    {
                        SetFooter("已取消启动：未指定游戏主程序路径");
                        return;
                    }
                    exePath = _txtGameExe != null ? _txtGameExe.InputText.Trim() : "";
                }

                var st = ModInstaller.GetState();
                if (!st.FileInstalled || !st.Enabled)
                {
                    ModInstaller.InstallAndEnable();
                    RefreshModInstallView();
                }

                string driver = "";
                if (_segRenderer != null)
                {
                    switch (_segRenderer.SelectedIndex)
                    {
                        case 1: driver = "vulkan"; break;
                        case 2: driver = "d3d12"; break;
                        case 3: driver = "opengl3"; break;
                        case 4: driver = "opengl3_angle"; break;
                    }
                }
                ModInstaller.LaunchGame(exePath, driver);
                SaveSettings();
                SetFooter("已启动游戏，等待连接...");
            }
            catch (Exception ex)
            {
                SetFooter("启动失败：" + ex.Message);
            }
        }

        private void RefreshModInstallView()
        {
            var st = ModInstaller.GetState();
            bool ready = st.FileInstalled && st.Enabled;
            if (_lblModStatus != null)
            {
                if (ready)
                {
                    _lblModStatus.Text = "● 已安装并启用";
                    _lblModStatus.ForeColor = Palette.AccentText;
                }
                else if (st.FileInstalled)
                {
                    _lblModStatus.Text = "● 已安装（当前已禁用）";
                    _lblModStatus.ForeColor = Palette.Gold;
                }
                else
                {
                    _lblModStatus.Text = "● 未安装桥接模组";
                    _lblModStatus.ForeColor = Palette.TextSecondary;
                }
            }

            if (_btnSetupLaunch != null)
            {
                string nextText = ready ? "开启游戏" : "一键安装并启动";
                if (_btnSetupLaunch.Text != nextText)
                {
                    _btnSetupLaunch.Text = nextText;
                    _btnSetupLaunch.Invalidate();
                }
            }

            if (_navButtons.Count > 5)
            {
                _navButtons[5].ShowDot = !ready;
                _navButtons[5].Invalidate();
            }

            if (_lastStatus == null || !_lastStatus.Connected)
            {
                RefreshSmartPage(_lastStatus);
            }
        }

        private void RequestAsync(Func<GameStatus> action, bool userInitiated)
        {
            if (!userInitiated && Interlocked.CompareExchange(ref _requestInFlight, 1, 0) != 0)
            {
                return;
            }
            if (userInitiated)
            {
                Interlocked.Exchange(ref _requestInFlight, 1);
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                GameStatus result = null;
                try
                {
                    result = action();
                }
                catch
                {
                    result = new GameStatus { Connected = false };
                }
                finally
                {
                    Interlocked.Exchange(ref _requestInFlight, 0);
                }

                if (!IsDisposed && IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke((Action)(() => ApplyStatusToUi(result, userInitiated)));
                    }
                    catch { }
                }
            });
        }

        private void ApplyCampTheme(bool zombieSide)
        {
            if (_isZombieTheme == zombieSide) return;
            _isZombieTheme = zombieSide;
            Palette.SetZombieTheme(zombieSide);

            if (_metricSun != null)
            {
                _metricSun.AccentColor = zombieSide ? Palette.AccentText : Palette.Gold;
                _metricSun.StripeColor = zombieSide ? Palette.Accent : Palette.Gold;
                _metricSun.Highlighted = zombieSide;
            }
            if (_metricWave != null)
            {
                _metricWave.AccentColor = Palette.AccentText;
                _metricWave.StripeColor = Palette.Accent;
            }
            if (_lblAccelValue != null)
            {
                _lblAccelValue.ForeColor = Palette.AccentText;
            }
            if (_lblModStatus != null && _lblModStatus.Text.IndexOf("已安装并启用", StringComparison.Ordinal) >= 0)
            {
                _lblModStatus.ForeColor = Palette.AccentText;
            }

            Invalidate(true);
            if (zombieSide)
            {
                SetFooter("已识别僵尸阵营 · 界面与 F1-F6 快捷键已自动切换为紫色模式");
            }
            else
            {
                SetFooter(_lastStatus != null && _lastStatus.Connected ? "已切回植物阵营 · 默认主题" : "就绪");
            }
        }

        private void ApplyStatusToUi(GameStatus st, bool userInitiated)
        {
            _lastStatus = st ?? new GameStatus();

            if (!_lastStatus.Connected)
            {
                _wasConnected = false;
                ApplyCampTheme(false);
                _statusBadge.SetState(false, "未连接游戏");
                if (_metricSun.Label != "当前阳光")
                {
                    _metricSun.Label = "当前阳光";
                    _metricSun.Invalidate();
                }
                _metricSun.SetData("--", "等待连接");
                _metricCoin.SetData("--", "钻石 --");
                _metricWave.SetData("--", "");
                _metricUnits.SetData("--", "");
                if (_cardAccelSpeed != null && _cardAccelSpeed.HeaderBadge != "原版默认 1.5x")
                {
                    _cardAccelSpeed.HeaderBadge = "原版默认 1.5x";
                    _cardAccelSpeed.Invalidate();
                }
                _syncingUi = true;
                try { RefreshSmartPage(_lastStatus); }
                finally { _syncingUi = false; }
                if (userInitiated)
                {
                    var ms = ModInstaller.GetState();
                    SetFooter(ms.FileInstalled && ms.Enabled
                        ? "未检测到运行中的游戏，请先启动游戏（可在「模组与连接」页启动）"
                        : "请先安装并启用桥接模组后再启动游戏");
                }
                return;
            }

            bool zombieSide = _lastStatus.InBattle && (HasTrait(_lastStatus.Traits, "side_zombie") || HasTrait(_lastStatus.Traits, "feat_izm") || HasTrait(_lastStatus.Traits, "feat_izm2"));
            ApplyCampTheme(zombieSide);

            string sceneShort = "主菜单";
            if (_lastStatus.InBattle) sceneShort = zombieSide ? "我是僵尸" : "战斗中";
            else if (_lastStatus.SceneKey == "almanac") sceneShort = "图鉴";
            else if (_lastStatus.SceneKey == "shop") sceneShort = "商店";
            else if (_lastStatus.SceneKey == "levelchoose") sceneShort = "选关";
            else if (_lastStatus.SceneKey == "zengarden") sceneShort = "花园";
            else if (_lastStatus.SceneKey == "editor") sceneShort = "编辑器";
            else if (_lastStatus.SceneKey == "sandbox") sceneShort = "沙盒";
            _statusBadge.SetState(true, "已连接 · " + sceneShort);

            string sunLabel = zombieSide ? "当前脑光" : "当前阳光";
            if (_metricSun.Label != sunLabel)
            {
                _metricSun.Label = sunLabel;
                _metricSun.Invalidate();
            }
            _metricSun.SetData(
                _lastStatus.Sun >= 0 ? _lastStatus.Sun.ToString("N0", CultureInfo.InvariantCulture) : "--",
                _lastStatus.InBattle ? (zombieSide ? "僵尸阵营" : "战斗中") : "非战斗");

            _metricCoin.SetData(
                _lastStatus.Coin >= 0 ? _lastStatus.Coin.ToString("N0", CultureInfo.InvariantCulture) : "--",
                _lastStatus.Crystal >= 0 ? ("钻石 " + _lastStatus.Crystal.ToString("N0", CultureInfo.InvariantCulture)) : "钻石 --");

            _metricWave.SetData(
                _lastStatus.TotalWaves > 0 ? (_lastStatus.CurrentWave + " / " + _lastStatus.TotalWaves) : "--",
                _lastStatus.WaveHpTotal > 0 ? ("HP " + _lastStatus.WaveHp + "/" + _lastStatus.WaveHpTotal) : (_lastStatus.TimeScale.ToString("F1", CultureInfo.InvariantCulture) + "x"));

            _metricUnits.SetData(
                _lastStatus.InBattle
                    ? (zombieSide ? (_lastStatus.Zombies + " 僵 · " + _lastStatus.Plants + " 植") : (_lastStatus.Plants + " 植 · " + _lastStatus.Zombies + " 僵"))
                    : "待命中",
                _lastStatus.Fps > 0 ? (_lastStatus.Fps + " FPS") : "");

            if (!_initializedInputsFromGame)
            {
                _initializedInputsFromGame = true;
                if (_lastStatus.Sun >= 0) _txtSun.InputText = _lastStatus.Sun.ToString(CultureInfo.InvariantCulture);
                if (_lastStatus.Coin >= 0) _txtCoin.InputText = _lastStatus.Coin.ToString(CultureInfo.InvariantCulture);
                if (_lastStatus.Crystal >= 0) _txtCrystal.InputText = _lastStatus.Crystal.ToString(CultureInfo.InvariantCulture);
            }

            _syncingUi = true;
            try
            {
                foreach (var kv in _toggleControls)
                {
                    bool v;
                    if (_lastStatus.Toggles.TryGetValue(kv.Key, out v))
                    {
                        kv.Value.Checked = v;
                    }
                }

                if (!_wasConnected)
                {
                    _wasConnected = true;
                    SyncPreferencesToGame();
                }

                if (!_draggingAccelSlider && !_applyingSavedPrefs && _lastStatus.AccelSpeed >= 0.5)
                {
                    _accelSlider.Value = _lastStatus.AccelSpeed;
                    _lblAccelValue.Text = _lastStatus.AccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "x";
                    HighlightAccelPreset(_lastStatus.AccelSpeed);
                }

                if (_cardAccelSpeed != null)
                {
                    string accelBadge = _lastStatus.InBattle
                        ? (_lastStatus.InGameAccelOn ? "游戏内「加速」：已开启" : "游戏内「加速」：未勾选")
                        : "原版默认 1.5x";
                    if (_cardAccelSpeed.HeaderBadge != accelBadge)
                    {
                        _cardAccelSpeed.HeaderBadge = accelBadge;
                        _cardAccelSpeed.Invalidate();
                    }
                }

                bool snp;
                if (!_applyingSavedPrefs && _lastStatus.Toggles.TryGetValue("smartNoPause", out snp) && _btnSmartNoPause != null)
                {
                    _smartNoPauseOn = snp;
                    if (_btnSmartNoPause.Active != snp)
                    {
                        _btnSmartNoPause.Active = snp;
                        _btnSmartNoPause.Invalidate();
                    }
                }

                if (_lblSurvivalInfo != null)
                {
                    _lblSurvivalInfo.Text = _lastStatus.IsSurvival
                        ? ("当前处于无尽/生存 · 第 " + _lastStatus.SurvivalRound + " 轮")
                        : "进入无尽 / 生存模式后可直接跳轮";
                    _lblSurvivalInfo.ForeColor = _lastStatus.IsSurvival ? Palette.AccentText : Palette.TextMuted;
                }

                RefreshSmartPage(_lastStatus);
            }
            finally
            {
                _syncingUi = false;
            }

            if (!string.IsNullOrEmpty(_lastStatus.Message))
            {
                SetFooter(_lastStatus.Message);
            }
            else if (userInitiated)
            {
                SetFooter("已同步游戏状态");
            }
        }

        private void SetFooter(string msg)
        {
            if (_lblFooterMsg != null && !string.IsNullOrEmpty(msg))
            {
                _lblFooterMsg.Text = msg;
            }
        }
    }
}
