using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Godot;

namespace PvzTrainerBridge
{
    public sealed partial class TrainerBridgeEntry
    {
        private CanvasLayer _overlayLayer;
        private Control _overlayRoot;
        private PanelContainer _fabContainer;
        private Label _fabLabel;
        private ColorRect _panelBackdrop;
        private PanelContainer _panelCard;
        private Label _headerTitleLabel;
        private Label _headerSceneLabel;
        private Label _statsLabel;
        private Label _toastLabel;
        private HBoxContainer _tabBar;
        private ScrollContainer _contentScroll;
        private VBoxContainer _contentBox;
        private Godot.Timer _overlayTimer;

        // Inline modal (confirmations & shovel picker)
        private ColorRect _modalBackdrop;
        private PanelContainer _modalCard;
        private Label _modalTitleLabel;
        private Label _modalBodyLabel;
        private VBoxContainer _modalBodyBox;
        private HBoxContainer _modalActionsRow;

        private bool _panelVisible;
        private bool _overlayFrozeGame;
        private bool _modalFrozeGame;
        private int _activeTab;
        private bool _zombieTheme;
        private string _lastToast = "展开面板时已自动冻结战斗，点击下方功能实时生效";
        private string _lastContentSignature = "";

        // Conveyor picker floating bar
        private PanelContainer _conveyorPickerBar;
        private Label _conveyorPickerBarLabel;
        private bool _conveyorPickerBarMobile;

        // FAB touch & mouse drag state
        private bool _fabPointerDown;
        private bool _fabDragging;
        private Vector2 _fabPressPos;
        private Vector2 _fabStartPos;
        private Vector2 _fabTouchDragAccum;
        private ulong _lastFabToggleMsec;
        private ulong _lastTouchEventMsec;
        private int _activeTouchIndex = -1;
        private Vector2 _lastViewportSize = Vector2.Zero;

        // Scroll tap guard
        private bool _isScrolling;
        private ulong _lastScrollEndMsec;

        // Persistent user draft values & UI live refs
        private string _draftSun = "9990";
        private string _draftCoin = "999999";
        private string _draftCrystal = "9999";
        private string _draftWave = "10";
        private string _draftRound = "20";
        private string _draftTreeHeight = "1000";
        private bool _inputsSyncedFromGame;
        private bool _syncingOverlayUi;
        private bool _draggingOverlayAccel;

        private LineEdit _sunEdit;
        private LineEdit _coinEdit;
        private LineEdit _crystalEdit;
        private Button _shovelButton;
        private Label _accelSectionLabel;
        private Label _accelValueLabel;
        private HSlider _accelSlider;
        private readonly List<(double Speed, Button Btn)> _accelPresetButtons = new List<(double, Button)>();
        private Label _survivalInfoLabel;
        private Label _backupInfoLabel;

        private readonly List<Button> _tabButtons = new List<Button>();
        private readonly Dictionary<string, Button> _toggleButtonMap = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);

        private sealed class OverlaySnapshot
        {
            public bool InBattle;
            public string SceneKey = "";
            public string LevelTitle = "游戏主菜单";
            public string LevelSource = "";
            public string ProcessType = "";
            public readonly HashSet<string> Traits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int Fps;
            public long Sun = -1;
            public long Coin = -1;
            public int Crystal = -1;
            public int CurrentWave;
            public int TotalWaves;
            public bool IsSurvival;
            public int SurvivalRound;
            public long WaveHp;
            public long WaveHpTotal;
            public int Plants;
            public int Zombies;
            public double TimeScale = 1.0;
            public double AccelSpeed = 1.5;
            public bool InGameAccelOn;
            public string CurrentShovel = "";
            public readonly List<string> Shovels = new List<string>();
            public readonly Dictionary<string, bool> Toggles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            public bool HasTrait(string key) => Traits.Contains(key);
            public bool GetToggle(string key) => Toggles.TryGetValue(key, out bool v) && v;
            public bool IsZombieCamp => InBattle && (HasTrait("side_zombie") || HasTrait("feat_izm") || HasTrait("feat_izm2"));
        }

        private OverlaySnapshot _snap = new OverlaySnapshot();

        private static string MobilePrefsPath => Path.Combine(OS.GetUserDataDir(), "pvzhe_trainer_mobile_prefs.json");
        private static string MobileBackupDir => Path.Combine(OS.GetUserDataDir(), "TrainerSaveBackups");

        private void InitMobileOverlay()
        {
            if (_stopping) return;
            try
            {
                LoadMobilePreferences();
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree == null || tree.Root == null || !GodotObject.IsInstanceValid(tree.Root))
                {
                    return;
                }
                if (_overlayLayer != null && GodotObject.IsInstanceValid(_overlayLayer))
                {
                    return;
                }

                BuildOverlayTree(tree);
                GD.Print("[PvzTrainerBridge] Mobile in-game floating overlay initialized.");
            }
            catch (Exception ex)
            {
                GD.PushWarning("[PvzTrainerBridge] InitMobileOverlay error: " + ex.Message);
            }
        }

        private void CleanupMobileOverlay()
        {
            try
            {
                ReleaseOverlayFreeze();
                if (_overlayTimer != null && GodotObject.IsInstanceValid(_overlayTimer))
                {
                    _overlayTimer.Stop();
                    _overlayTimer.QueueFree();
                }
                _overlayTimer = null;

                if (_overlayLayer != null && GodotObject.IsInstanceValid(_overlayLayer))
                {
                    _overlayLayer.QueueFree();
                }
                _overlayLayer = null;
                _overlayRoot = null;
                _fabContainer = null;
                _panelBackdrop = null;
                _panelCard = null;
                _modalBackdrop = null;
                _modalCard = null;
                _conveyorPickerBar = null;
                _conveyorPickerBarLabel = null;
                _modalFrozeGame = false;
                _tabButtons.Clear();
                _toggleButtonMap.Clear();
                ClearDynamicTabRefs();
            }
            catch { }
        }

        private void ClearDynamicTabRefs()
        {
            _sunEdit = null;
            _coinEdit = null;
            _crystalEdit = null;
            _shovelButton = null;
            _accelSectionLabel = null;
            _accelValueLabel = null;
            _accelSlider = null;
            _accelPresetButtons.Clear();
            _survivalInfoLabel = null;
            _backupInfoLabel = null;
        }

        private void ApplyOverlayFreeze()
        {
            if (_overlayFrozeGame || _midBattlePickerActive) return;
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree == null) return;
                // Only freeze when game is not already paused by native pause menu
                if (!tree.Paused)
                {
                    tree.Paused = true;
                    _overlayFrozeGame = true;
                }
            }
            catch { }
        }

        private void ReleaseOverlayFreeze()
        {
            if (!_overlayFrozeGame) return;
            _overlayFrozeGame = false;
            if (_midBattlePickerActive) return;
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree != null)
                {
                    tree.Paused = false;
                }
            }
            catch { }
        }

        private void LoadMobilePreferences()
        {
            try
            {
                string path = MobilePrefsPath;
                if (!File.Exists(path)) return;
                string raw = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.TryGetProperty("accelSpeed", out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double spd))
                {
                    if (!double.IsNaN(spd) && !double.IsInfinity(spd))
                    {
                        _customAccelSpeed = Math.Clamp(Math.Round(spd * 10.0) / 10.0, 0.5, 10.0);
                    }
                }
            }
            catch { }
        }

        private void SaveMobilePreferences()
        {
            try
            {
                string path = MobilePrefsPath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                string json = "{\"accelSpeed\":" + _customAccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "}";
                File.WriteAllText(path, json);
            }
            catch { }
        }

        private void BuildOverlayTree(SceneTree tree)
        {
            _overlayLayer = new CanvasLayer
            {
                Name = "PvzTrainerMobileOverlay",
                Layer = 128,
                ProcessMode = Node.ProcessModeEnum.Always
            };

            _overlayRoot = new Control
            {
                Name = "OverlayRoot",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _overlayRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _overlayLayer.AddChild(_overlayRoot);

            // Backdrop (only visible when panel is open)
            _panelBackdrop = new ColorRect
            {
                Name = "Backdrop",
                Color = new Color(0.02f, 0.04f, 0.03f, 0.56f),
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _panelBackdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _panelBackdrop.GuiInput += OnBackdropGuiInput;
            _overlayRoot.AddChild(_panelBackdrop);

            // Main Panel Card
            _panelCard = new PanelContainer
            {
                Name = "MainPanel",
                Visible = false,
                ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _overlayRoot.AddChild(_panelCard);

            var outerVBox = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            outerVBox.AddThemeConstantOverride("separation", 6);
            _panelCard.AddChild(outerVBox);

            // Header row
            var headerRow = new HBoxContainer();
            headerRow.AddThemeConstantOverride("separation", 8);
            outerVBox.AddChild(headerRow);

            var titleCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            titleCol.AddThemeConstantOverride("separation", 2);
            headerRow.AddChild(titleCol);

            _headerTitleLabel = new Label
            {
                Text = "杂交版修改器 · 触控悬浮版",
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerTitleLabel.AddThemeFontSizeOverride("font_size", 19);
            _headerTitleLabel.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 0.96f));
            titleCol.AddChild(_headerTitleLabel);

            _headerSceneLabel = new Label
            {
                Text = "正在读取当前场景...",
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerSceneLabel.AddThemeFontSizeOverride("font_size", 13);
            _headerSceneLabel.AddThemeColorOverride("font_color", new Color(0.68f, 0.82f, 0.74f));
            titleCol.AddChild(_headerSceneLabel);

            var resetBtn = CreateCompactButton("还原", new Color(0.35f, 0.22f, 0.22f), () =>
            {
                RunResetAll();
            });
            resetBtn.CustomMinimumSize = new Vector2(68, 42);
            headerRow.AddChild(resetBtn);

            var closeBtn = CreateCompactButton("✕", new Color(0.28f, 0.20f, 0.22f), () =>
            {
                SetPanelVisible(false);
            });
            closeBtn.CustomMinimumSize = new Vector2(48, 42);
            headerRow.AddChild(closeBtn);

            // Stats bar
            var statsPanel = new PanelContainer();
            statsPanel.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.08f, 0.12f, 0.10f, 0.92f), new Color(0.22f, 0.34f, 0.27f, 0.7f), 8, 1, 10, 6));
            outerVBox.AddChild(statsPanel);

            _statsLabel = new Label
            {
                Text = "阳光: --  |  金币: --  |  钻石: --  |  波次: --",
                CustomMinimumSize = new Vector2(220, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            _statsLabel.AddThemeFontSizeOverride("font_size", 13);
            _statsLabel.AddThemeColorOverride("font_color", new Color(0.86f, 0.94f, 0.89f));
            statsPanel.AddChild(_statsLabel);

            // Tabs
            _tabBar = new HBoxContainer();
            _tabBar.AddThemeConstantOverride("separation", 4);
            outerVBox.AddChild(_tabBar);

            string[] tabNames = { "智能场景", "资源卡牌", "战斗辅助", "波次倍速", "花园解锁" };
            for (int i = 0; i < tabNames.Length; i++)
            {
                int tabIdx = i;
                var tb = new Button
                {
                    Text = tabNames[i],
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0, 40),
                    FocusMode = Control.FocusModeEnum.None,
                    ClipText = true
                };
                tb.AddThemeFontSizeOverride("font_size", 14);
                tb.Pressed += () =>
                {
                    _activeTab = tabIdx;
                    _isScrolling = false;
                    _lastContentSignature = "";
                    if (_contentScroll != null && GodotObject.IsInstanceValid(_contentScroll))
                    {
                        _contentScroll.ScrollVertical = 0;
                    }
                    UpdateTabStyles();
                    RebuildTabContent();
                };
                _tabBar.AddChild(tb);
                _tabButtons.Add(tb);
            }

            // Scrollable content area
            _contentScroll = new ScrollContainer
            {
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
                ScrollDeadzone = 18,
                FollowFocus = false
            };
            _contentScroll.ScrollStarted += () => { _isScrolling = true; };
            _contentScroll.ScrollEnded += () =>
            {
                _isScrolling = false;
                _lastScrollEndMsec = Time.GetTicksMsec();
            };
            outerVBox.AddChild(_contentScroll);

            var contentMargin = new MarginContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            contentMargin.AddThemeConstantOverride("margin_left", 0);
            contentMargin.AddThemeConstantOverride("margin_top", 2);
            contentMargin.AddThemeConstantOverride("margin_right", 8);
            contentMargin.AddThemeConstantOverride("margin_bottom", 12);
            _contentScroll.AddChild(contentMargin);

            _contentBox = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            _contentBox.AddThemeConstantOverride("separation", 8);
            contentMargin.AddChild(_contentBox);

            // Toast footer
            var toastPanel = new PanelContainer();
            toastPanel.AddThemeStyleboxOverride("panel", MakeBox(new Color(0.07f, 0.10f, 0.09f, 0.95f), new Color(0.20f, 0.30f, 0.24f, 0.6f), 8, 1, 10, 5));
            outerVBox.AddChild(toastPanel);

            _toastLabel = new Label
            {
                Text = _lastToast,
                CustomMinimumSize = new Vector2(220, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            _toastLabel.AddThemeFontSizeOverride("font_size", 13);
            _toastLabel.AddThemeColorOverride("font_color", new Color(0.76f, 0.92f, 0.82f));
            toastPanel.AddChild(_toastLabel);

            // Inline Modal Layer (above MainPanel)
            _modalBackdrop = new ColorRect
            {
                Name = "InlineModalBackdrop",
                Color = new Color(0.01f, 0.02f, 0.02f, 0.65f),
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _modalBackdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _modalBackdrop.GuiInput += OnModalBackdropGuiInput;
            _overlayRoot.AddChild(_modalBackdrop);

            _modalCard = new PanelContainer
            {
                Name = "InlineModalCard",
                Visible = false,
                ClipContents = true,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _overlayRoot.AddChild(_modalCard);

            var modalVBox = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            modalVBox.AddThemeConstantOverride("separation", 10);
            _modalCard.AddChild(modalVBox);

            _modalTitleLabel = new Label
            {
                Text = "",
                VerticalAlignment = VerticalAlignment.Center
            };
            _modalTitleLabel.AddThemeFontSizeOverride("font_size", 18);
            _modalTitleLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.98f, 0.97f));
            modalVBox.AddChild(_modalTitleLabel);

            _modalBodyLabel = new Label
            {
                Text = "",
                CustomMinimumSize = new Vector2(220, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            _modalBodyLabel.AddThemeFontSizeOverride("font_size", 14);
            _modalBodyLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.90f, 0.87f));
            modalVBox.AddChild(_modalBodyLabel);

            _modalBodyBox = new VBoxContainer
            {
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            _modalBodyBox.AddThemeConstantOverride("separation", 8);
            modalVBox.AddChild(_modalBodyBox);

            _modalActionsRow = new HBoxContainer();
            _modalActionsRow.AddThemeConstantOverride("separation", 10);
            modalVBox.AddChild(_modalActionsRow);

            // Floating Action Ball (hidden while panel is open)
            _fabContainer = new PanelContainer
            {
                Name = "FloatingBall",
                CustomMinimumSize = new Vector2(64, 64),
                Size = new Vector2(64, 64),
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _fabContainer.GuiInput += OnFabGuiInput;

            _fabLabel = new Label
            {
                Text = "改",
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _fabLabel.AddThemeFontSizeOverride("font_size", 24);
            _fabLabel.AddThemeColorOverride("font_color", Colors.White);
            _fabContainer.AddChild(_fabLabel);
            _overlayRoot.AddChild(_fabContainer);

            // Refresh timer
            _overlayTimer = new Godot.Timer
            {
                Name = "PvzTrainerOverlayTimer",
                WaitTime = 1.5,
                OneShot = false,
                Autostart = true,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _overlayTimer.Timeout += OnOverlayTick;
            _overlayLayer.AddChild(_overlayTimer);

            tree.Root.AddChild(_overlayLayer);

            ApplyOverlayTheme();
            UpdateTabStyles();
            UpdateOverlayLayout(true);
            RefreshOverlayState(null, true);
            ScheduleOverlayBoundsSync();
        }

        private void OnBackdropGuiInput(InputEvent ev)
        {
            if (!_panelVisible) return;
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                SetPanelVisible(false);
            }
            else if (ev is InputEventScreenTouch st && st.Pressed)
            {
                SetPanelVisible(false);
            }
        }

        private void OnModalBackdropGuiInput(InputEvent ev)
        {
            if (_modalCard == null || !_modalCard.Visible) return;
            if (ev is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
            {
                HideInlineModal();
            }
            else if (ev is InputEventScreenTouch st && st.Pressed)
            {
                HideInlineModal();
            }
        }

        private void OnFabGuiInput(InputEvent ev)
        {
            if (_fabContainer == null || !GodotObject.IsInstanceValid(_fabContainer)) return;

            if (ev is InputEventScreenTouch st)
            {
                _lastTouchEventMsec = Time.GetTicksMsec();
                if (st.Pressed && _activeTouchIndex == -1)
                {
                    _activeTouchIndex = st.Index;
                    _fabPointerDown = true;
                    _fabDragging = false;
                    _fabTouchDragAccum = Vector2.Zero;
                    _fabStartPos = _fabContainer.Position;
                }
                else if (!st.Pressed && st.Index == _activeTouchIndex)
                {
                    _activeTouchIndex = -1;
                    _fabPointerDown = false;
                    if (!_fabDragging && _fabTouchDragAccum.Length() < 22f)
                    {
                        TogglePanelDebounced();
                    }
                    _fabDragging = false;
                }
                _fabContainer.AcceptEvent();
                return;
            }
            if (ev is InputEventScreenDrag sd)
            {
                _lastTouchEventMsec = Time.GetTicksMsec();
                if (_fabPointerDown && sd.Index == _activeTouchIndex)
                {
                    _fabTouchDragAccum += sd.Relative;
                    if (_fabTouchDragAccum.Length() >= 14f)
                    {
                        _fabDragging = true;
                    }
                    if (_fabDragging)
                    {
                        MoveFabClamped(_fabStartPos + _fabTouchDragAccum);
                    }
                }
                _fabContainer.AcceptEvent();
                return;
            }

            // Ignore emulated mouse events right after native touch events
            if (Time.GetTicksMsec() - _lastTouchEventMsec < 450) return;

            if (ev is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                Vector2 gpos = mb.GlobalPosition;
                if (mb.Pressed)
                {
                    _fabPointerDown = true;
                    _fabDragging = false;
                    _fabPressPos = gpos;
                    _fabStartPos = _fabContainer.Position;
                }
                else if (_fabPointerDown)
                {
                    _fabPointerDown = false;
                    if (!_fabDragging && gpos.DistanceTo(_fabPressPos) < 18f)
                    {
                        TogglePanelDebounced();
                    }
                    _fabDragging = false;
                }
                _fabContainer.AcceptEvent();
            }
            else if (ev is InputEventMouseMotion mm && _fabPointerDown)
            {
                Vector2 delta = mm.GlobalPosition - _fabPressPos;
                if (delta.Length() >= 12f)
                {
                    _fabDragging = true;
                }
                if (_fabDragging)
                {
                    MoveFabClamped(_fabStartPos + delta);
                }
                _fabContainer.AcceptEvent();
            }
        }

        private void TogglePanelDebounced()
        {
            ulong now = Time.GetTicksMsec();
            if (now - _lastFabToggleMsec < 240) return;
            _lastFabToggleMsec = now;
            SetPanelVisible(!_panelVisible);
        }

        private void SetPanelVisible(bool visible)
        {
            _panelVisible = visible;
            _isScrolling = false;
            if (!visible)
            {
                HideInlineModal();
            }

            if (visible)
            {
                if (_fabContainer != null && GodotObject.IsInstanceValid(_fabContainer))
                    _fabContainer.Visible = false;
                ApplyOverlayFreeze();
                if (_panelBackdrop != null && GodotObject.IsInstanceValid(_panelBackdrop))
                    _panelBackdrop.Visible = true;
                if (_panelCard != null && GodotObject.IsInstanceValid(_panelCard))
                    _panelCard.Visible = true;
                if (_overlayTimer != null && GodotObject.IsInstanceValid(_overlayTimer))
                    _overlayTimer.WaitTime = 0.55;
                UpdateOverlayLayout(true);
                RefreshOverlayState(null, true);
                ScheduleOverlayBoundsSync();
            }
            else
            {
                if (_panelBackdrop != null && GodotObject.IsInstanceValid(_panelBackdrop))
                    _panelBackdrop.Visible = false;
                if (_panelCard != null && GodotObject.IsInstanceValid(_panelCard))
                    _panelCard.Visible = false;
                if (_fabContainer != null && GodotObject.IsInstanceValid(_fabContainer))
                    _fabContainer.Visible = true;
                ReleaseOverlayFreeze();
                if (_overlayTimer != null && GodotObject.IsInstanceValid(_overlayTimer))
                    _overlayTimer.WaitTime = 1.5;
            }
        }

        private void MoveFabClamped(Vector2 desired)
        {
            if (_fabContainer == null || !GodotObject.IsInstanceValid(_fabContainer)) return;
            Vector2 vp = GetOverlayViewportSize();
            Vector2 sz = _fabContainer.Size;
            float x = Math.Clamp(desired.X, 8f, Math.Max(8f, vp.X - sz.X - 8f));
            float y = Math.Clamp(desired.Y, 8f, Math.Max(8f, vp.Y - sz.Y - 8f));
            _fabContainer.Position = new Vector2(x, y);
        }

        private Vector2 GetOverlayViewportSize()
        {
            try
            {
                var vp = _overlayRoot?.GetViewport();
                if (vp != null)
                {
                    var rect = vp.GetVisibleRect().Size;
                    if (rect.X > 100 && rect.Y > 100) return rect;
                }
            }
            catch { }
            return new Vector2(1280, 720);
        }

        private void ScheduleOverlayBoundsSync()
        {
            try
            {
                Callable.From(() => UpdateOverlayLayout(true)).CallDeferred();
            }
            catch { }
        }

        private void UpdateOverlayLayout(bool force)
        {
            Vector2 vp = GetOverlayViewportSize();
            float maxW = Math.Max(300f, vp.X - 24f);
            float maxH = Math.Max(260f, vp.Y - 24f);
            float panelW = Math.Clamp(vp.X * 0.90f, Math.Min(320f, maxW), Math.Min(780f, maxW));
            float panelH = Math.Clamp(vp.Y * 0.92f, Math.Min(300f, maxH), Math.Min(640f, maxH));
            float mw = Math.Clamp(panelW * 0.86f, Math.Min(290f, maxW), Math.Min(520f, maxW));
            float mh = Math.Clamp(panelH * 0.78f, Math.Min(210f, maxH), Math.Min(440f, panelH - 16f));

            bool viewportChanged = vp.DistanceTo(_lastViewportSize) >= 2f;
            bool panelDrifted = _panelCard != null && GodotObject.IsInstanceValid(_panelCard)
                && (Math.Abs(_panelCard.Size.X - panelW) > 1.5f || Math.Abs(_panelCard.Size.Y - panelH) > 1.5f);
            bool modalDrifted = _modalCard != null && GodotObject.IsInstanceValid(_modalCard)
                && (Math.Abs(_modalCard.Size.X - mw) > 1.5f || Math.Abs(_modalCard.Size.Y - mh) > 1.5f);

            if (!force && !viewportChanged && !panelDrifted && !modalDrifted) return;
            _lastViewportSize = vp;

            if (_panelCard != null && GodotObject.IsInstanceValid(_panelCard))
            {
                float px = MathF.Round((vp.X - panelW) * 0.5f);
                float py = MathF.Round((vp.Y - panelH) * 0.5f);
                _panelCard.SetAnchor(Side.Left, 0f);
                _panelCard.SetAnchor(Side.Top, 0f);
                _panelCard.SetAnchor(Side.Right, 0f);
                _panelCard.SetAnchor(Side.Bottom, 0f);
                _panelCard.OffsetLeft = px;
                _panelCard.OffsetTop = py;
                _panelCard.OffsetRight = px + panelW;
                _panelCard.OffsetBottom = py + panelH;
                _panelCard.Size = new Vector2(panelW, panelH);
                _panelCard.Position = new Vector2(px, py);
            }

            if (_modalCard != null && GodotObject.IsInstanceValid(_modalCard))
            {
                float mx = MathF.Round((vp.X - mw) * 0.5f);
                float my = MathF.Round((vp.Y - mh) * 0.5f);
                _modalCard.SetAnchor(Side.Left, 0f);
                _modalCard.SetAnchor(Side.Top, 0f);
                _modalCard.SetAnchor(Side.Right, 0f);
                _modalCard.SetAnchor(Side.Bottom, 0f);
                _modalCard.OffsetLeft = mx;
                _modalCard.OffsetTop = my;
                _modalCard.OffsetRight = mx + mw;
                _modalCard.OffsetBottom = my + mh;
                _modalCard.Size = new Vector2(mw, mh);
                _modalCard.Position = new Vector2(mx, my);
            }

            LayoutConveyorPickerBar(vp);

            if (_fabContainer != null && GodotObject.IsInstanceValid(_fabContainer))
            {
                float fabSize = Math.Clamp(Math.Min(vp.X, vp.Y) * 0.095f, 56f, 72f);
                _fabContainer.CustomMinimumSize = new Vector2(fabSize, fabSize);
                _fabContainer.Size = new Vector2(fabSize, fabSize);
                if (force && _fabContainer.Position == Vector2.Zero)
                {
                    _fabContainer.Position = new Vector2(vp.X - fabSize - 18f, 84f);
                }
                else
                {
                    MoveFabClamped(_fabContainer.Position);
                }
            }
        }

        private void OnOverlayTick()
        {
            if (_stopping) return;
            try
            {
                UpdateOverlayLayout(false);
                if (_panelVisible)
                {
                    RefreshOverlayState(null, false);
                }
                else
                {
                    MaintainActiveCheatsLightweight();
                    bool z = IsCurrentlyZombieSide();
                    if (_zombieTheme != z)
                    {
                        _zombieTheme = z;
                        ApplyOverlayTheme();
                    }
                }
            }
            catch { }
        }

        private void RefreshOverlayState(string toastMessage, bool forceRebuild)
        {
            if (!string.IsNullOrEmpty(toastMessage))
            {
                _lastToast = toastMessage;
            }

            string json = BuildStatusJson(toastMessage);
            ParseOverlaySnapshot(json);

            if (!_inputsSyncedFromGame)
            {
                if (_snap.Sun >= 0) _draftSun = _snap.Sun.ToString(CultureInfo.InvariantCulture);
                if (_snap.Coin >= 0) _draftCoin = _snap.Coin.ToString(CultureInfo.InvariantCulture);
                if (_snap.Crystal >= 0) _draftCrystal = _snap.Crystal.ToString(CultureInfo.InvariantCulture);
                _inputsSyncedFromGame = _snap.Sun >= 0 || _snap.Coin >= 0 || _snap.Crystal >= 0;
            }

            bool themeChanged = _zombieTheme != _snap.IsZombieCamp;
            if (themeChanged)
            {
                _zombieTheme = _snap.IsZombieCamp;
                ApplyOverlayTheme();
                UpdateTabStyles();
            }

            UpdateHeaderAndStats();

            string sig = _activeTab + "|" + (_zombieTheme ? "Z" : "P") + "|" + _snap.SceneKey + "|" + string.Join(",", _snap.Traits);
            if (forceRebuild || themeChanged || !string.Equals(sig, _lastContentSignature, StringComparison.Ordinal))
            {
                _lastContentSignature = sig;
                RebuildTabContent();
            }
            else
            {
                SyncToggleButtonVisuals();
                SyncDynamicTabVisuals();
            }
        }

        private void ParseOverlaySnapshot(string json)
        {
            var snap = new OverlaySnapshot();
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                snap.InBattle = ReadJsonBool(root, "inBattle");
                snap.SceneKey = ReadJsonString(root, "sceneKey");
                snap.LevelTitle = ReadJsonString(root, "levelTitle");
                snap.LevelSource = ReadJsonString(root, "levelSource");
                snap.ProcessType = ReadJsonString(root, "processType");
                snap.Fps = (int)ReadJsonLong(root, "fps", 0);
                snap.Sun = ReadJsonLong(root, "sun", -1);
                snap.Coin = ReadJsonLong(root, "coin", -1);
                snap.Crystal = (int)ReadJsonLong(root, "crystal", -1);
                snap.CurrentWave = (int)ReadJsonLong(root, "currentWave", 0);
                snap.TotalWaves = (int)ReadJsonLong(root, "totalWaves", 0);
                snap.IsSurvival = ReadJsonBool(root, "isSurvival");
                snap.SurvivalRound = (int)ReadJsonLong(root, "survivalRound", 0);
                snap.WaveHp = ReadJsonLong(root, "waveHp", 0);
                snap.WaveHpTotal = ReadJsonLong(root, "waveHpTotal", 0);
                snap.Plants = (int)ReadJsonLong(root, "plants", 0);
                snap.Zombies = (int)ReadJsonLong(root, "zombies", 0);
                snap.TimeScale = ReadJsonDouble(root, "timeScale", 1.0);
                snap.AccelSpeed = ReadJsonDouble(root, "accelSpeed", 1.5);
                snap.InGameAccelOn = ReadJsonBool(root, "inGameAccelOn");
                snap.CurrentShovel = ReadJsonString(root, "currentShovel");

                if (root.TryGetProperty("traits", out var traitsEl) && traitsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in traitsEl.EnumerateArray())
                    {
                        string s = item.GetString();
                        if (!string.IsNullOrEmpty(s)) snap.Traits.Add(s);
                    }
                }
                if (root.TryGetProperty("shovels", out var shEl) && shEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in shEl.EnumerateArray())
                    {
                        string s = item.GetString();
                        if (!string.IsNullOrEmpty(s)) snap.Shovels.Add(s);
                    }
                }
                if (root.TryGetProperty("toggles", out var togEl) && togEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in togEl.EnumerateObject())
                    {
                        if (prop.Value.ValueKind == JsonValueKind.True || prop.Value.ValueKind == JsonValueKind.False)
                        {
                            snap.Toggles[prop.Name] = prop.Value.GetBoolean();
                        }
                    }
                }
            }
            catch { }
            _snap = snap;
        }

        private void UpdateHeaderAndStats()
        {
            if (_headerTitleLabel != null && GodotObject.IsInstanceValid(_headerTitleLabel))
            {
                _headerTitleLabel.Text = _zombieTheme ? "杂交版修改器 · 我是僵尸模式" : "杂交版修改器 · 触控悬浮版";
            }
            if (_headerSceneLabel != null && GodotObject.IsInstanceValid(_headerSceneLabel))
            {
                string title = string.IsNullOrWhiteSpace(_snap.LevelTitle) ? "游戏主菜单" : _snap.LevelTitle;
                string proc = string.IsNullOrWhiteSpace(_snap.ProcessType) ? _snap.LevelSource : _snap.ProcessType;
                string text = string.IsNullOrWhiteSpace(proc) ? title : (title + " · " + proc);
                if (_overlayFrozeGame) text += " · ⏸已冻结";
                _headerSceneLabel.Text = text;
            }
            if (_statsLabel != null && GodotObject.IsInstanceValid(_statsLabel))
            {
                string sunLabel = _zombieTheme ? "脑光" : "阳光";
                string sunVal = _snap.Sun >= 0 ? _snap.Sun.ToString(CultureInfo.InvariantCulture) : "--";
                string coinVal = _snap.Coin >= 0 ? _snap.Coin.ToString(CultureInfo.InvariantCulture) : "--";
                string cryVal = _snap.Crystal >= 0 ? _snap.Crystal.ToString(CultureInfo.InvariantCulture) : "--";

                string waveVal = _snap.TotalWaves > 0 ? (_snap.CurrentWave + "/" + _snap.TotalWaves) : "--";
                if (_snap.IsSurvival && _snap.SurvivalRound > 0)
                {
                    waveVal = (waveVal == "--" ? "" : waveVal + " ") + "第" + _snap.SurvivalRound + "轮";
                }
                if (_snap.WaveHpTotal > 0)
                {
                    waveVal += $" (HP {_snap.WaveHp}/{_snap.WaveHpTotal})";
                }

                string unitsVal = _snap.InBattle
                    ? (_zombieTheme ? $"{_snap.Zombies}僵/{_snap.Plants}植" : $"{_snap.Plants}植/{_snap.Zombies}僵")
                    : "待命中";

                _statsLabel.Text = $"{sunLabel}: {sunVal}  |  金币: {coinVal}  |  钻石: {cryVal}  |  波次: {waveVal}  |  单位: {unitsVal}  |  {_snap.TimeScale:F1}x  |  {_snap.Fps} FPS";
            }
            if (_toastLabel != null && GodotObject.IsInstanceValid(_toastLabel))
            {
                _toastLabel.Text = _lastToast;
            }
        }

        private Color AccentColor => _zombieTheme ? new Color(0.58f, 0.36f, 0.90f) : new Color(0.22f, 0.68f, 0.44f);
        private Color PanelBgColor => _zombieTheme ? new Color(0.10f, 0.08f, 0.15f, 0.96f) : new Color(0.08f, 0.12f, 0.10f, 0.96f);

        private void ApplyOverlayTheme()
        {
            if (_panelCard != null && GodotObject.IsInstanceValid(_panelCard))
            {
                _panelCard.AddThemeStyleboxOverride("panel", MakeBox(PanelBgColor, AccentColor, 14, 2, 14, 10));
            }
            if (_modalCard != null && GodotObject.IsInstanceValid(_modalCard))
            {
                _modalCard.AddThemeStyleboxOverride("panel", MakeBox(PanelBgColor, AccentColor, 12, 2, 14, 10));
            }
            if (_conveyorPickerBar != null && GodotObject.IsInstanceValid(_conveyorPickerBar))
            {
                _conveyorPickerBar.AddThemeStyleboxOverride("panel", MakeBox(PanelBgColor, AccentColor, 10, 2, 12, 8));
            }
            if (_fabContainer != null && GodotObject.IsInstanceValid(_fabContainer))
            {
                var fabBg = _zombieTheme ? new Color(0.26f, 0.15f, 0.44f, 0.90f) : new Color(0.11f, 0.28f, 0.19f, 0.90f);
                _fabContainer.AddThemeStyleboxOverride("panel", MakeBox(fabBg, AccentColor, 32, 3, 0, 0));
            }
            if (_headerSceneLabel != null && GodotObject.IsInstanceValid(_headerSceneLabel))
            {
                _headerSceneLabel.AddThemeColorOverride("font_color", _zombieTheme ? new Color(0.82f, 0.72f, 0.96f) : new Color(0.68f, 0.88f, 0.76f));
            }
            if (_contentScroll != null && GodotObject.IsInstanceValid(_contentScroll))
            {
                StyleScrollBar(_contentScroll.GetVScrollBar());
            }
        }

        private void StyleScrollBar(VScrollBar vbar)
        {
            if (vbar == null || !GodotObject.IsInstanceValid(vbar)) return;
            vbar.CustomMinimumSize = new Vector2(10, 0);
            vbar.AddThemeStyleboxOverride("scroll", MakeBox(new Color(0.06f, 0.09f, 0.08f, 0.75f), new Color(0.22f, 0.30f, 0.26f, 0.35f), 5, 1, 0, 0));
            vbar.AddThemeStyleboxOverride("grabber", MakeBox(AccentColor.Darkened(0.08f), AccentColor.Lightened(0.16f), 5, 1, 0, 0));
            vbar.AddThemeStyleboxOverride("grabber_highlight", MakeBox(AccentColor.Lightened(0.08f), AccentColor.Lightened(0.26f), 5, 1, 0, 0));
            vbar.AddThemeStyleboxOverride("grabber_pressed", MakeBox(AccentColor.Lightened(0.18f), Colors.White, 5, 1, 0, 0));
        }

        private void UpdateTabStyles()
        {
            for (int i = 0; i < _tabButtons.Count; i++)
            {
                var btn = _tabButtons[i];
                if (btn == null || !GodotObject.IsInstanceValid(btn)) continue;
                bool active = (i == _activeTab);
                Color bg = active ? AccentColor : new Color(0.14f, 0.18f, 0.16f, 0.95f);
                Color border = active ? AccentColor.Lightened(0.2f) : new Color(0.24f, 0.30f, 0.27f, 0.7f);
                ApplyButtonStyle(btn, bg, border, active ? Colors.White : new Color(0.80f, 0.86f, 0.82f), 4, 6);
            }
        }

        private void RebuildTabContent()
        {
            if (_contentBox == null || !GodotObject.IsInstanceValid(_contentBox)) return;
            _toggleButtonMap.Clear();
            ClearDynamicTabRefs();

            foreach (Node child in _contentBox.GetChildren())
            {
                _contentBox.RemoveChild(child);
                child.QueueFree();
            }

            switch (_activeTab)
            {
                case 0:
                    BuildSmartSceneTab();
                    break;
                case 1:
                    BuildResourcesTab();
                    break;
                case 2:
                    BuildCombatTab();
                    break;
                case 3:
                    BuildWaveSpeedTab();
                    break;
                case 4:
                    BuildGardenUnlockTab();
                    break;
            }
            ScheduleOverlayBoundsSync();
        }

        private void BuildSmartSceneTab()
        {
            bool z = _snap.IsZombieCamp;
            bool inBattle = _snap.InBattle;

            if (!inBattle)
            {
                if (_snap.HasTrait("scene_almanac"))
                {
                    AddSectionLabel("图鉴界面 · 适用开关");
                    var g = AddGrid(2);
                    AddToggleButton(g, "解锁全部图鉴与装扮", "openAllCustom");
                    AddToggleButton(g, "全植物与道具解锁", "packetOpenAll");
                }
                else if (_snap.HasTrait("scene_shop"))
                {
                    AddSectionLabel("戴夫商店 · 适用功能");
                    var g1 = AddGrid(2);
                    AddToggleButton(g1, "商店免费购物", "shopFree");
                    AddToggleButton(g1, "无限金币", "coinMax");
                    AddSectionLabel("快捷补充货币");
                    var g2 = AddGrid(2);
                    AddActionButton(g2, "+10万 金币", () => RunOverlaySetCoin(100000, true));
                    AddActionButton(g2, "+1000 钻石", () => RunOverlaySetCrystal(1000, true));
                }
                else if (_snap.HasTrait("scene_zengarden"))
                {
                    AddSectionLabel("禅境花园 · 适用功能");
                    var g1 = AddGrid(2);
                    AddToggleButton(g1, "无限金币", "coinMax");
                    AddToggleButton(g1, "自动收集金币", "autoCollectCoin");
                    var g2 = AddGrid(2);
                    AddActionButton(g2, "花园消耗品全999", () => RunOverlayAction("garden_max_supplies", 0));
                    AddActionButton(g2, "解锁全升级与蜗牛", () => RunOverlayAction("garden_unlock_all", 0));
                    AddActionButton(g2, "全植物成熟并收币", () => RunOverlayAction("garden_care_all", 0));
                    AddActionButton(g2, "+10万 金币", () => RunOverlaySetCoin(100000, true));
                }
                else if (_snap.HasTrait("scene_levelchoose"))
                {
                    AddSectionLabel("选关界面 · 适用功能");
                    var g1 = AddGrid(2);
                    AddToggleButton(g1, "解锁全部关卡", "openAllLevel");
                    AddToggleButton(g1, "全植物与道具解锁", "packetOpenAll");
                    AddToggleButton(g1, "自由选卡", "packetSelect");
                    AddToggleButton(g1, "开启植物手套", "openGlove");
                    var g2 = AddGrid(2);
                    AddActionButton(g2, "永久解锁手套", () => ConfirmPermanentAction("永久解锁手套", "将把「手套」特性永久写入本地存档，确定继续吗？", "unlock_glove_save"));
                }
                else if (_snap.HasTrait("scene_editor"))
                {
                    AddSectionLabel("关卡编辑器 · 适用开关");
                    var g = AddGrid(2);
                    AddToggleButton(g, "全植物与道具解锁", "packetOpenAll");
                    AddToggleButton(g, "解锁全部图鉴与装扮", "openAllCustom");
                    AddToggleButton(g, "游戏内置调试面板", "debugPanel");
                }
                else
                {
                    AddSectionLabel("主菜单 · 常用快捷项");
                    var g1 = AddGrid(2);
                    AddToggleButton(g1, "解锁全部关卡", "openAllLevel");
                    AddToggleButton(g1, "解锁全部图鉴与装扮", "openAllCustom");
                    AddToggleButton(g1, "开启植物手套", "openGlove");
                    AddToggleButton(g1, "商店免费购物", "shopFree");

                    AddSectionLabel("经济与存档保护");
                    var g2 = AddGrid(2);
                    AddActionButton(g2, "+10万 金币", () => RunOverlaySetCoin(100000, true));
                    AddActionButton(g2, "+1000 钻石", () => RunOverlaySetCrystal(1000, true));
                    AddActionButton(g2, "一键备份存档", RunBackupSave);
                    AddActionButton(g2, "全植物成熟并收币", () => RunOverlayAction("garden_care_all", 0));
                }
                return;
            }

            if (_snap.HasTrait("stage_pick"))
            {
                AddSectionLabel("开局选卡阶段 · 适用开关");
                var pGrid = AddGrid(2);
                AddToggleButton(pGrid, "自由选卡(可重复)", "packetSelect");
                AddToggleButton(pGrid, "全植物与道具解锁", "packetOpenAll");
                AddToggleButton(pGrid, "扩展卡槽上限(14格)", "expandSlots");
                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0)
                {
                    AddToggleButton(pGrid, z ? "无限脑光" : "无限阳光(0消耗)", "sunMax");
                }

                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0)
                {
                    AddSectionLabel("开局快捷操作");
                    var paGrid = AddGrid(2);
                    AddActionButton(paGrid, z ? "+500 脑光" : "+500 阳光", () => RunOverlaySetSun(500, true));
                }
                return;
            }

            AddSectionLabel(z ? "我是僵尸 · 智能匹配开关" : "当前战局 · 智能匹配开关");
            var tGrid = AddGrid(2);

            if (_snap.HasTrait("feat_fog")) AddToggleButton(tGrid, "驱散迷雾", "clearFog");
            if (_snap.HasTrait("feat_vase")) AddToggleButton(tGrid, "罐子透视", "vaseXray");
            if (_snap.HasTrait("feat_conveyor")) AddToggleButton(tGrid, "传送带加速", "conveyorFast");
            if (_snap.HasTrait("feat_slot")) AddToggleButton(tGrid, "老虎机免费", "slotFree");
            if (_snap.HasTrait("feat_gemmatch")) AddToggleButton(tGrid, "宝石迷阵全免费", "gemFree");
            if (_snap.HasTrait("feat_hammer")) AddToggleButton(tGrid, "锤子无冷却连锤", "hammerFast");

            if (z)
            {
                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0) AddToggleButton(tGrid, "无限脑光", "sunMax");
                if (_snap.HasTrait("feat_seedbank")) AddToggleButton(tGrid, "卡牌无冷却", "noCooldown");
                AddToggleButton(tGrid, "僵尸无敌", "zombieInvincible");
                AddToggleButton(tGrid, "植物一击必杀", "oneHitKillPlant");
                AddToggleButton(tGrid, "僵尸狂暴加速(3x)", "zombieSpeed");
                if (_snap.HasTrait("feat_seedbank") || _snap.HasTrait("feat_conveyor"))
                {
                    AddToggleButton(tGrid, "五倍种植", "fiveFoldPlant");
                }
                AddToggleButton(tGrid, "点击改血量", "clickEditHp");
                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0) AddToggleButton(tGrid, "自动收集脑光", "autoCollectSun");
            }
            else
            {
                if (_snap.HasTrait("feat_brain")) AddToggleButton(tGrid, "大脑无敌", "brainInvincible");
                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0) AddToggleButton(tGrid, "无限阳光(0消耗)", "sunMax");
                if (_snap.HasTrait("feat_seedbank")) AddToggleButton(tGrid, "卡牌无冷却", "noCooldown");
                if (_snap.HasTrait("feat_wave") || _snap.HasTrait("has_plants") || _snap.HasTrait("feat_conveyor") || _snap.HasTrait("feat_vase") || _snap.HasTrait("feat_gemmatch") || _snap.HasTrait("feat_lookstar"))
                {
                    AddToggleButton(tGrid, "植物无敌", "plantInvincible");
                    AddToggleButton(tGrid, "无限火力(6x攻速)", "unlimitedFire");
                }
                if (_snap.HasTrait("feat_wave") || _snap.HasTrait("has_zombies") || _snap.HasTrait("feat_vase") || _snap.HasTrait("feat_hammer"))
                {
                    AddToggleButton(tGrid, "僵尸一击必杀", "oneHitKill");
                }
                if (_snap.HasTrait("feat_sun") || _snap.HasTrait("feat_survival"))
                {
                    AddToggleButton(tGrid, "自动收集阳光", "autoCollectSun");
                }
                if (_snap.HasTrait("map_day") && _snap.HasTrait("feat_seedbank"))
                {
                    AddToggleButton(tGrid, "全植物不睡觉", "noSleep");
                }
                if (_snap.HasTrait("feat_seedbank") || _snap.HasTrait("feat_conveyor"))
                {
                    AddToggleButton(tGrid, "自由种植(无视地形)", "freePlace");
                    AddToggleButton(tGrid, "五倍种植", "fiveFoldPlant");
                }
                if (_snap.HasTrait("feat_wave"))
                {
                    AddToggleButton(tGrid, "全场僵尸定身", "freezeZombies");
                }
                AddToggleButton(tGrid, "点击改血量", "clickEditHp");
            }

            AddSectionLabel("当前战局 · 一键快捷操作");
            var aGrid = AddGrid(2);
            if (z)
            {
                if (_snap.HasTrait("feat_conveyor")) AddActionButton(aGrid, "传送带立即发牌", () => RunOverlayAction("conveyor_spawn", 0));
                if (_snap.HasTrait("feat_vase")) AddActionButton(aGrid, "一键全砸罐子", () => RunOverlayAction("break_all_vases", 0));
                if (_snap.HasTrait("has_obstacles")) AddActionButton(aGrid, "清理场地障碍", () => RunOverlayAction("clear_obstacles", 0));
                AddActionButton(aGrid, "清空敌方植物", () => RunOverlayAction("kill_plants", 0));
                if (_snap.HasTrait("feat_mower")) AddActionButton(aGrid, "移除敌方小推车", () => RunOverlayAction("remove_mowers", 0));
                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0)
                {
                    AddActionButton(aGrid, "+500 脑光", () => RunOverlaySetSun(500, true));
                    AddActionButton(aGrid, "+5000 脑光", () => RunOverlaySetSun(5000, true));
                }
                if (_snap.HasTrait("feat_seedbank") || _snap.HasTrait("feat_conveyor")) AddActionButton(aGrid, "局内随时换卡", TriggerInGamePacketPicker);
                AddActionButton(aGrid, "一键胜利", () => RunOverlayAction("instant_win", 0));
            }
            else
            {
                if (_snap.HasTrait("feat_vase")) AddActionButton(aGrid, "一键全砸罐子", () => RunOverlayAction("break_all_vases", 0));
                if (_snap.HasTrait("feat_conveyor")) AddActionButton(aGrid, "传送带立刻发牌", () => RunOverlayAction("conveyor_spawn", 0));
                if (_snap.HasTrait("feat_rain")) AddActionButton(aGrid, "立刻掉落卡牌雨", () => RunOverlayAction("rain_spawn", 0));
                if (_snap.HasTrait("feat_lookstar")) AddActionButton(aGrid, "观星一键补齐", () => RunOverlayAction("lookstar_finish", 0));
                if (_snap.HasTrait("feat_warningline")) AddActionButton(aGrid, "移除警戒红线", () => RunOverlayAction("clear_warning_line", 0));
                if (_snap.HasTrait("feat_portal"))
                {
                    AddActionButton(aGrid, "重随传送门位置", () => RunOverlayAction("portal_change_pos", 0));
                    AddActionButton(aGrid, "清除全部传送门", () => RunOverlayAction("portal_clear", 0));
                }
                if (_snap.HasTrait("feat_gemmatch"))
                {
                    AddActionButton(aGrid, "宝石一键洗牌", () => RunOverlayAction("gem_shuffle", 0));
                    AddActionButton(aGrid, "宝石一键补坑", () => RunOverlayAction("gem_fill_hole", 0));
                    AddActionButton(aGrid, "宝石迷阵一键达标", () => RunOverlayAction("gem_complete", 0));
                }
                if (_snap.HasTrait("feat_slot"))
                {
                    AddActionButton(aGrid, "老虎机一键开转", () => RunOverlayAction("slot_spin", 0));
                    AddActionButton(aGrid, "老虎机一键达标", () => RunOverlayAction("slot_complete", 0));
                }
                if (_snap.HasTrait("has_obstacles")) AddActionButton(aGrid, "清理场地障碍", () => RunOverlayAction("clear_obstacles", 0));
                if (_snap.HasTrait("feat_sun") || _snap.Sun >= 0)
                {
                    AddActionButton(aGrid, "+500 阳光", () => RunOverlaySetSun(500, true));
                    AddActionButton(aGrid, "一键收集资源", () => RunOverlayAction("collect_all", 0));
                }
                if (_snap.HasTrait("feat_seedbank") || _snap.HasTrait("feat_conveyor")) AddActionButton(aGrid, "局内随时换卡", TriggerInGamePacketPicker);
                if (_snap.HasTrait("feat_wave") || _snap.HasTrait("has_zombies") || _snap.HasTrait("feat_vase") || _snap.HasTrait("feat_hammer"))
                {
                    AddActionButton(aGrid, "秒杀全屏僵尸", () => RunOverlayAction("kill_zombies", 0));
                    AddActionButton(aGrid, "集体魅惑僵尸", () => RunOverlayAction("charm_zombies", 0));
                }
                if (_snap.HasTrait("feat_mower")) AddActionButton(aGrid, "恢复全部小推车", () => RunOverlayAction("restore_mowers", 0));
                if (_snap.HasTrait("feat_brain")) AddActionButton(aGrid, "重置所有大脑", () => RunOverlayAction("reset_brains", 0));
                AddActionButton(aGrid, "一键过关", () => RunOverlayAction("instant_win", 0));
            }
        }

        private void BuildResourcesTab()
        {
            string sunName = _zombieTheme ? "脑光" : "阳光";
            AddSectionLabel("自定义数值修改（支持点击输入与快捷设置）");

            _sunEdit = AddResourceInputRow(sunName + "数量", _draftSun, v => _draftSun = v,
                "+500", () => RunOverlaySetSun(500, true),
                "9990", () => { _draftSun = "9990"; if (_sunEdit != null) _sunEdit.Text = "9990"; RunOverlaySetSun(9990, false); },
                () => ApplySunFromInput());

            _coinEdit = AddResourceInputRow("金币数量", _draftCoin, v => _draftCoin = v,
                "+10万", () => RunOverlaySetCoin(100000, true),
                "9999万", () => { _draftCoin = "99999999"; if (_coinEdit != null) _coinEdit.Text = "99999999"; RunOverlaySetCoin(99999999, false); },
                () => ApplyCoinFromInput());

            _crystalEdit = AddResourceInputRow("钻石数量", _draftCrystal, v => _draftCrystal = v,
                "+1000", () => RunOverlaySetCrystal(1000, true),
                "99999", () => { _draftCrystal = "99999"; if (_crystalEdit != null) _crystalEdit.Text = "99999"; RunOverlaySetCrystal(99999, false); },
                () => ApplyCrystalFromInput());

            AddSectionLabel("资源与卡牌开关");
            var tGrid = AddGrid(2);
            AddToggleButton(tGrid, "无限" + sunName, "sunMax");
            AddToggleButton(tGrid, "无限金币", "coinMax");
            AddToggleButton(tGrid, "卡牌无冷却", "noCooldown");
            AddToggleButton(tGrid, "五倍种植(1变5)", "fiveFoldPlant");
            AddToggleButton(tGrid, "自动收阳光/脑光", "autoCollectSun");
            AddToggleButton(tGrid, "自动收金币", "autoCollectCoin");
            AddToggleButton(tGrid, "自由种植(无视地形)", "freePlace");
            AddToggleButton(tGrid, "扩展卡槽上限(14格)", "expandSlots");
            AddToggleButton(tGrid, "全植物不睡觉", "noSleep");
            AddToggleButton(tGrid, "选卡解锁全部卡牌", "packetOpenAll");
            AddToggleButton(tGrid, "自由选卡(可重复)", "packetSelect");
            AddToggleButton(tGrid, "商店免费购物", "shopFree");

            AddSectionLabel("卡牌与铲子操作");
            var aGrid = AddGrid(2);
            AddActionButton(aGrid, "局内随时换卡", TriggerInGamePacketPicker);
            AddActionButton(aGrid, "一键收集场上资源", () => RunOverlayAction("collect_all", 0));
            _shovelButton = AddActionButton(aGrid, GetShovelButtonText(), ShowShovelPickerModal);
        }

        private LineEdit AddResourceInputRow(
            string label, string initialValue, Action<string> onDraftChange,
            string q1Text, Action onQ1,
            string q2Text, Action onQ2,
            Action onApply)
        {
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 6);
            _contentBox.AddChild(row);

            var lbl = new Label
            {
                Text = label,
                CustomMinimumSize = new Vector2(74, 38),
                VerticalAlignment = VerticalAlignment.Center
            };
            lbl.AddThemeFontSizeOverride("font_size", 14);
            lbl.AddThemeColorOverride("font_color", new Color(0.86f, 0.92f, 0.88f));
            row.AddChild(lbl);

            var edit = new LineEdit
            {
                Text = initialValue,
                PlaceholderText = "输入数值",
                CustomMinimumSize = new Vector2(96, 38),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number
            };
            edit.AddThemeFontSizeOverride("font_size", 14);
            edit.AddThemeStyleboxOverride("normal", MakeBox(new Color(0.11f, 0.15f, 0.13f, 0.98f), new Color(0.26f, 0.36f, 0.31f, 0.85f), 6, 1, 8, 4));
            edit.AddThemeStyleboxOverride("focus", MakeBox(new Color(0.13f, 0.18f, 0.16f, 0.98f), AccentColor, 6, 1, 8, 4));
            edit.AddThemeColorOverride("font_color", Colors.White);
            edit.TextChanged += txt => onDraftChange(txt ?? "");
            edit.TextSubmitted += _ => onApply();
            row.AddChild(edit);

            var b1 = CreateInlineActionButton(q1Text, false, onQ1);
            b1.CustomMinimumSize = new Vector2(68, 38);
            row.AddChild(b1);

            var b2 = CreateInlineActionButton(q2Text, false, onQ2);
            b2.CustomMinimumSize = new Vector2(72, 38);
            row.AddChild(b2);

            var bApply = CreateInlineActionButton("应用", true, onApply);
            bApply.CustomMinimumSize = new Vector2(62, 38);
            row.AddChild(bApply);

            return edit;
        }

        private void ApplySunFromInput()
        {
            string raw = (_sunEdit != null && GodotObject.IsInstanceValid(_sunEdit) ? _sunEdit.Text : _draftSun).Trim();
            if (!long.TryParse(raw, out long v) || v < 0)
            {
                RefreshOverlayState("请输入有效的非负整数数值", false);
                return;
            }
            RunOverlaySetSun(v, false);
        }

        private void ApplyCoinFromInput()
        {
            string raw = (_coinEdit != null && GodotObject.IsInstanceValid(_coinEdit) ? _coinEdit.Text : _draftCoin).Trim();
            if (!long.TryParse(raw, out long v) || v < 0)
            {
                RefreshOverlayState("请输入有效的非负整数金币值", false);
                return;
            }
            RunOverlaySetCoin(v, false);
        }

        private void ApplyCrystalFromInput()
        {
            string raw = (_crystalEdit != null && GodotObject.IsInstanceValid(_crystalEdit) ? _crystalEdit.Text : _draftCrystal).Trim();
            if (!int.TryParse(raw, out int v) || v < 0)
            {
                RefreshOverlayState("请输入有效的非负整数钻石值", false);
                return;
            }
            RunOverlaySetCrystal(v, false);
        }

        private void BuildCombatTab()
        {
            AddSectionLabel("战斗状态开关");
            var tGrid = AddGrid(2);
            AddToggleButton(tGrid, "植物无敌", "plantInvincible");
            AddToggleButton(tGrid, "僵尸一击必杀", "oneHitKill");
            AddToggleButton(tGrid, "无限火力(6x攻速)", "unlimitedFire");
            AddToggleButton(tGrid, "不会失败(防进屋)", "noLose");
            AddToggleButton(tGrid, "全场僵尸定身", "freezeZombies");
            AddToggleButton(tGrid, "僵尸肢解特效", "dismemberEffect");
            AddToggleButton(tGrid, "僵尸无敌(我是僵尸)", "zombieInvincible");
            AddToggleButton(tGrid, "植物一击必杀(我是僵尸)", "oneHitKillPlant");
            AddToggleButton(tGrid, "僵尸狂暴加速(3x)", "zombieSpeed");
            AddToggleButton(tGrid, "大脑无敌", "brainInvincible");
            AddToggleButton(tGrid, "点击改血量", "clickEditHp");

            AddSectionLabel("战局一键操作");
            var aGrid = AddGrid(2);
            AddActionButton(aGrid, "秒杀全屏僵尸", () => RunOverlayAction("kill_zombies", 0));
            AddActionButton(aGrid, "清空敌方植物", () => RunOverlayAction("kill_plants", 0));
            AddActionButton(aGrid, "集体魅惑僵尸", () => RunOverlayAction("charm_zombies", 0));
            AddActionButton(aGrid, "清空僵尸护甲", () => RunOverlayAction("strip_zombie_armor", 0));
            AddActionButton(aGrid, "全场植物满血", () => RunOverlayAction("heal_plants", 0));
            AddActionButton(aGrid, "清除自定义血量规则", () => RunOverlayAction("clear_hp_rules", 0));
            AddActionButton(aGrid, "清除障碍(弹坑/墓碑)", () => RunOverlayAction("clear_obstacles", 0));
            AddActionButton(aGrid, "恢复小推车", () => RunOverlayAction("restore_mowers", 0));
            AddActionButton(aGrid, "移除小推车", () => RunOverlayAction("remove_mowers", 0));
            AddActionButton(aGrid, "重置大脑", () => RunOverlayAction("reset_brains", 0));
            AddActionButton(aGrid, "一键直接胜利", () => RunOverlayAction("instant_win", 0));
        }

        private void BuildWaveSpeedTab()
        {
            _accelSectionLabel = AddSectionLabel(GetAccelSectionText());

            var sliderRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            sliderRow.AddThemeConstantOverride("separation", 10);
            _contentBox.AddChild(sliderRow);

            _accelSlider = new HSlider
            {
                MinValue = 1.0,
                MaxValue = 8.0,
                Step = 0.1,
                Value = Math.Clamp(_snap.AccelSpeed, 1.0, 8.0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 34),
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            _accelSlider.DragStarted += () => { _draggingOverlayAccel = true; };
            _accelSlider.DragEnded += changed =>
            {
                _draggingOverlayAccel = false;
                if (changed && _accelSlider != null && GodotObject.IsInstanceValid(_accelSlider))
                {
                    RunOverlaySetAccelSpeed(_accelSlider.Value);
                }
            };
            _accelSlider.ValueChanged += val =>
            {
                if (_syncingOverlayUi) return;
                if (_accelValueLabel != null && GodotObject.IsInstanceValid(_accelValueLabel))
                {
                    _accelValueLabel.Text = val.ToString("F1", CultureInfo.InvariantCulture) + "x";
                }
                if (!_draggingOverlayAccel)
                {
                    RunOverlaySetAccelSpeed(val);
                }
            };
            sliderRow.AddChild(_accelSlider);

            _accelValueLabel = new Label
            {
                Text = _snap.AccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "x",
                CustomMinimumSize = new Vector2(54, 34),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            _accelValueLabel.AddThemeFontSizeOverride("font_size", 16);
            _accelValueLabel.AddThemeColorOverride("font_color", AccentColor.Lightened(0.25f));
            sliderRow.AddChild(_accelValueLabel);

            var spGrid = AddGrid(4);
            double[] speeds = { 1.5, 2.0, 2.5, 3.0, 4.0, 5.0, 6.0, 8.0 };
            for (int i = 0; i < speeds.Length; i++)
            {
                double sp = speeds[i];
                bool selected = Math.Abs(_snap.AccelSpeed - sp) < 0.05;
                var btn = new Button
                {
                    Text = sp.ToString("0.#", CultureInfo.InvariantCulture) + "x",
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0, 40),
                    FocusMode = Control.FocusModeEnum.None,
                    ClipText = true,
                    MouseFilter = Control.MouseFilterEnum.Pass
                };
                btn.AddThemeFontSizeOverride("font_size", 15);
                StylePresetSpeedButton(btn, selected);
                btn.Pressed += () =>
                {
                    if (ShouldIgnoreScrollTap()) return;
                    RunOverlaySetAccelSpeed(sp);
                };
                spGrid.AddChild(btn);
                _accelPresetButtons.Add((sp, btn));
            }

            AddSectionLabel("精准跳波与无尽轮数");
            var waveRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            waveRow.AddThemeConstantOverride("separation", 6);
            _contentBox.AddChild(waveRow);

            var lblW = new Label { Text = "目标波次", CustomMinimumSize = new Vector2(68, 38), VerticalAlignment = VerticalAlignment.Center };
            lblW.AddThemeFontSizeOverride("font_size", 14);
            waveRow.AddChild(lblW);

            var waveEdit = CreateNumberEdit(_draftWave, "波次", v => _draftWave = v, 70);
            waveRow.AddChild(waveEdit);

            var btnJumpWave = CreateInlineActionButton("跳至该波", true, () =>
            {
                if (!int.TryParse((waveEdit.Text ?? "").Trim(), out int w) || w < 1)
                {
                    RefreshOverlayState("请输入大于 0 的目标波次", false);
                    return;
                }
                RunOverlayAction("skip_to_wave", w);
            });
            btnJumpWave.CustomMinimumSize = new Vector2(88, 38);
            waveRow.AddChild(btnJumpWave);

            var lblR = new Label { Text = "无尽轮数", CustomMinimumSize = new Vector2(68, 38), VerticalAlignment = VerticalAlignment.Center };
            lblR.AddThemeFontSizeOverride("font_size", 14);
            waveRow.AddChild(lblR);

            var roundEdit = CreateNumberEdit(_draftRound, "轮数", v => _draftRound = v, 70);
            waveRow.AddChild(roundEdit);

            var btnJumpRound = CreateInlineActionButton("跳至该轮", true, () =>
            {
                if (!int.TryParse((roundEdit.Text ?? "").Trim(), out int r) || r < 1)
                {
                    RefreshOverlayState("请输入大于 0 的目标轮数", false);
                    return;
                }
                RunOverlayAction("set_survival_round", r);
            });
            btnJumpRound.CustomMinimumSize = new Vector2(88, 38);
            waveRow.AddChild(btnJumpRound);

            _survivalInfoLabel = AddHintLabel(GetSurvivalInfoText());

            AddSectionLabel("波次与小游戏开关");
            var tGrid = AddGrid(2);
            AddToggleButton(tGrid, "暂停波次计时", "wavePaused");
            AddToggleButton(tGrid, "禁止刷出僵尸", "noZombieSpawn");
            AddToggleButton(tGrid, "驱散迷雾", "clearFog");
            AddToggleButton(tGrid, "罐子透视", "vaseXray");
            AddToggleButton(tGrid, "传送带加速", "conveyorFast");
            AddToggleButton(tGrid, "锤子无冷却", "hammerFast");
            AddToggleButton(tGrid, "宝石迷阵免费", "gemFree");
            AddToggleButton(tGrid, "老虎机免费", "slotFree");

            AddSectionLabel("波次与小游戏操作");
            var aGrid = AddGrid(2);
            AddActionButton(aGrid, "跳过当前波等待", () => RunOverlayAction("skip_wave_wait", 0));
            AddActionButton(aGrid, "直达最终波", () => RunOverlayAction("skip_final_wave", 0));
            AddActionButton(aGrid, "一键全砸罐子", () => RunOverlayAction("break_all_vases", 0));
            AddActionButton(aGrid, "传送带立刻发牌", () => RunOverlayAction("conveyor_spawn", 0));
            AddActionButton(aGrid, "立刻掉落卡牌雨", () => RunOverlayAction("rain_spawn", 0));
            AddActionButton(aGrid, "观星一键补齐", () => RunOverlayAction("lookstar_finish", 0));
            AddActionButton(aGrid, "移除警戒红线", () => RunOverlayAction("clear_warning_line", 0));
            AddActionButton(aGrid, "传送门重随位置", () => RunOverlayAction("portal_change_pos", 0));
            AddActionButton(aGrid, "清除传送门", () => RunOverlayAction("portal_clear", 0));
            AddActionButton(aGrid, "宝石洗牌", () => RunOverlayAction("gem_shuffle", 0));
            AddActionButton(aGrid, "宝石一键补坑", () => RunOverlayAction("gem_fill_hole", 0));
            AddActionButton(aGrid, "宝石一键达标", () => RunOverlayAction("gem_complete", 0));
            AddActionButton(aGrid, "老虎机一键开转", () => RunOverlayAction("slot_spin", 0));
            AddActionButton(aGrid, "老虎机一键达标", () => RunOverlayAction("slot_complete", 0));
        }

        private void BuildGardenUnlockTab()
        {
            AddSectionLabel("禅境花园与智慧树");
            var gGrid = AddGrid(2);
            AddActionButton(gGrid, "花园消耗品全999", () => RunOverlayAction("garden_max_supplies", 0));
            AddActionButton(gGrid, "解锁全花园升级与蜗牛", () => RunOverlayAction("garden_unlock_all", 0));
            AddActionButton(gGrid, "全植物一键成熟收币", () => RunOverlayAction("garden_care_all", 0));

            var treeRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            treeRow.AddThemeConstantOverride("separation", 6);
            _contentBox.AddChild(treeRow);

            var lblT = new Label { Text = "智慧树高度", CustomMinimumSize = new Vector2(82, 38), VerticalAlignment = VerticalAlignment.Center };
            lblT.AddThemeFontSizeOverride("font_size", 14);
            treeRow.AddChild(lblT);

            var treeEdit = CreateNumberEdit(_draftTreeHeight, "英尺", v => _draftTreeHeight = v, 86);
            treeRow.AddChild(treeEdit);

            var btnT100 = CreateInlineActionButton("100英尺", false, () =>
            {
                _draftTreeHeight = "100";
                treeEdit.Text = "100";
                RunOverlayAction("garden_set_tree_height", 100);
            });
            btnT100.CustomMinimumSize = new Vector2(76, 38);
            treeRow.AddChild(btnT100);

            var btnT1000 = CreateInlineActionButton("1000英尺", false, () =>
            {
                _draftTreeHeight = "1000";
                treeEdit.Text = "1000";
                RunOverlayAction("garden_set_tree_height", 1000);
            });
            btnT1000.CustomMinimumSize = new Vector2(82, 38);
            treeRow.AddChild(btnT1000);

            var btnTApply = CreateInlineActionButton("应用", true, () =>
            {
                if (!int.TryParse((treeEdit.Text ?? "").Trim(), out int h) || h < 0)
                {
                    RefreshOverlayState("请输入有效的非负整数智慧树高度", false);
                    return;
                }
                RunOverlayAction("garden_set_tree_height", h);
            });
            btnTApply.CustomMinimumSize = new Vector2(64, 38);
            treeRow.AddChild(btnTApply);

            AddSectionLabel("临时开关（关闭或还原即恢复）");
            var tGrid = AddGrid(2);
            AddToggleButton(tGrid, "临时解锁全关卡", "openAllLevel");
            AddToggleButton(tGrid, "临时解锁全图鉴", "openAllCustom");
            AddToggleButton(tGrid, "开启手套", "openGlove");
            AddToggleButton(tGrid, "游戏内置调试面板", "debugPanel");

            AddSectionLabel("存档备份与永久写入（写入前建议先备份）");
            _backupInfoLabel = AddHintLabel(GetLatestBackupSummaryText());

            var bGrid = AddGrid(2);
            AddActionButton(bGrid, "一键备份存档", RunBackupSave);
            AddActionButton(bGrid, "恢复最近备份", RequestRestoreLatestBackup);

            var pGrid = AddGrid(2);
            AddActionButton(pGrid, "永久解锁手套", () => ConfirmPermanentAction("永久解锁手套", "将把「手套」特性永久写入本地存档，确定继续吗？", "unlock_glove_save"));
            AddActionButton(pGrid, "永久解锁全特性", () => ConfirmPermanentAction("永久解锁全特性", "将把全部全局特性永久写入本地存档（不可自动撤销），建议先点「一键备份存档」。确定继续吗？", "unlock_all_features_save"));
            AddActionButton(pGrid, "永久解锁全关卡", () => ConfirmPermanentAction("永久解锁全关卡", "将把全部关卡标记为已完成并写入存档（不可自动撤销），建议先备份存档。确定继续吗？", "unlock_all_levels_save"));
            AddActionButton(pGrid, "永久解锁全卡牌", () => ConfirmPermanentAction("永久解锁全卡牌", "将把全部植物与道具卡牌永久解锁并写入存档，建议先备份存档。确定继续吗？", "unlock_all_packets_save"));
            AddActionButton(pGrid, "跳过全部教程", () => ConfirmPermanentAction("跳过全部教程", "将把全部新手教程标记为已完成并写入存档，确定继续吗？", "skip_all_tutorials_save"));
            AddActionButton(pGrid, "全部功能一键还原", RunResetAll);
        }

        private LineEdit CreateNumberEdit(string initial, string placeholder, Action<string> onChanged, float minWidth)
        {
            var edit = new LineEdit
            {
                Text = initial,
                PlaceholderText = placeholder,
                CustomMinimumSize = new Vector2(minWidth, 38),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number
            };
            edit.AddThemeFontSizeOverride("font_size", 14);
            edit.AddThemeStyleboxOverride("normal", MakeBox(new Color(0.11f, 0.15f, 0.13f, 0.98f), new Color(0.26f, 0.36f, 0.31f, 0.85f), 6, 1, 8, 4));
            edit.AddThemeStyleboxOverride("focus", MakeBox(new Color(0.13f, 0.18f, 0.16f, 0.98f), AccentColor, 6, 1, 8, 4));
            edit.AddThemeColorOverride("font_color", Colors.White);
            edit.TextChanged += txt => onChanged(txt ?? "");
            return edit;
        }

        private Label AddSectionLabel(string text)
        {
            var lbl = new Label { Text = text };
            lbl.AddThemeFontSizeOverride("font_size", 14);
            lbl.AddThemeColorOverride("font_color", _zombieTheme ? new Color(0.82f, 0.72f, 0.96f) : new Color(0.65f, 0.86f, 0.74f));
            _contentBox.AddChild(lbl);
            return lbl;
        }

        private Label AddHintLabel(string text)
        {
            var lbl = new Label
            {
                Text = text,
                CustomMinimumSize = new Vector2(220, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            lbl.AddThemeFontSizeOverride("font_size", 13);
            lbl.AddThemeColorOverride("font_color", new Color(0.72f, 0.80f, 0.76f));
            _contentBox.AddChild(lbl);
            return lbl;
        }

        private GridContainer AddGrid(int columns)
        {
            var grid = new GridContainer
            {
                Columns = columns,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
            _contentBox.AddChild(grid);
            return grid;
        }

        private bool ShouldIgnoreScrollTap()
        {
            return _isScrolling || (Time.GetTicksMsec() - _lastScrollEndMsec < 180);
        }

        private void AddToggleButton(GridContainer grid, string label, string toggleKey)
        {
            bool isOn = _snap.GetToggle(toggleKey);
            var btn = new Button
            {
                Text = (isOn ? "● " : "○ ") + label,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 44),
                FocusMode = Control.FocusModeEnum.None,
                ClipText = true,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            btn.AddThemeFontSizeOverride("font_size", 14);
            StyleToggleButton(btn, isOn);
            btn.Pressed += () =>
            {
                if (ShouldIgnoreScrollTap()) return;
                bool next = !_snap.GetToggle(toggleKey);
                string msg = ApplyToggle(toggleKey, next);
                RefreshOverlayState(msg, false);
            };
            grid.AddChild(btn);
            _toggleButtonMap[toggleKey] = btn;
        }

        private Button AddActionButton(GridContainer grid, string label, Action onPress)
        {
            var btn = new Button
            {
                Text = label,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(0, 42),
                FocusMode = Control.FocusModeEnum.None,
                ClipText = true,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            btn.AddThemeFontSizeOverride("font_size", 14);
            ApplyButtonStyle(btn, new Color(0.15f, 0.21f, 0.19f, 0.96f), new Color(0.28f, 0.38f, 0.34f, 0.85f), new Color(0.92f, 0.96f, 0.94f));
            btn.Pressed += () =>
            {
                if (ShouldIgnoreScrollTap()) return;
                try { onPress(); }
                catch (Exception ex) { RefreshOverlayState("执行失败: " + ex.Message, false); }
            };
            grid.AddChild(btn);
            return btn;
        }

        private Button CreateInlineActionButton(string label, bool accent, Action onPress)
        {
            var btn = new Button
            {
                Text = label,
                FocusMode = Control.FocusModeEnum.None,
                ClipText = true,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            btn.AddThemeFontSizeOverride("font_size", 13);
            if (accent)
            {
                ApplyButtonStyle(btn, AccentColor, AccentColor.Lightened(0.20f), Colors.White, 6, 4);
            }
            else
            {
                ApplyButtonStyle(btn, new Color(0.15f, 0.21f, 0.19f, 0.96f), new Color(0.28f, 0.38f, 0.34f, 0.85f), new Color(0.92f, 0.96f, 0.94f), 6, 4);
            }
            btn.Pressed += () =>
            {
                if (ShouldIgnoreScrollTap()) return;
                try { onPress(); }
                catch (Exception ex) { RefreshOverlayState("执行失败: " + ex.Message, false); }
            };
            return btn;
        }

        private Button CreateCompactButton(string text, Color bg, Action onPress)
        {
            var btn = new Button
            {
                Text = text,
                FocusMode = Control.FocusModeEnum.None
            };
            btn.AddThemeFontSizeOverride("font_size", 16);
            ApplyButtonStyle(btn, bg, bg.Lightened(0.22f), Colors.White);
            btn.Pressed += () =>
            {
                try { onPress(); }
                catch { }
            };
            return btn;
        }

        private void SyncToggleButtonVisuals()
        {
            foreach (var kv in _toggleButtonMap)
            {
                var btn = kv.Value;
                if (btn == null || !GodotObject.IsInstanceValid(btn)) continue;
                bool isOn = _snap.GetToggle(kv.Key);
                string raw = btn.Text ?? "";
                if (raw.StartsWith("● ") || raw.StartsWith("○ "))
                {
                    raw = raw.Substring(2);
                }
                btn.Text = (isOn ? "● " : "○ ") + raw;
                StyleToggleButton(btn, isOn);
            }
        }

        private void SyncDynamicTabVisuals()
        {
            if (_shovelButton != null && GodotObject.IsInstanceValid(_shovelButton))
            {
                _shovelButton.Text = GetShovelButtonText();
            }
            if (_accelSectionLabel != null && GodotObject.IsInstanceValid(_accelSectionLabel))
            {
                _accelSectionLabel.Text = GetAccelSectionText();
            }
            if (_accelValueLabel != null && GodotObject.IsInstanceValid(_accelValueLabel) && !_draggingOverlayAccel)
            {
                _accelValueLabel.Text = _snap.AccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "x";
            }
            if (_accelSlider != null && GodotObject.IsInstanceValid(_accelSlider) && !_draggingOverlayAccel)
            {
                _syncingOverlayUi = true;
                try { _accelSlider.Value = Math.Clamp(_snap.AccelSpeed, 1.0, 8.0); }
                finally { _syncingOverlayUi = false; }
            }
            for (int i = 0; i < _accelPresetButtons.Count; i++)
            {
                var item = _accelPresetButtons[i];
                if (item.Btn != null && GodotObject.IsInstanceValid(item.Btn))
                {
                    StylePresetSpeedButton(item.Btn, Math.Abs(_snap.AccelSpeed - item.Speed) < 0.05);
                }
            }
            if (_survivalInfoLabel != null && GodotObject.IsInstanceValid(_survivalInfoLabel))
            {
                _survivalInfoLabel.Text = GetSurvivalInfoText();
            }
            if (_backupInfoLabel != null && GodotObject.IsInstanceValid(_backupInfoLabel))
            {
                _backupInfoLabel.Text = GetLatestBackupSummaryText();
            }
        }

        private string GetShovelButtonText()
        {
            return string.IsNullOrEmpty(_snap.CurrentShovel) ? "选择特效铲子" : ("铲子: " + _snap.CurrentShovel);
        }

        private string GetAccelSectionText()
        {
            string accelState = _snap.InGameAccelOn ? "已开启" : "未开启";
            return $"内置「加速」倍率 (预设: {_snap.AccelSpeed:F1}x · 内置加速: {accelState})";
        }

        private string GetSurvivalInfoText()
        {
            return _snap.IsSurvival
                ? ("当前无尽/生存模式 · 第 " + _snap.SurvivalRound + " 轮（跳轮后下一大波生效）")
                : "提示：进入无尽 / 生存模式后可直接输入目标轮数跳转";
        }

        private void StylePresetSpeedButton(Button btn, bool selected)
        {
            if (selected)
            {
                ApplyButtonStyle(btn, AccentColor, AccentColor.Lightened(0.22f), Colors.White);
            }
            else
            {
                ApplyButtonStyle(btn, new Color(0.15f, 0.21f, 0.19f, 0.96f), new Color(0.28f, 0.38f, 0.34f, 0.85f), new Color(0.92f, 0.96f, 0.94f));
            }
        }

        private void StyleToggleButton(Button btn, bool isOn)
        {
            if (isOn)
            {
                ApplyButtonStyle(btn, AccentColor, AccentColor.Lightened(0.22f), Colors.White);
            }
            else
            {
                ApplyButtonStyle(btn, new Color(0.12f, 0.16f, 0.14f, 0.95f), new Color(0.24f, 0.30f, 0.27f, 0.75f), new Color(0.82f, 0.88f, 0.84f));
            }
        }

        private void TriggerInGamePacketPicker()
        {
            bool hadFreeze = _overlayFrozeGame;
            ReleaseOverlayFreeze();
            string msg = ExecuteAction("open_packet_picker", 0);
            if (_midBattlePickerActive)
            {
                SetPanelVisible(false);
                _lastToast = msg;
            }
            else
            {
                if (hadFreeze) ApplyOverlayFreeze();
                RefreshOverlayState(msg, false);
            }
        }

        private void RunResetAll()
        {
            string msg = ExecuteAction("reset_all", 0);
            SaveMobilePreferences();
            _inputsSyncedFromGame = false;
            RefreshOverlayState(msg, true);
            if (_sunEdit != null && GodotObject.IsInstanceValid(_sunEdit)) _sunEdit.Text = _draftSun;
            if (_coinEdit != null && GodotObject.IsInstanceValid(_coinEdit)) _coinEdit.Text = _draftCoin;
            if (_crystalEdit != null && GodotObject.IsInstanceValid(_crystalEdit)) _crystalEdit.Text = _draftCrystal;
        }

        private void RunOverlayAction(string actionName, int val)
        {
            string msg = ExecuteAction(actionName, val);
            RefreshOverlayState(msg, false);
        }

        private void RunOverlaySetSun(long val, bool isDelta)
        {
            string msg = SetSunValue(val, isDelta);
            RefreshOverlayState(msg, false);
            if (_snap.Sun >= 0)
            {
                _draftSun = _snap.Sun.ToString(CultureInfo.InvariantCulture);
                if (_sunEdit != null && GodotObject.IsInstanceValid(_sunEdit)) _sunEdit.Text = _draftSun;
            }
        }

        private void RunOverlaySetCoin(long val, bool isDelta)
        {
            string msg = SetCoinValue(val, isDelta);
            RefreshOverlayState(msg, false);
            if (_snap.Coin >= 0)
            {
                _draftCoin = _snap.Coin.ToString(CultureInfo.InvariantCulture);
                if (_coinEdit != null && GodotObject.IsInstanceValid(_coinEdit)) _coinEdit.Text = _draftCoin;
            }
        }

        private void RunOverlaySetCrystal(int val, bool isDelta)
        {
            string msg = SetCrystalValue(val, isDelta);
            RefreshOverlayState(msg, false);
            if (_snap.Crystal >= 0)
            {
                _draftCrystal = _snap.Crystal.ToString(CultureInfo.InvariantCulture);
                if (_crystalEdit != null && GodotObject.IsInstanceValid(_crystalEdit)) _crystalEdit.Text = _draftCrystal;
            }
        }

        private void RunOverlaySetAccelSpeed(double speed)
        {
            EnsureAccelBoxHooked();
            _customAccelSpeed = Math.Clamp(Math.Round(speed * 10.0) / 10.0, 0.5, 10.0);
            SaveMobilePreferences();
            var lc = GetActiveLevelControl();
            bool accelOn = lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X) && lc.checkBox2X.ButtonPressed;
            if (accelOn)
            {
                ApplyCustomAccelSpeed(lc);
                RefreshOverlayState("已将游戏内置「加速」倍率实时调整为 " + _customAccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "x（已记住偏好）", false);
            }
            else
            {
                RefreshOverlayState("已设置默认加速倍率为 " + _customAccelSpeed.ToString("F1", CultureInfo.InvariantCulture) + "x（已记住偏好，开启游戏内加速后生效）", false);
            }
        }

        // ==================== Inline Modals (Confirm & Shovel Picker) ====================

        private void ClearModalContent()
        {
            if (_modalBodyBox != null && GodotObject.IsInstanceValid(_modalBodyBox))
            {
                foreach (Node c in _modalBodyBox.GetChildren())
                {
                    _modalBodyBox.RemoveChild(c);
                    c.QueueFree();
                }
            }
            if (_modalActionsRow != null && GodotObject.IsInstanceValid(_modalActionsRow))
            {
                foreach (Node c in _modalActionsRow.GetChildren())
                {
                    _modalActionsRow.RemoveChild(c);
                    c.QueueFree();
                }
            }
        }

        private bool IsInlineModalVisible()
        {
            return _modalCard != null && GodotObject.IsInstanceValid(_modalCard) && _modalCard.Visible;
        }

        private void HideInlineModal()
        {
            if (_modalBackdrop != null && GodotObject.IsInstanceValid(_modalBackdrop)) _modalBackdrop.Visible = false;
            if (_modalCard != null && GodotObject.IsInstanceValid(_modalCard)) _modalCard.Visible = false;
            ClearModalContent();
            if (_fabContainer != null && GodotObject.IsInstanceValid(_fabContainer))
            {
                _fabContainer.Visible = !_panelVisible;
            }
            if (_modalFrozeGame)
            {
                _modalFrozeGame = false;
                if (!_panelVisible)
                {
                    ReleaseOverlayFreeze();
                }
            }
        }

        private void ShowUnitHpEditorModal(TowerDefenseCharacter targetChar)
        {
            if (targetChar == null || !GodotObject.IsInstanceValid(targetChar) || targetChar.die || targetChar.isDestroy) return;
            var inst = targetChar.instance;
            if (inst == null || !GodotObject.IsInstanceValid(inst)) return;
            if (_modalBackdrop == null || _modalCard == null) return;

            ClearModalContent();
            if (!_panelVisible && !_overlayFrozeGame)
            {
                ApplyOverlayFreeze();
                _modalFrozeGame = _overlayFrozeGame;
            }
            if (_fabContainer != null && GodotObject.IsInstanceValid(_fabContainer))
            {
                _fabContainer.Visible = false;
            }
            UpdateOverlayLayout(true);

            bool isPlant = targetChar is TowerDefensePlant;
            string typeKey = GetCharacterHpRuleKey(targetChar);
            string displayName = GetCharacterDisplayName(targetChar, typeKey);
            double curHp = Math.Max(0.0, inst.hitpoints);
            double maxHp = inst.hitpointsSave > 0.0 ? inst.hitpointsSave : Math.Max(1.0, targetChar.GetTotalHitPoint());

            double armorCur = 0.0;
            double armorMax = 0.0;
            try
            {
                if (inst.armorList != null)
                {
                    for (int i = 0; i < inst.armorList.Count; i++)
                    {
                        var arm = inst.armorList[i];
                        if (arm == null || !GodotObject.IsInstanceValid(arm) || arm.isRemove) continue;
                        armorCur += Math.Max(0.0, arm.hitPoints);
                        armorMax += Math.Max(0.0, arm.hitpointsSave > 0.0 ? arm.hitpointsSave : arm.damagePointBase);
                    }
                }
            }
            catch { }

            string ruleSummary = GetActiveHpRuleSummary(typeKey);
            string posStr = $"第 {targetChar.gridPos.Y + 1} 行 第 {targetChar.gridPos.X + 1} 列";
            string armorStr = armorMax > 0.0 ? $"  |  护甲: {FormatHpValue(armorCur)}/{FormatHpValue(armorMax)}" : "";
            string bodyText = $"{posStr}  |  当前本体: {FormatHpValue(curHp)} / {FormatHpValue(maxHp)}{armorStr}";
            if (!string.IsNullOrEmpty(ruleSummary))
            {
                bodyText += "\n" + ruleSummary;
            }

            _modalTitleLabel.Text = (isPlant ? "植物" : "僵尸") + "血量修改 · " + displayName;
            _modalBodyLabel.Visible = true;
            _modalBodyLabel.Text = bodyText;

            var scroll = new ScrollContainer
            {
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
                ScrollDeadzone = 16,
                FollowFocus = false
            };
            _modalBodyBox.AddChild(scroll);
            StyleScrollBar(scroll.GetVScrollBar());

            var innerMargin = new MarginContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            innerMargin.AddThemeConstantOverride("margin_right", 6);
            innerMargin.AddThemeConstantOverride("margin_bottom", 6);
            scroll.AddChild(innerMargin);

            var vbox = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            vbox.AddThemeConstantOverride("separation", 8);
            innerMargin.AddChild(vbox);

            string draftMax = FormatHpValue(maxHp);
            string draftCur = FormatHpValue(curHp);

            // Row 1: Max HP
            var maxRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            maxRow.AddThemeConstantOverride("separation", 6);
            vbox.AddChild(maxRow);

            var lblMax = new Label { Text = "血量上限", CustomMinimumSize = new Vector2(68, 38), VerticalAlignment = VerticalAlignment.Center };
            lblMax.AddThemeFontSizeOverride("font_size", 14);
            lblMax.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 0.90f));
            maxRow.AddChild(lblMax);

            var maxEdit = CreateNumberEdit(draftMax, "输入上限", v => draftMax = v, 90);
            maxRow.AddChild(maxEdit);

            var btnMul10 = CreateInlineActionButton("×10", false, () =>
            {
                if (double.TryParse((maxEdit.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0)
                {
                    string s = FormatHpValue(Math.Min(1e9, v * 10.0));
                    draftMax = s;
                    maxEdit.Text = s;
                }
            });
            btnMul10.CustomMinimumSize = new Vector2(54, 38);
            maxRow.AddChild(btnMul10);

            var btnMax99999 = CreateInlineActionButton("99999", false, () =>
            {
                draftMax = "99999";
                maxEdit.Text = "99999";
            });
            btnMax99999.CustomMinimumSize = new Vector2(64, 38);
            maxRow.AddChild(btnMax99999);

            // Row 2: Current HP
            var curRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            curRow.AddThemeConstantOverride("separation", 6);
            vbox.AddChild(curRow);

            var lblCur = new Label { Text = "当前血量", CustomMinimumSize = new Vector2(68, 38), VerticalAlignment = VerticalAlignment.Center };
            lblCur.AddThemeFontSizeOverride("font_size", 14);
            lblCur.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 0.90f));
            curRow.AddChild(lblCur);

            var curEdit = CreateNumberEdit(draftCur, "输入当前", v => draftCur = v, 90);
            curRow.AddChild(curEdit);

            var btnSyncMax = CreateInlineActionButton("=上限", false, () =>
            {
                string s = (maxEdit.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(s))
                {
                    draftCur = s;
                    curEdit.Text = s;
                }
            });
            btnSyncMax.CustomMinimumSize = new Vector2(58, 38);
            curRow.AddChild(btnSyncMax);

            var btnOne = CreateInlineActionButton("1血", false, () =>
            {
                draftCur = "1";
                curEdit.Text = "1";
            });
            btnOne.CustomMinimumSize = new Vector2(54, 38);
            curRow.AddChild(btnOne);

            var hintLbl = new Label
            {
                Text = "说明：若选择「仅当局全部同类型」或「以后都用这个血量」，其他及后续出现的同类型单位将直接沿用「血量上限」的数值。",
                CustomMinimumSize = new Vector2(220, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            hintLbl.AddThemeFontSizeOverride("font_size", 12);
            hintLbl.AddThemeColorOverride("font_color", new Color(0.72f, 0.80f, 0.76f));
            vbox.AddChild(hintLbl);

            void TryApplyScope(int scopeMode)
            {
                string rawMax = (maxEdit.Text ?? draftMax ?? "").Trim();
                string rawCur = (curEdit.Text ?? draftCur ?? "").Trim();
                if (!double.TryParse(rawMax, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedMax) || parsedMax < 1.0 || double.IsNaN(parsedMax) || double.IsInfinity(parsedMax))
                {
                    _modalBodyLabel.Text = "请输入有效的血量上限（至少为 1）";
                    return;
                }
                if (!double.TryParse(rawCur, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedCur) || parsedCur < 0.0 || double.IsNaN(parsedCur) || double.IsInfinity(parsedCur))
                {
                    _modalBodyLabel.Text = "请输入有效的当前血量（至少为 0）";
                    return;
                }

                string msg = ApplyUnitHpModification(targetChar, parsedMax, parsedCur, scopeMode);
                HideInlineModal();
                _lastToast = msg;
                if (_toastLabel != null && GodotObject.IsInstanceValid(_toastLabel))
                {
                    _toastLabel.Text = msg;
                }
            }

            var scopeGrid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            scopeGrid.AddThemeConstantOverride("h_separation", 8);
            scopeGrid.AddThemeConstantOverride("v_separation", 8);
            vbox.AddChild(scopeGrid);

            var btnSingle = CreateCompactButton("仅改当前这一个", new Color(0.18f, 0.25f, 0.22f), () => TryApplyScope(0));
            btnSingle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            btnSingle.CustomMinimumSize = new Vector2(0, 40);
            btnSingle.AddThemeFontSizeOverride("font_size", 13);
            scopeGrid.AddChild(btnSingle);

            var btnMatch = CreateCompactButton("仅当局全部同类型", new Color(0.20f, 0.34f, 0.28f), () => TryApplyScope(1));
            btnMatch.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            btnMatch.CustomMinimumSize = new Vector2(0, 40);
            btnMatch.AddThemeFontSizeOverride("font_size", 13);
            scopeGrid.AddChild(btnMatch);

            var btnGlobal = CreateCompactButton("以后这个" + (isPlant ? "植物" : "僵尸") + "都用此血量上限", AccentColor, () => TryApplyScope(2));
            btnGlobal.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            btnGlobal.CustomMinimumSize = new Vector2(0, 42);
            btnGlobal.AddThemeFontSizeOverride("font_size", 14);
            vbox.AddChild(btnGlobal);

            if (!string.IsNullOrEmpty(ruleSummary))
            {
                var btnClearRule = CreateCompactButton("取消该类型已保存的血量规则", new Color(0.38f, 0.22f, 0.22f), () =>
                {
                    ClearHpRuleForType(typeKey);
                    HideInlineModal();
                    _lastToast = $"已取消「{displayName}」的血量规则（后续新生成恢复默认）";
                    if (_toastLabel != null && GodotObject.IsInstanceValid(_toastLabel))
                    {
                        _toastLabel.Text = _lastToast;
                    }
                });
                btnClearRule.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                btnClearRule.CustomMinimumSize = new Vector2(0, 38);
                btnClearRule.AddThemeFontSizeOverride("font_size", 13);
                vbox.AddChild(btnClearRule);
            }

            var cancelBtn = CreateCompactButton("取消", new Color(0.18f, 0.22f, 0.20f), HideInlineModal);
            cancelBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            cancelBtn.CustomMinimumSize = new Vector2(0, 40);
            _modalActionsRow.AddChild(cancelBtn);

            _modalBackdrop.Visible = true;
            _modalCard.Visible = true;
            ScheduleOverlayBoundsSync();
        }

        // ==================== Conveyor Picker Floating Bar ====================

        private void EnsureConveyorPickerBarCreated()
        {
            if (_overlayRoot == null || !GodotObject.IsInstanceValid(_overlayRoot)) return;
            if (_conveyorPickerBar != null && GodotObject.IsInstanceValid(_conveyorPickerBar)) return;

            _conveyorPickerBar = new PanelContainer
            {
                Name = "ConveyorPickerBar",
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _conveyorPickerBar.AddThemeStyleboxOverride("panel", MakeBox(PanelBgColor, AccentColor, 10, 2, 12, 8));
            _overlayRoot.AddChild(_conveyorPickerBar);

            var hbox = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            hbox.AddThemeConstantOverride("separation", 8);
            _conveyorPickerBar.AddChild(hbox);

            _conveyorPickerBarLabel = new Label
            {
                Text = "传送带选卡（已选 0 张）：点击卡牌可连选或重复选择",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            _conveyorPickerBarLabel.AddThemeFontSizeOverride("font_size", 13);
            _conveyorPickerBarLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.97f, 0.94f));
            hbox.AddChild(_conveyorPickerBarLabel);

            var undoBtn = CreateCompactButton("撤销", new Color(0.24f, 0.28f, 0.26f), () =>
            {
                if (_conveyorPickedQueue.Count > 0)
                {
                    _conveyorPickedQueue.RemoveAt(_conveyorPickedQueue.Count - 1);
                    UpdateConveyorPickerBarUI();
                }
            });
            undoBtn.CustomMinimumSize = new Vector2(56, 36);
            undoBtn.AddThemeFontSizeOverride("font_size", 13);
            hbox.AddChild(undoBtn);

            var clearBtn = CreateCompactButton("清空", new Color(0.32f, 0.22f, 0.22f), () =>
            {
                _conveyorPickedQueue.Clear();
                UpdateConveyorPickerBarUI();
            });
            clearBtn.CustomMinimumSize = new Vector2(56, 36);
            clearBtn.AddThemeFontSizeOverride("font_size", 13);
            hbox.AddChild(clearBtn);

            var cancelBtn = CreateCompactButton("关闭", new Color(0.20f, 0.22f, 0.25f), () =>
            {
                _conveyorPickedQueue.Clear();
                CloseInGamePacketPicker(true);
            });
            cancelBtn.CustomMinimumSize = new Vector2(56, 36);
            cancelBtn.AddThemeFontSizeOverride("font_size", 13);
            hbox.AddChild(cancelBtn);
        }

        private void ShowConveyorPickerBarUI(bool mobilePreset)
        {
            EnsureConveyorPickerBarCreated();
            _conveyorPickerBarMobile = mobilePreset;
            if (_conveyorPickerBar == null || !GodotObject.IsInstanceValid(_conveyorPickerBar)) return;
            _conveyorPickerBar.AddThemeStyleboxOverride("panel", MakeBox(PanelBgColor, AccentColor, 10, 2, 12, 8));
            _conveyorPickerBar.Visible = true;
            UpdateConveyorPickerBarUI();
            LayoutConveyorPickerBar(GetOverlayViewportSize());
        }

        private void HideConveyorPickerBarUI()
        {
            if (_conveyorPickerBar != null && GodotObject.IsInstanceValid(_conveyorPickerBar))
            {
                _conveyorPickerBar.Visible = false;
            }
        }

        private void LayoutConveyorPickerBar(Vector2 vp)
        {
            if (_conveyorPickerBar == null || !GodotObject.IsInstanceValid(_conveyorPickerBar) || !_conveyorPickerBar.Visible) return;
            float barW = _conveyorPickerBarMobile
                ? Math.Clamp(vp.X - 440f, 320f, 560f)
                : Math.Clamp(vp.X * 0.44f, 340f, 520f);
            barW = Math.Min(barW, Math.Max(260f, vp.X - 24f));
            float bx = _conveyorPickerBarMobile
                ? Math.Clamp(210f, 12f, Math.Max(12f, vp.X - barW - 12f))
                : Math.Max(12f, vp.X - barW - 14f);
            float by = _conveyorPickerBarMobile ? 10f : 12f;
            _conveyorPickerBar.CustomMinimumSize = new Vector2(barW, 50f);
            _conveyorPickerBar.Size = new Vector2(barW, 50f);
            _conveyorPickerBar.Position = new Vector2(bx, by);
        }

        private void UpdateConveyorPickerBarUI()
        {
            if (_conveyorPickerBarLabel == null || !GodotObject.IsInstanceValid(_conveyorPickerBarLabel)) return;
            if (_conveyorPickedQueue.Count == 0)
            {
                _conveyorPickerBarLabel.Text = "传送带选卡（已选 0 张）：点击下方卡牌可连选或重复选择，选好点「一起摇滚吧」";
                return;
            }

            var counts = new List<(string Name, int Count)>();
            var idxMap = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _conveyorPickedQueue.Count; i++)
            {
                string nm = _conveyorPickedQueue[i].DisplayName;
                if (idxMap.TryGetValue(nm, out int idx))
                {
                    counts[idx] = (nm, counts[idx].Count + 1);
                }
                else
                {
                    idxMap[nm] = counts.Count;
                    counts.Add((nm, 1));
                }
            }

            var parts = new List<string>();
            int maxShow = 6;
            for (int i = 0; i < counts.Count && i < maxShow; i++)
            {
                parts.Add(counts[i].Count > 1 ? (counts[i].Name + "×" + counts[i].Count) : counts[i].Name);
            }
            string summary = string.Join("、", parts);
            if (counts.Count > maxShow)
            {
                summary += $" 等{counts.Count}种";
            }
            _conveyorPickerBarLabel.Text = $"传送带待添加（共 {_conveyorPickedQueue.Count} 张）：{summary}";
        }

        private void ShowConfirmModal(string title, string body, string confirmText, Action onConfirm)
        {
            if (_modalBackdrop == null || _modalCard == null) return;
            ClearModalContent();
            UpdateOverlayLayout(true);

            _modalTitleLabel.Text = title;
            _modalBodyLabel.Visible = true;
            _modalBodyLabel.Text = body;

            var cancelBtn = CreateCompactButton("取消", new Color(0.18f, 0.22f, 0.20f), HideInlineModal);
            cancelBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            cancelBtn.CustomMinimumSize = new Vector2(0, 42);
            _modalActionsRow.AddChild(cancelBtn);

            var okBtn = CreateCompactButton(confirmText, new Color(0.58f, 0.20f, 0.22f), () =>
            {
                HideInlineModal();
                onConfirm();
            });
            okBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            okBtn.CustomMinimumSize = new Vector2(0, 42);
            _modalActionsRow.AddChild(okBtn);

            _modalBackdrop.Visible = true;
            _modalCard.Visible = true;
            ScheduleOverlayBoundsSync();
        }

        private void ConfirmPermanentAction(string title, string body, string actionName)
        {
            ShowConfirmModal(title, body, "确认写入", () => RunOverlayAction(actionName, 0));
        }

        private void ShowShovelPickerModal()
        {
            if (_snap.Shovels.Count == 0)
            {
                RefreshOverlayState("当前暂无可切换的特效铲子列表", false);
                return;
            }
            if (_modalBackdrop == null || _modalCard == null) return;
            ClearModalContent();
            UpdateOverlayLayout(true);

            _modalTitleLabel.Text = "选择特效铲子";
            _modalBodyLabel.Visible = !string.IsNullOrEmpty(_snap.CurrentShovel);
            _modalBodyLabel.Text = string.IsNullOrEmpty(_snap.CurrentShovel) ? "" : ("当前使用：" + _snap.CurrentShovel);

            bool modalScrolling = false;
            ulong modalScrollEndMsec = 0;

            var scroll = new ScrollContainer
            {
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
                VerticalScrollMode = ScrollContainer.ScrollMode.Auto,
                ScrollDeadzone = 16,
                FollowFocus = false
            };
            scroll.ScrollStarted += () => { modalScrolling = true; };
            scroll.ScrollEnded += () => { modalScrolling = false; modalScrollEndMsec = Time.GetTicksMsec(); };
            _modalBodyBox.AddChild(scroll);
            StyleScrollBar(scroll.GetVScrollBar());

            var gridMargin = new MarginContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            gridMargin.AddThemeConstantOverride("margin_right", 8);
            gridMargin.AddThemeConstantOverride("margin_bottom", 8);
            scroll.AddChild(gridMargin);

            var grid = new GridContainer
            {
                Columns = 2,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                MouseFilter = Control.MouseFilterEnum.Pass
            };
            grid.AddThemeConstantOverride("h_separation", 8);
            grid.AddThemeConstantOverride("v_separation", 8);
            gridMargin.AddChild(grid);

            for (int i = 0; i < _snap.Shovels.Count; i++)
            {
                string name = _snap.Shovels[i];
                bool active = string.Equals(name, _snap.CurrentShovel, StringComparison.OrdinalIgnoreCase);
                var btn = new Button
                {
                    Text = (active ? "● " : "") + name,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    CustomMinimumSize = new Vector2(0, 42),
                    FocusMode = Control.FocusModeEnum.None,
                    ClipText = true,
                    MouseFilter = Control.MouseFilterEnum.Pass
                };
                btn.AddThemeFontSizeOverride("font_size", 14);
                if (active)
                {
                    ApplyButtonStyle(btn, AccentColor, AccentColor.Lightened(0.22f), Colors.White);
                }
                else
                {
                    ApplyButtonStyle(btn, new Color(0.15f, 0.21f, 0.19f, 0.96f), new Color(0.28f, 0.38f, 0.34f, 0.85f), new Color(0.92f, 0.96f, 0.94f));
                }
                string captured = name;
                btn.Pressed += () =>
                {
                    if (modalScrolling || (Time.GetTicksMsec() - modalScrollEndMsec < 180)) return;
                    HideInlineModal();
                    string msg = SetShovelByName(captured);
                    RefreshOverlayState(msg, false);
                };
                grid.AddChild(btn);
            }

            var closeBtn = CreateCompactButton("关闭", new Color(0.18f, 0.22f, 0.20f), HideInlineModal);
            closeBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            closeBtn.CustomMinimumSize = new Vector2(0, 42);
            _modalActionsRow.AddChild(closeBtn);

            _modalBackdrop.Visible = true;
            _modalCard.Visible = true;
            ScheduleOverlayBoundsSync();
        }

        // ==================== Save Backup & Restore ====================

        private static bool IsExcludedSaveSubdir(string dirName)
        {
            if (string.IsNullOrEmpty(dirName)) return false;
            return string.Equals(dirName, "CharacterBinaryCache", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dirName, "OnlineLevel", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dirName, "DailyLevel", StringComparison.OrdinalIgnoreCase)
                || dirName.IndexOf("Cache", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static int CopySaveDirectory(string src, string dst, bool filterExcluded)
        {
            if (!Directory.Exists(src)) return 0;
            Directory.CreateDirectory(dst);
            int count = 0;
            foreach (string file in Directory.GetFiles(src))
            {
                string fn = Path.GetFileName(file);
                if (string.Equals(fn, "trainer.log", StringComparison.OrdinalIgnoreCase)) continue;
                File.Copy(file, Path.Combine(dst, fn), true);
                count++;
            }
            foreach (string sub in Directory.GetDirectories(src))
            {
                string dn = Path.GetFileName(sub);
                if (filterExcluded && IsExcludedSaveSubdir(dn)) continue;
                count += CopySaveDirectory(sub, Path.Combine(dst, dn), false);
            }
            return count;
        }

        private static void CleanSaveDirectory(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string file in Directory.GetFiles(dir))
            {
                try { File.Delete(file); } catch { }
            }
            foreach (string sub in Directory.GetDirectories(dir))
            {
                string dn = Path.GetFileName(sub);
                if (IsExcludedSaveSubdir(dn)) continue;
                try { Directory.Delete(sub, true); } catch { }
            }
        }

        private static bool TryParseBackupFolderName(string name, out DateTime dt)
        {
            dt = DateTime.MinValue;
            if (string.IsNullOrEmpty(name) || !name.StartsWith("backup_", StringComparison.OrdinalIgnoreCase) || name.Length < 22)
            {
                return false;
            }
            // Format: backup_yyyyMMdd_HHmmss (optional _seq)
            if (name[15] != '_') return false;
            if (!int.TryParse(name.Substring(7, 4), NumberStyles.None, CultureInfo.InvariantCulture, out int yr)) return false;
            if (!int.TryParse(name.Substring(11, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int mo)) return false;
            if (!int.TryParse(name.Substring(13, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int dy)) return false;
            if (!int.TryParse(name.Substring(16, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int hh)) return false;
            if (!int.TryParse(name.Substring(18, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int mm)) return false;
            if (!int.TryParse(name.Substring(20, 2), NumberStyles.None, CultureInfo.InvariantCulture, out int ss)) return false;
            try
            {
                dt = new DateTime(yr, mo, dy, hh, mm, ss);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static (string FolderPath, DateTime Timestamp)? FindLatestSaveBackup()
        {
            string root = MobileBackupDir;
            if (!Directory.Exists(root)) return null;
            string bestDir = null;
            DateTime bestDt = DateTime.MinValue;
            foreach (string dir in Directory.GetDirectories(root))
            {
                string name = Path.GetFileName(dir);
                if (TryParseBackupFolderName(name, out var dt) && dt > bestDt)
                {
                    bestDt = dt;
                    bestDir = dir;
                }
            }
            return bestDir != null ? (bestDir, bestDt) : ((string, DateTime)?)null;
        }

        private static string GetLatestBackupSummaryText()
        {
            var latest = FindLatestSaveBackup();
            return latest.HasValue
                ? ("最近存档备份：" + latest.Value.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))
                : "存档备份状态：尚无备份（永久修改前建议先备份）";
        }

        private void RunBackupSave()
        {
            try
            {
                var gsm = GameSaveManager.Instance;
                if (gsm != null && GodotObject.IsInstanceValid(gsm))
                {
                    try { gsm.Save(); } catch { }
                }

                string userRoot = OS.GetUserDataDir();
                string csharpDir = Path.Combine(userRoot, "Csharp");
                string saveRes = Path.Combine(userRoot, "save.res");
                string configRes = Path.Combine(userRoot, "config.res");
                bool hasCsharp = Directory.Exists(csharpDir);
                bool hasSaveRes = File.Exists(saveRes);
                bool hasConfigRes = File.Exists(configRes);

                if (!hasCsharp && !hasSaveRes && !hasConfigRes)
                {
                    RefreshOverlayState("未找到可备份的游戏存档文件", false);
                    return;
                }

                Directory.CreateDirectory(MobileBackupDir);
                DateTime now = DateTime.Now;
                string baseName = "backup_" + now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string targetDir = Path.Combine(MobileBackupDir, baseName);
                int seq = 1;
                while (Directory.Exists(targetDir))
                {
                    targetDir = Path.Combine(MobileBackupDir, baseName + "_" + seq.ToString(CultureInfo.InvariantCulture));
                    seq++;
                }
                Directory.CreateDirectory(targetDir);

                int copied = 0;
                try
                {
                    if (hasCsharp) copied += CopySaveDirectory(csharpDir, Path.Combine(targetDir, "Csharp"), true);
                    if (hasSaveRes) { File.Copy(saveRes, Path.Combine(targetDir, "save.res"), true); copied++; }
                    if (hasConfigRes) { File.Copy(configRes, Path.Combine(targetDir, "config.res"), true); copied++; }
                }
                catch
                {
                    try { if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true); } catch { }
                    throw;
                }

                if (copied == 0)
                {
                    try { if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true); } catch { }
                    RefreshOverlayState("未找到可备份的存档文件", false);
                    return;
                }

                RefreshOverlayState("已备份存档（共 " + copied + " 个文件）· " + now.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture), false);
            }
            catch (Exception ex)
            {
                RefreshOverlayState("备份存档失败：" + ex.Message, false);
            }
        }

        private void RequestRestoreLatestBackup()
        {
            if (_snap.InBattle)
            {
                RefreshOverlayState("请先退出当前关卡回到主菜单后再恢复存档", false);
                return;
            }
            var latest = FindLatestSaveBackup();
            if (!latest.HasValue)
            {
                RefreshOverlayState("尚无存档备份，请先点击「一键备份存档」", false);
                return;
            }
            string timeText = latest.Value.Timestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            ShowConfirmModal(
                "确认恢复存档备份",
                "确定要恢复到以下时间点的存档吗？当前未备份进度将被覆盖。\n\n备份时间：" + timeText + "\n\n注意：恢复完成后请立即彻底关闭并重启游戏以生效，切勿在重启前触发自动保存。",
                "确认恢复",
                () => ExecuteRestoreSaveBackup(latest.Value.FolderPath, timeText));
        }

        private void ExecuteRestoreSaveBackup(string backupFolder, string timeText)
        {
            string userRoot = OS.GetUserDataDir();
            string csharpDir = Path.Combine(userRoot, "Csharp");
            string curSaveRes = Path.Combine(userRoot, "save.res");
            string curConfigRes = Path.Combine(userRoot, "config.res");
            string rollbackDir = Path.Combine(MobileBackupDir, "_rollback_" + DateTime.Now.ToString("yyyyMMdd_HHmmssfff", CultureInfo.InvariantCulture));
            bool hasRollback = false;

            try
            {
                Directory.CreateDirectory(rollbackDir);
                if (Directory.Exists(csharpDir)) CopySaveDirectory(csharpDir, Path.Combine(rollbackDir, "Csharp"), true);
                if (File.Exists(curSaveRes)) File.Copy(curSaveRes, Path.Combine(rollbackDir, "save.res"), true);
                if (File.Exists(curConfigRes)) File.Copy(curConfigRes, Path.Combine(rollbackDir, "config.res"), true);
                hasRollback = true;

                string srcCsharp = Path.Combine(backupFolder, "Csharp");
                if (Directory.Exists(srcCsharp))
                {
                    if (Directory.Exists(csharpDir)) CleanSaveDirectory(csharpDir);
                    CopySaveDirectory(srcCsharp, csharpDir, false);
                }
                string srcSaveRes = Path.Combine(backupFolder, "save.res");
                if (File.Exists(srcSaveRes)) File.Copy(srcSaveRes, curSaveRes, true);
                string srcConfigRes = Path.Combine(backupFolder, "config.res");
                if (File.Exists(srcConfigRes)) File.Copy(srcConfigRes, curConfigRes, true);

                try { Directory.Delete(rollbackDir, true); } catch { }
                RefreshOverlayState("已恢复至 " + timeText + " 的备份，请立即彻底重启游戏生效", false);
            }
            catch (Exception ex)
            {
                if (hasRollback && Directory.Exists(rollbackDir))
                {
                    try
                    {
                        string rbCsharp = Path.Combine(rollbackDir, "Csharp");
                        if (Directory.Exists(rbCsharp))
                        {
                            if (Directory.Exists(csharpDir)) CleanSaveDirectory(csharpDir);
                            CopySaveDirectory(rbCsharp, csharpDir, false);
                        }
                        string rbSave = Path.Combine(rollbackDir, "save.res");
                        if (File.Exists(rbSave)) File.Copy(rbSave, curSaveRes, true);
                        string rbCfg = Path.Combine(rollbackDir, "config.res");
                        if (File.Exists(rbCfg)) File.Copy(rbCfg, curConfigRes, true);
                    }
                    catch { }
                }
                RefreshOverlayState("恢复存档失败（已回滚）：" + ex.Message, false);
            }
        }

        // ==================== Helpers ====================

        private static void ApplyButtonStyle(Button btn, Color bg, Color border, Color textColor, int padX = 10, int padY = 6)
        {
            btn.AddThemeStyleboxOverride("normal", MakeBox(bg, border, 8, 1, padX, padY));
            btn.AddThemeStyleboxOverride("hover", MakeBox(bg.Lightened(0.10f), border.Lightened(0.12f), 8, 1, padX, padY));
            btn.AddThemeStyleboxOverride("pressed", MakeBox(bg.Darkened(0.12f), border, 8, 1, padX, padY));
            btn.AddThemeStyleboxOverride("focus", MakeBox(bg, border, 8, 1, padX, padY));
            btn.AddThemeColorOverride("font_color", textColor);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", Colors.White);
        }

        private static StyleBoxFlat MakeBox(Color bg, Color border, int radius, int borderWidth, int padX, int padY)
        {
            return new StyleBoxFlat
            {
                BgColor = bg,
                BorderColor = border,
                CornerRadiusTopLeft = radius,
                CornerRadiusTopRight = radius,
                CornerRadiusBottomLeft = radius,
                CornerRadiusBottomRight = radius,
                BorderWidthLeft = borderWidth,
                BorderWidthRight = borderWidth,
                BorderWidthTop = borderWidth,
                BorderWidthBottom = borderWidth,
                ContentMarginLeft = padX,
                ContentMarginRight = padX,
                ContentMarginTop = padY,
                ContentMarginBottom = padY
            };
        }

        private static string ReadJsonString(JsonElement root, string key)
        {
            return root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.String ? (el.GetString() ?? "") : "";
        }

        private static bool ReadJsonBool(JsonElement root, string key)
        {
            return root.TryGetProperty(key, out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False) && el.GetBoolean();
        }

        private static long ReadJsonLong(JsonElement root, string key, long def)
        {
            if (root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.Number)
            {
                if (el.TryGetInt64(out long v)) return v;
                if (el.TryGetDouble(out double d)) return (long)Math.Round(d);
            }
            return def;
        }

        private static double ReadJsonDouble(JsonElement root, string key, double def)
        {
            if (root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out double d))
            {
                return d;
            }
            return def;
        }
    }
}
