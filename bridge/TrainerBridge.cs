using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using PVZHE.ModEditor.ModSystem;

namespace PvzTrainerBridge
{
    public sealed class TrainerBridgeEntry : IXWModRuntimeEntry
    {
        public const string PipeName = @"\\.\pipe\PVZHE_Trainer_Bridge_v1";
        public const string BridgeVersion = "1.8.0";

        private const int CampPlant = 0;
        private const int CampZombie = 1;
        private const double RapidFireMultiplier = 6.0;
        private const double ZombieSpeedMultiplier = 3.0;

        private const uint PIPE_ACCESS_DUPLEX = 0x00000003;
        private const uint PIPE_TYPE_BYTE = 0x00000000;
        private const uint PIPE_READMODE_BYTE = 0x00000000;
        private const uint PIPE_WAIT = 0x00000000;
        private const uint PIPE_REJECT_REMOTE_CLIENTS = 0x00000008;
        private const uint PIPE_UNLIMITED_INSTANCES = 255;
        private const int ERROR_PIPE_CONNECTED = 535;
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint OPEN_EXISTING = 3;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateNamedPipeW(
            string lpName, uint dwOpenMode, uint dwPipeMode, uint nMaxInstances,
            uint nOutBufferSize, uint nInBufferSize, uint nDefaultTimeOut, IntPtr lpSecurityAttributes);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ConnectNamedPipe(IntPtr hNamedPipe, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DisconnectNamedPipe(IntPtr hNamedPipe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(
            IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushFileBuffers(IntPtr hFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
            uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private XWModRuntimeContext _context;
        private volatile bool _stopping;
        private Thread _pipeThread;

        // Combat & feature states
        private volatile bool _freePlant;
        private volatile bool _unlimitedFire;
        private volatile bool _plantInvincible;
        private volatile bool _oneHitKill;
        private volatile bool _zombieInvincible;
        private volatile bool _oneHitKillPlant;
        private volatile bool _zombieSpeed;
        private volatile bool _brainInvincible;
        private volatile bool _autoCollectSun;
        private volatile bool _autoCollectCoin;
        private volatile bool _packetOpenAll;
        private volatile bool _unlockAllAlmanac;
        private volatile bool _clearFog;
        private volatile bool _vaseXray;
        private volatile bool _conveyorFast;
        private volatile bool _slotFree;
        private volatile bool _noSleep;
        private volatile bool _freePlace;
        private volatile bool _expandSlots;
        private volatile bool _gemFree;
        private volatile bool _smartNoPause;
        private volatile bool _freezeZombies;
        private volatile bool _dismemberEffect;
        private volatile bool _hammerFast;
        private volatile bool _shopFree;
        private volatile bool _clickEditHp;
        private volatile bool _fiveFoldPlant;
        private BattleEventBus _fiveFoldEventBus;
        private bool _isSpawningFiveFoldClone;
        private readonly Dictionary<TowerDefenseCharacterConfig, int> _coverSelfRestoreCounts = new Dictionary<TowerDefenseCharacterConfig, int>();
        private volatile int _trainerPid;
        private bool _hasOrigBackgrounder;
        private bool _origBackgrounder;
        private bool _backgrounderOverride;
        private bool? _lastAppliedBackgrounder;
        private bool _physicsFrameHooked;

        // Mid-battle native card picker state
        private bool _midBattlePickerActive;
        private TowerDefenseControlNew _pickerControl;
        private TowerDefenseBattleFeaturePacketBank _pickerFeature;
        private TowerDefenseInGameSeedBank _pickerSeedBank;
        private bool _pickerPrevPaused;
        private double _pickerPrevTimeScale = 1.0;
        private Node.ProcessModeEnum _pickerPrevSeedBankMode;
        private Node.ProcessModeEnum _pickerPrevPacketBankMode;
        private CanvasLayer _pickerPacketBankLayer;
        private Node.ProcessModeEnum _pickerPrevPacketBankLayerMode;
        private NinePatchButtonBase _pickerRockButton;
        private CanvasItem _pickerViewButton;
        private bool _pickerPrevViewButtonVisible;
        private bool _pickerSeedChildHooked;
        private bool _pickerTreeExitingHooked;

        // Conveyor belt mid-battle card picker state
        private bool _midBattlePickerConveyorMode;
        private TowerDefenseBattleFeatureConveyorBelt _pickerConveyor;
        private TowerDefenseBattleFeaturePacketBank _conveyorTempPacketBankFeature;
        private TowerDefenseControlNew _conveyorTempPacketBankCtrl;
        private bool _conveyorPickerProcessFrameHooked;
        private CanvasItem _pickerReSelectButton;
        private bool _pickerPrevReSelectVisible;
        private CanvasItem _pickerPacketGroup;
        private bool _pickerPrevPacketGroupVisible;
        private readonly List<(string SaveKey, string DisplayName)> _conveyorPickedQueue = new List<(string, string)>();
        private readonly List<TowerDefenseLevelPacketConfig> _conveyorTrainerPriorityQueue = new List<TowerDefenseLevelPacketConfig>();

        // Click-to-edit Plant/Zombie HP state & persistent rules
        private readonly Dictionary<string, double> _matchHpRules = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _globalHpRules = new Dictionary<string, double>(StringComparer.Ordinal);
        private readonly HashSet<ulong> _hpAppliedCharIds = new HashSet<ulong>();
        private bool _hpLifecycleRefreshPending;
        private bool _hpProcessFrameHooked;
        private bool _hpMouseWasDown;
        private bool _hpClickPending;
        private Vector2 _hpClickDownScreenPos;
        private bool _hpClickDownWasPicking;

        // Desktop in-game UI layer (conveyor picker bar, HP editor modal, toast)
        private CanvasLayer _desktopUiLayer;
        private Control _desktopUiRoot;
        private PanelContainer _conveyorPickerBar;
        private Label _conveyorPickerBarLabel;
        private bool _conveyorPickerBarMobile;
        private ColorRect _hpModalBackdrop;
        private PanelContainer _hpModalCard;
        private Label _hpModalTitleLabel;
        private Label _hpModalBodyLabel;
        private VBoxContainer _hpModalBodyBox;
        private HBoxContainer _hpModalActionsRow;
        private bool _hpModalFrozeGame;
        private bool _hpModalPrevPaused;
        private double _hpModalPrevTimeScale = 1.0;
        private PanelContainer _desktopToastCard;
        private Label _desktopToastLabel;
        private ulong _desktopToastHideMsec;

        // Custom in-game "加速" checkbox multiplier (vanilla default = 1.5x)
        private double _customAccelSpeed = 1.5;
        private TowerDefenseControl _cachedSpeedControl;
        private readonly HashSet<ulong> _hookedAccelBoxes = new HashSet<ulong>();

        private readonly Dictionary<ulong, double> _plantOriginalTimeScales = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, double> _zombieOriginalTimeScales = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, (double origInterval, Action restore)> _conveyorOriginalIntervals = new Dictionary<ulong, (double, Action)>();
        private readonly Dictionary<ulong, (int cost, double cooldown)> _slotOriginalSettings = new Dictionary<ulong, (int, double)>();
        private readonly Dictionary<ulong, TowerDefenseInGamePacketShow> _vasePacketShowCache = new Dictionary<ulong, TowerDefenseInGamePacketShow>();
        private readonly Dictionary<ulong, List<TowerDefenseEnum.PLANTGRIDTYPE>> _cellOriginalGridTypes = new Dictionary<ulong, List<TowerDefenseEnum.PLANTGRIDTYPE>>();
        private readonly Dictionary<ulong, (TowerDefenseBattleFeatureGemMatchConfig cfg, int fillCost, int refreshCost)> _gemOriginalCosts = new Dictionary<ulong, (TowerDefenseBattleFeatureGemMatchConfig, int, int)>();
        private readonly Dictionary<ulong, List<(Godot.Collections.Dictionary dict, Variant origCost)>> _gemOriginalUpgradeCosts = new Dictionary<ulong, List<(Godot.Collections.Dictionary, Variant)>>();
        private readonly Dictionary<ulong, int> _shopOriginalCosts = new Dictionary<ulong, int>();
        private readonly List<ShopItemStageConfig> _shopModifiedStages = new List<ShopItemStageConfig>();
        private bool _hasOrigSeedBankMax;
        private int _origSeedBankMax;
        private bool _vaseProcessFrameHooked;
        private bool _hammerProcessFrameHooked;
        private bool _shopProcessFrameHooked;
        private ulong _lastVaseXrayTickMsec;
        private ulong _lastShopFreeTickMsec;
        private ulong _lastPidCheckTickMsec;
        private bool _lifecycleRefreshPending;
        private readonly Dictionary<string, ulong> _warnThrottleMsec = new Dictionary<string, ulong>(StringComparer.Ordinal);

        // Backups of values before manual modification (restored on reset_all)
        private bool _hasSunBackup;
        private ulong _sunBackupBattleId;
        private long _sunBeforeEdit;
        private bool _hasCoinBackup;
        private long _coinBeforeEdit;
        private bool _hasCrystalBackup;
        private int _crystalBeforeEdit;
        private bool _hasShovelBackup;
        private string _shovelBeforeEdit = "";

        private Task _gardenOpTail = Task.CompletedTask;
        private Godot.Timer _collectTimer;
        private int _skipGeneration;

        public void Initialize(XWModRuntimeContext context)
        {
            _context = context;
            _stopping = false;

            try
            {
                context.Hooks.Modify(XWModCombatPoints.Damage, "pvzhe-trainer-combat", OnModifyDamage);
            }
            catch (Exception ex)
            {
                GD.PushWarning("[PvzTrainerBridge] Failed to register damage hook: " + ex.Message);
            }

            try
            {
                context.Hooks.Modify(XWModCardPoints.Cost, "pvzhe-trainer-free-plant", (_, cost) =>
                    _freePlant ? (cost with { Cost = 0 }) : cost);
            }
            catch (Exception ex)
            {
                GD.PushWarning("[PvzTrainerBridge] Failed to register free plant cost hook: " + ex.Message);
            }

            try
            {
                context.Hooks.Subscribe(XWModCharacterPoints.Lifecycle, "pvzhe-trainer-char-lifecycle", (_, ev) =>
                {
                    if (_matchHpRules.Count > 0 || _globalHpRules.Count > 0)
                    {
                        if (!_hpLifecycleRefreshPending)
                        {
                            _hpLifecycleRefreshPending = true;
                            Callable.From(() =>
                            {
                                _hpLifecycleRefreshPending = false;
                                if (_stopping) return;
                                ApplyCustomHpRulesToNewUnits();
                            }).CallDeferred();
                        }
                    }

                    if (!_unlimitedFire && !_vaseXray && !_zombieSpeed && !_noSleep) return;
                    if (_lifecycleRefreshPending) return;
                    _lifecycleRefreshPending = true;
                    Callable.From(() =>
                    {
                        _lifecycleRefreshPending = false;
                        if (_stopping) return;
                        if (_unlimitedFire) ApplyRapidFireToAllPlants();
                        if (_zombieSpeed) ApplySpeedToAllZombies();
                        if (_noSleep) WakeAllPlants();
                        if (_vaseXray) ApplyVaseXray(true);
                    }).CallDeferred();
                });
            }
            catch (Exception ex)
            {
                GD.PushWarning("[PvzTrainerBridge] Failed to subscribe CharacterLifecycle: " + ex.Message);
            }

            try
            {
                context.Hooks.Subscribe(XWModLifecyclePoints.Ready, "pvzhe-trainer-battle-ready", (_, _) =>
                {
                    Callable.From(OnBattleEntered).CallDeferred();
                });
                context.Hooks.Subscribe(XWModLifecyclePoints.Restored, "pvzhe-trainer-battle-restored", (_, _) =>
                {
                    Callable.From(OnBattleEntered).CallDeferred();
                });
                context.Hooks.Subscribe(XWModLifecyclePoints.Exited, "pvzhe-trainer-battle-exited", (_, _) =>
                {
                    Callable.From(OnBattleExited).CallDeferred();
                });
            }
            catch (Exception ex)
            {
                GD.PushWarning("[PvzTrainerBridge] Failed to subscribe lifecycle hooks: " + ex.Message);
            }

            StartPipeServer();
            GD.Print("[PvzTrainerBridge] Initialized named pipe: " + PipeName);
        }

        public void OnAllModsLoaded()
        {
        }

        public void Shutdown()
        {
            _stopping = true;
            _autoCollectSun = false;
            _autoCollectCoin = false;
            _freePlant = false;
            _unlimitedFire = false;
            _plantInvincible = false;
            _oneHitKill = false;
            _zombieInvincible = false;
            _oneHitKillPlant = false;
            _zombieSpeed = false;
            _brainInvincible = false;
            _clearFog = false;
            _vaseXray = false;
            _conveyorFast = false;
            _slotFree = false;
            _noSleep = false;
            _freePlace = false;
            _expandSlots = false;
            _gemFree = false;
            _smartNoPause = false;
            _freezeZombies = false;
            _dismemberEffect = false;
            _hammerFast = false;
            _shopFree = false;
            _clickEditHp = false;
            _fiveFoldPlant = false;
            _isSpawningFiveFoldClone = false;
            Interlocked.Increment(ref _skipGeneration);

            try
            {
                IntPtr wake = CreateFileW(PipeName, GENERIC_READ | GENERIC_WRITE, 0, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                if (wake != INVALID_HANDLE_VALUE && wake != IntPtr.Zero)
                {
                    CloseHandle(wake);
                }
            }
            catch { }

            try
            {
                Callable.From(CleanupGodotResources).CallDeferred();
            }
            catch { }

            GD.Print("[PvzTrainerBridge] Shutdown complete.");
        }

        private void CleanupGodotResources()
        {
            RestoreAllPlantTimeScales();
            RestoreAllZombieTimeScales();
            ApplyClearFog(false);
            SetVaseXrayHook(false);
            ApplyConveyorFast(false);
            ApplySlotFree(false);
            ApplyFreePlace(false);
            ApplyExpandSlots(false);
            ApplyGemFree(false);
            CloseInGamePacketPicker(true);
            ApplyFreezeZombies(false);
            ApplyDismemberEffect(false);
            SetHammerFastHook(false);
            SetShopFreeHook(false);
            SetClickEditHpHook(false);
            SetFiveFoldPlantHook(false);
            CleanupDesktopUi();
            SetSmartNoPauseEnabled(false, false);
            if (_collectTimer != null && GodotObject.IsInstanceValid(_collectTimer))
            {
                _collectTimer.Stop();
                _collectTimer.QueueFree();
            }
            _collectTimer = null;
            _hookedAccelBoxes.Clear();
            _plantOriginalTimeScales.Clear();
            _zombieOriginalTimeScales.Clear();
            _conveyorOriginalIntervals.Clear();
            _slotOriginalSettings.Clear();
            _vasePacketShowCache.Clear();
            _cellOriginalGridTypes.Clear();
            _gemOriginalCosts.Clear();
            _gemOriginalUpgradeCosts.Clear();
            _shopOriginalCosts.Clear();
            _shopModifiedStages.Clear();
            _hasOrigSeedBankMax = false;
            DestroyConveyorTempPacketBank();
            _conveyorPickedQueue.Clear();
            _conveyorTrainerPriorityQueue.Clear();
            _matchHpRules.Clear();
            _globalHpRules.Clear();
            _hpAppliedCharIds.Clear();
            _coverSelfRestoreCounts.Clear();
        }

        private void OnBattleEntered()
        {
            EnsureAccelBoxHooked();
            if (_unlimitedFire) ApplyRapidFireToAllPlants();
            if (_zombieSpeed) ApplySpeedToAllZombies();
            if (_noSleep) WakeAllPlants();
            if (_freePlant) RefreshAllPacketCards();
            var cm = CommandManager.Instance;
            if (cm != null && GodotObject.IsInstanceValid(cm) && cm.debugPacketColdDown)
            {
                ClearAllPacketCooldowns();
            }
            if (_clearFog) ApplyClearFog(true);
            if (_vaseXray) SetVaseXrayHook(true);
            if (_conveyorFast) ApplyConveyorFast(true);
            if (_slotFree) ApplySlotFree(true);
            if (_freePlace) ApplyFreePlace(true);
            if (_expandSlots) ApplyExpandSlots(true);
            if (_gemFree) ApplyGemFree(true);
            if (_freezeZombies) ApplyFreezeZombies(true);
            if (_dismemberEffect) ApplyDismemberEffect(true);
            if (_hammerFast) SetHammerFastHook(true);
            if (_clickEditHp) SetClickEditHpHook(true);
            if (_fiveFoldPlant) SetFiveFoldPlantHook(true);
            if (_globalHpRules.Count > 0) ApplyCustomHpRulesToNewUnits();
        }

        private void OnBattleExited()
        {
            HideHpModal(false);
            CloseInGamePacketPicker(false);
            DestroyConveyorTempPacketBank();
            _conveyorPickedQueue.Clear();
            _conveyorTrainerPriorityQueue.Clear();
            _matchHpRules.Clear();
            _hpAppliedCharIds.Clear();
            // Restore shared Godot Resource configs before clearing maps so cached .tres assets are not permanently mutated
            RestoreAllConveyorConfigs();
            RestoreAllGemConfigs();
            _hasSunBackup = false;
            _sunBackupBattleId = 0;
            _cachedSpeedControl = null;
            _hookedAccelBoxes.Clear();
            _plantOriginalTimeScales.Clear();
            _zombieOriginalTimeScales.Clear();
            _slotOriginalSettings.Clear();
            _vasePacketShowCache.Clear();
            _cellOriginalGridTypes.Clear();
            _lifecycleRefreshPending = false;
        }

        private XWModDamageValue OnModifyDamage(XWModEventContext ev, XWModDamageValue value)
        {
            if (!_plantInvincible && !_oneHitKill && !_zombieInvincible && !_oneHitKillPlant && !_brainInvincible)
            {
                return value;
            }
            if (value.Amount <= 0.0)
            {
                return value;
            }

            XWModCharacterSnapshot snap;
            if (_context == null || !_context.Game.Characters.TryGet(value.Target, out snap) || snap == null)
            {
                return value;
            }

            bool selfDamage = value.Source.IsValid && value.Source == value.Target;

            if (_plantInvincible && snap.Camp == CampPlant && !selfDamage)
            {
                return value with { Amount = 0.0 };
            }

            if (_zombieInvincible && snap.Camp == CampZombie && !selfDamage)
            {
                return value with { Amount = 0.0 };
            }

            if (_brainInvincible)
            {
                string key = snap.ContentKey ?? "";
                if (key.IndexOf("Brain", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return value with { Amount = 0.0 };
                }
            }

            if (_oneHitKill && snap.Camp == CampZombie)
            {
                return value with { Amount = Math.Max(value.Amount, 999999999.0) };
            }

            if (_oneHitKillPlant && snap.Camp == CampPlant)
            {
                return value with { Amount = Math.Max(value.Amount, 999999999.0) };
            }

            return value;
        }

        private void LogWarnThrottled(string key, Exception ex)
        {
            if (ex == null) return;
            LogWarnThrottled(key, ex.Message);
        }

        private void LogWarnThrottled(string key, string msg)
        {
            if (string.IsNullOrEmpty(msg)) return;
            ulong now = Time.GetTicksMsec();
            if (_warnThrottleMsec.TryGetValue(key, out ulong last) && now - last < 15000) return;
            _warnThrottleMsec[key] = now;
            GD.PushWarning("[PvzTrainerBridge] " + key + ": " + msg);
        }

        private static ulong GetCurrentBattleId()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl))
            {
                return tdm.currentControl.GetInstanceId();
            }
            var wave = TowerDefenseBattleFeatureWave.Instance;
            if (wave != null && GodotObject.IsInstanceValid(wave)) return wave.GetInstanceId();
            return 0;
        }

        private TowerDefenseControl GetActiveLevelControl()
        {
            if (_cachedSpeedControl != null && GodotObject.IsInstanceValid(_cachedSpeedControl))
            {
                return _cachedSpeedControl;
            }
            var tree = Engine.GetMainLoop() as SceneTree;
            var root = tree?.CurrentScene ?? tree?.Root;
            if (root == null) return null;
            _cachedSpeedControl = FindControlRecursive(root);
            return _cachedSpeedControl;
        }

        private static TowerDefenseControl FindControlRecursive(Node node)
        {
            if (node == null || !GodotObject.IsInstanceValid(node)) return null;
            if (node is TowerDefenseControl ctrl) return ctrl;
            int count = node.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                var found = FindControlRecursive(node.GetChild(i));
                if (found != null) return found;
            }
            return null;
        }

        private void ApplyCustomAccelSpeed(TowerDefenseControl lc)
        {
            if (lc == null || !GodotObject.IsInstanceValid(lc)) return;
            double baseScale = (lc.levelConfig != null && GodotObject.IsInstanceValid(lc.levelConfig) && lc.levelConfig.baseTimeScale > 0.0)
                ? lc.levelConfig.baseTimeScale : 1.0;
            Global.TimeScale = baseScale * _customAccelSpeed;
        }

        private void EnsureAccelBoxHooked()
        {
            var lc = GetActiveLevelControl();
            if (lc == null || lc.checkBox2X == null || !GodotObject.IsInstanceValid(lc.checkBox2X)) return;
            ulong id = lc.checkBox2X.GetInstanceId();
            if (!_hookedAccelBoxes.Add(id)) return;
            lc.checkBox2X.Toggled += (bool pressed) =>
            {
                if (pressed) ApplyCustomAccelSpeed(lc);
            };
        }



        private void ApplyRapidFireToPlant(TowerDefensePlant plant)
        {
            if (plant == null || !GodotObject.IsInstanceValid(plant)) return;
            ulong id = plant.GetInstanceId();
            bool isNew = !_plantOriginalTimeScales.TryGetValue(id, out double baseScale);
            if (isNew)
            {
                baseScale = plant.timeScaleInit > 0.0 ? plant.timeScaleInit : (plant.timeScale > 0.0 ? plant.timeScale : 1.0);
                _plantOriginalTimeScales[id] = baseScale;
            }
            double boosted = baseScale * RapidFireMultiplier;
            plant.timeScaleInit = boosted;
            plant.timeScale = boosted;

            // Only reset FireComponent timer when first accelerating this plant to avoid breaking attack cadence on unrelated lifecycle events
            if (isNew)
            {
                try
                {
                    if (plant.componentManager != null && GodotObject.IsInstanceValid(plant.componentManager))
                    {
                        var fc = plant.componentManager.GetRuntime<FireComponent>();
                        if (fc != null && !fc.IsReleased)
                        {
                            fc.timer = 0f;
                        }
                    }
                }
                catch (Exception ex) { LogWarnThrottled("RapidFireTimer", ex); }
            }
        }

        private void ApplyRapidFireToAllPlants()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return;
            var reg = tdm.characterRegistry;
            if (reg == null || !GodotObject.IsInstanceValid(reg)) return;
            var list = reg.GetCleanCharactersList();
            if (list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is TowerDefensePlant plant && GodotObject.IsInstanceValid(plant))
                {
                    ApplyRapidFireToPlant(plant);
                }
            }
        }

        private void RestoreAllPlantTimeScales()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm != null && GodotObject.IsInstanceValid(tdm))
            {
                var reg = tdm.characterRegistry;
                if (reg != null && GodotObject.IsInstanceValid(reg))
                {
                    var list = reg.GetCleanCharactersList();
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] is TowerDefensePlant plant && GodotObject.IsInstanceValid(plant))
                            {
                                ulong id = plant.GetInstanceId();
                                double orig;
                                if (_plantOriginalTimeScales.TryGetValue(id, out orig))
                                {
                                    double v = orig > 0.0 ? orig : 1.0;
                                    plant.timeScaleInit = v;
                                    plant.timeScale = v;
                                }
                                else
                                {
                                    plant.timeScaleInit = 1.0;
                                    plant.timeScale = 1.0;
                                }
                            }
                        }
                    }
                }
            }
            _plantOriginalTimeScales.Clear();
        }

        private void ApplySpeedToAllZombies()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return;
            var reg = tdm.characterRegistry;
            if (reg == null || !GodotObject.IsInstanceValid(reg)) return;
            var list = reg.GetCleanCharactersList();
            if (list == null) return;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is TowerDefenseZombie zombie && GodotObject.IsInstanceValid(zombie) && (int)zombie.camp == CampZombie)
                {
                    ulong id = zombie.GetInstanceId();
                    double baseScale;
                    if (!_zombieOriginalTimeScales.TryGetValue(id, out baseScale))
                    {
                        baseScale = zombie.timeScaleInit > 0.0 ? zombie.timeScaleInit : (zombie.timeScale > 0.0 ? zombie.timeScale : 1.0);
                        _zombieOriginalTimeScales[id] = baseScale;
                    }
                    double boosted = baseScale * ZombieSpeedMultiplier;
                    zombie.timeScaleInit = boosted;
                    zombie.timeScale = boosted;
                }
            }
        }

        private void RestoreAllZombieTimeScales()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm != null && GodotObject.IsInstanceValid(tdm))
            {
                var reg = tdm.characterRegistry;
                if (reg != null && GodotObject.IsInstanceValid(reg))
                {
                    var list = reg.GetCleanCharactersList();
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] is TowerDefenseZombie zombie && GodotObject.IsInstanceValid(zombie))
                            {
                                ulong id = zombie.GetInstanceId();
                                double orig;
                                double v = (_zombieOriginalTimeScales.TryGetValue(id, out orig) && orig > 0.0) ? orig : 1.0;
                                zombie.timeScaleInit = v;
                                zombie.timeScale = v;
                            }
                        }
                    }
                }
            }
            _zombieOriginalTimeScales.Clear();
        }

        private int KillAllEnemyPlants()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return 0;
            var reg = tdm.characterRegistry;
            if (reg == null || !GodotObject.IsInstanceValid(reg)) return 0;
            var list = reg.GetCleanCharactersList();
            if (list == null) return 0;

            int killed = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is TowerDefensePlant plant && GodotObject.IsInstanceValid(plant) && !plant.die && (int)plant.camp == CampPlant)
                {
                    try
                    {
                        plant.Hurt(1e12, true, Vector2.Zero, true, -1.0);
                        killed++;
                    }
                    catch { }
                }
            }
            return killed;
        }

        private void SetFreePlantEnabled(bool enabled)
        {
            _freePlant = enabled;

            // Ensure legacy debugSunMax never bloats real sun count
            var cm = CommandManager.Instance;
            if (cm != null && GodotObject.IsInstanceValid(cm) && cm.debugSunMax)
            {
                cm.debugSunMax = false;
            }

            RefreshAllPacketCards();
        }

        private void RefreshAllPacketCards()
        {
            try
            {
                var seen = new HashSet<ulong>();
                var tdm = TowerDefenseManager.Instance;
                if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl))
                {
                    var feat = tdm.currentControl.GetFeature((StringName)"SeedBank") as TowerDefenseBattleFeatureSeedBank;
                    if (feat != null && feat.seedBank != null && GodotObject.IsInstanceValid(feat.seedBank))
                    {
                        var sb = feat.seedBank;
                        if (sb.packetList != null)
                        {
                            for (int i = 0; i < sb.packetList.Count; i++)
                            {
                                var pkt = sb.packetList[i];
                                if (pkt != null && GodotObject.IsInstanceValid(pkt) && seen.Add(pkt.GetInstanceId()))
                                {
                                    pkt.RefreshModCostQuote();
                                }
                            }
                        }
                        sb.RefreshPacketRuntimeStates(true);
                    }
                }

                // Also catch any packets outside SeedBank (e.g., I-Zombie or special panels)
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree?.CurrentScene != null && GodotObject.IsInstanceValid(tree.CurrentScene))
                {
                    RefreshPacketsRecursive(tree.CurrentScene, seen);
                }
            }
            catch { }
        }

        private static void RefreshPacketsRecursive(Node node, HashSet<ulong> seen)
        {
            if (node == null || !GodotObject.IsInstanceValid(node)) return;
            if (node is TowerDefenseInGamePacketShow pkt)
            {
                if (seen.Add(pkt.GetInstanceId()))
                {
                    try { pkt.RefreshModCostQuote(); } catch { }
                }
                return;
            }
            int cnt = node.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                RefreshPacketsRecursive(node.GetChild(i), seen);
            }
        }

        private static void CollectPacketsRecursive(Node node, HashSet<ulong> seen, List<TowerDefenseInGamePacketShow> output)
        {
            if (node == null || !GodotObject.IsInstanceValid(node)) return;
            if (node is TowerDefenseInGamePacketShow pkt)
            {
                if (seen.Add(pkt.GetInstanceId()))
                {
                    output.Add(pkt);
                }
                return;
            }
            int cnt = node.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                CollectPacketsRecursive(node.GetChild(i), seen, output);
            }
        }

        private void ClearAllPacketCooldowns()
        {
            try
            {
                var seen = new HashSet<ulong>();
                var packets = new List<TowerDefenseInGamePacketShow>();
                TowerDefenseBattleFeatureSeedBank sbFeat = null;

                var tdm = TowerDefenseManager.Instance;
                if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl))
                {
                    sbFeat = tdm.currentControl.GetFeature((StringName)"SeedBank") as TowerDefenseBattleFeatureSeedBank;
                    if (sbFeat != null && sbFeat.seedBank != null && GodotObject.IsInstanceValid(sbFeat.seedBank))
                    {
                        var sb = sbFeat.seedBank;
                        if (sb.packetList != null)
                        {
                            for (int i = 0; i < sb.packetList.Count; i++)
                            {
                                var pkt = sb.packetList[i];
                                if (pkt != null && GodotObject.IsInstanceValid(pkt) && seen.Add(pkt.GetInstanceId()))
                                {
                                    packets.Add(pkt);
                                }
                            }
                        }
                    }
                }

                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree?.CurrentScene != null && GodotObject.IsInstanceValid(tree.CurrentScene))
                {
                    CollectPacketsRecursive(tree.CurrentScene, seen, packets);
                }

                for (int i = 0; i < packets.Count; i++)
                {
                    var pkt = packets[i];
                    if (pkt == null || !GodotObject.IsInstanceValid(pkt)) continue;
                    try
                    {
                        pkt.SetModObservableCooldown(0.0);
                        pkt.coldDownTimer = 0.0;
                        pkt.coldDownOpen = false;
                        if (pkt.coldDownProgressBar != null && GodotObject.IsInstanceValid(pkt.coldDownProgressBar))
                        {
                            pkt.coldDownProgressBar.Value = 0.0;
                            pkt.coldDownProgressBar.Visible = false;
                        }
                        pkt.RefreshRuntimeState(true);
                    }
                    catch { }
                }

                if (sbFeat != null && sbFeat.seedBank != null && GodotObject.IsInstanceValid(sbFeat.seedBank))
                {
                    try { sbFeat.seedBank.RefreshPacketRuntimeStates(true); } catch { }
                    try { sbFeat.seedBank.UpdateDisplay(); } catch { }
                }
            }
            catch (Exception ex)
            {
                LogWarnThrottled("clear_cd", "ClearAllPacketCooldowns failed: " + ex.Message);
            }
        }

        private void RefreshOpenAlmanacIfAny()
        {
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree?.Root == null) return;
                RefreshAlmanacRecursive(tree.Root);
            }
            catch { }
        }

        private void RefreshAlmanacRecursive(Node node)
        {
            if (node == null || !GodotObject.IsInstanceValid(node)) return;
            if (node is Almanac almanac)
            {
                try { almanac.InitPlant(); } catch { }
                try { almanac.InitZombie(); } catch { }
                return;
            }
            int cnt = node.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                RefreshAlmanacRecursive(node.GetChild(i));
            }
        }

        private void ApplyClearFog(bool enabled)
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var fog = ctrl.GetFeature((StringName)"Fog") as TowerDefenseBattleFeatureFog;
                if (fog == null || !GodotObject.IsInstanceValid(fog)) return;

                bool wasVisible = fog.fogNode != null && GodotObject.IsInstanceValid(fog.fogNode) && fog.fogNode.Visible;
                if (fog.fogNode != null && GodotObject.IsInstanceValid(fog.fogNode))
                {
                    fog.fogNode.Visible = !enabled;
                }

                int maxLine = fog.fogLine != null ? (fog.fogLine.Count - 1) : 0;
                if (enabled)
                {
                    if (fog.timerList != null)
                    {
                        for (int i = 0; i < fog.timerList.Count; i++)
                        {
                            var tm = fog.timerList[i];
                            if (tm != null && GodotObject.IsInstanceValid(tm) && !tm.IsStopped())
                            {
                                try { tm.Stop(); } catch { }
                            }
                        }
                    }

                    // Only blow fog once when transitioning from visible -> hidden; never call BlowAllEffectEmit()
                    // because BlowAllEffectEmit restarts timerList and recreates tweens on every 1.5s poll.
                    if (wasVisible)
                    {
                        for (int line = 1; line <= maxLine; line++)
                        {
                            try { fog.FogBlow(line); } catch { }
                        }
                    }

                    // Clear any lingering magic fog buffs already applied to zombies
                    try
                    {
                        var reg = TowerDefenseManager.Instance?.characterRegistry;
                        var list = (reg != null && GodotObject.IsInstanceValid(reg)) ? reg.GetCleanCharactersList() : null;
                        if (list != null)
                        {
                            for (int i = 0; i < list.Count; i++)
                            {
                                if (list[i] is TowerDefenseZombie z && GodotObject.IsInstanceValid(z) && z.buff != null && !z.buff.IsReleased)
                                {
                                    try { z.buff.DeleteBuff("RuneFogDizzyImmune"); } catch { }
                                    try { z.buff.DeleteBuff("RuneFogHaste"); } catch { }
                                }
                            }
                        }
                    }
                    catch { }
                }
                else
                {
                    for (int line = 1; line <= maxLine; line++)
                    {
                        try { fog.FogBack(line); } catch { }
                    }
                }
            }
            catch { }
        }

        private void SetVaseXrayHook(bool enabled)
        {
            var tree = Engine.GetMainLoop() as SceneTree;
            if (enabled)
            {
                if (tree != null && !_vaseProcessFrameHooked)
                {
                    tree.ProcessFrame += OnVaseXrayProcessFrame;
                    _vaseProcessFrameHooked = true;
                }
                ApplyVaseXray(true);
            }
            else
            {
                if (tree != null && _vaseProcessFrameHooked)
                {
                    tree.ProcessFrame -= OnVaseXrayProcessFrame;
                    _vaseProcessFrameHooked = false;
                }
                ApplyVaseXray(false);
                _vasePacketShowCache.Clear();
            }
        }

        private void OnVaseXrayProcessFrame()
        {
            if (!_vaseXray) return;
            ulong now = Time.GetTicksMsec();
            if (now - _lastVaseXrayTickMsec < 250) return;
            _lastVaseXrayTickMsec = now;
            ApplyVaseXray(true);
        }

        private void ApplyVaseXray(bool enabled)
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return;
                var reg = tdm.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return;
                var list = reg.GetCleanCharactersList();
                if (list == null) return;

                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is TowerDefenseVase vase && GodotObject.IsInstanceValid(vase))
                    {
                        try
                        {
                            bool hasContent = vase.packetConfig != null && GodotObject.IsInstanceValid(vase.packetConfig);
                            bool reveal = enabled && hasContent;
                            vase.showPacket = reveal;

                            ulong vid = vase.GetInstanceId();
                            TowerDefenseInGamePacketShow pktShow;
                            if (!_vasePacketShowCache.TryGetValue(vid, out pktShow) || pktShow == null || !GodotObject.IsInstanceValid(pktShow))
                            {
                                pktShow = vase.GetNodeOrNull<TowerDefenseInGamePacketShow>("%PacketShow");
                                if (pktShow != null && GodotObject.IsInstanceValid(pktShow))
                                {
                                    _vasePacketShowCache[vid] = pktShow;
                                }
                            }
                            if (pktShow != null && GodotObject.IsInstanceValid(pktShow))
                            {
                                pktShow.Visible = reveal;
                                var pm = pktShow.Modulate;
                                float targetA = reveal ? 1.0f : 0.0f;
                                if (!Mathf.IsEqualApprox(pm.A, targetA))
                                {
                                    pktShow.Modulate = new Color(pm.R, pm.G, pm.B, targetA);
                                }
                            }

                            if (vase.sprite != null && GodotObject.IsInstanceValid(vase.sprite))
                            {
                                vase.sprite.Visible = true;
                                var sm = vase.sprite.SelfModulate;
                                float shellA = reveal ? 0.0f : 1.0f;
                                if (!Mathf.IsEqualApprox(sm.A, shellA))
                                {
                                    vase.sprite.SetRenderSelfModulate(new Color(sm.R, sm.G, sm.B, shellA));
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void RestoreAllConveyorConfigs()
        {
            foreach (var kv in _conveyorOriginalIntervals)
            {
                try { kv.Value.restore?.Invoke(); } catch { }
            }
            _conveyorOriginalIntervals.Clear();
        }

        private void ApplyConveyorFast(bool enabled)
        {
            try
            {
                if (!enabled)
                {
                    RestoreAllConveyorConfigs();
                    return;
                }
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var conv = ctrl.GetFeature((StringName)"ConveyorBelt") as TowerDefenseBattleFeatureConveyorBelt;
                if (conv == null || !GodotObject.IsInstanceValid(conv) || conv.config == null) return;

                ulong id = conv.config.GetInstanceId();
                if (!_conveyorOriginalIntervals.ContainsKey(id))
                {
                    var cfg = conv.config;
                    double orig = cfg.interval > 0.0 ? cfg.interval : 3.0;
                    _conveyorOriginalIntervals[id] = (orig, () =>
                    {
                        if (cfg != null && GodotObject.IsInstanceValid(cfg))
                        {
                            cfg.interval = orig;
                        }
                    });
                }
                conv.config.interval = 0.35;
            }
            catch { }
        }

        private void ApplySlotFree(bool enabled)
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var slot = ctrl.GetFeature((StringName)"SlotMachine") as TowerDefenseBattleFeatureSlotMachine;
                if (slot == null || !GodotObject.IsInstanceValid(slot)) return;

                ulong id = slot.GetInstanceId();
                if (enabled)
                {
                    if (!_slotOriginalSettings.ContainsKey(id))
                    {
                        _slotOriginalSettings[id] = (slot.cost, slot.cooldown);
                    }
                    slot.cost = 0;
                    slot.cooldown = 0.0;
                    slot.cooldownTimer = 0.0;
                }
                else
                {
                    (int cost, double cooldown) orig;
                    if (_slotOriginalSettings.TryGetValue(id, out orig))
                    {
                        slot.cost = orig.cost;
                        slot.cooldown = orig.cooldown;
                        _slotOriginalSettings.Remove(id);
                    }
                }
            }
            catch { }
        }

        private void WakeAllPlants()
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return;
                var reg = tdm.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return;
                var list = reg.GetCleanCharactersList();
                if (list == null) return;

                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is TowerDefensePlant plant && GodotObject.IsInstanceValid(plant) && !plant.die)
                    {
                        try
                        {
                            var sc = plant.sleepComponent;
                            if (sc != null && !sc.IsReleased)
                            {
                                sc.ApplyPermanentState(false);
                                sc.HideScriptedSleepIndicator();
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void ApplyFreePlace(bool enabled)
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var map = ctrl.GetFeature((StringName)"Map") as TowerDefenseBattleFeatureMap;
                if (map == null || !GodotObject.IsInstanceValid(map) || map.plantGrid == null) return;

                TowerDefenseEnum.PLANTGRIDTYPE[] freeTypes = {
                    TowerDefenseEnum.PLANTGRIDTYPE.SOIL,
                    TowerDefenseEnum.PLANTGRIDTYPE.GROUND,
                    TowerDefenseEnum.PLANTGRIDTYPE.WATER,
                    TowerDefenseEnum.PLANTGRIDTYPE.AIR,
                    TowerDefenseEnum.PLANTGRIDTYPE.LILYPAD,
                    TowerDefenseEnum.PLANTGRIDTYPE.POT,
                    TowerDefenseEnum.PLANTGRIDTYPE.BRICK
                };

                for (int x = 0; x < map.plantGrid.Count; x++)
                {
                    var col = map.plantGrid[x];
                    if (col == null) continue;
                    for (int y = 0; y < col.Count; y++)
                    {
                        var cell = col[y].AsGodotObject() as TowerDefenseCellInstance;
                        if (cell == null || !GodotObject.IsInstanceValid(cell) || cell.gridType == null) continue;
                        ulong cid = cell.GetInstanceId();
                        if (enabled)
                        {
                            if (!_cellOriginalGridTypes.ContainsKey(cid))
                            {
                                var orig = new List<TowerDefenseEnum.PLANTGRIDTYPE>(cell.gridType.Count);
                                for (int k = 0; k < cell.gridType.Count; k++) orig.Add(cell.gridType[k]);
                                _cellOriginalGridTypes[cid] = orig;
                            }
                            for (int k = 0; k < freeTypes.Length; k++)
                            {
                                if (!cell.gridType.Contains(freeTypes[k]))
                                {
                                    cell.gridType.Add(freeTypes[k]);
                                }
                            }
                        }
                        else
                        {
                            List<TowerDefenseEnum.PLANTGRIDTYPE> orig;
                            if (_cellOriginalGridTypes.TryGetValue(cid, out orig))
                            {
                                cell.gridType.Clear();
                                for (int k = 0; k < orig.Count; k++) cell.gridType.Add(orig[k]);
                            }
                        }
                    }
                }
                if (!enabled) _cellOriginalGridTypes.Clear();
            }
            catch { }
        }

        private void ApplyExpandSlots(bool enabled)
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return;

                if (enabled)
                {
                    if (!_hasOrigSeedBankMax)
                    {
                        _origSeedBankMax = tdm.seedbankPacketMax > 0 ? tdm.seedbankPacketMax : 10;
                        _hasOrigSeedBankMax = true;
                    }
                    tdm.seedbankPacketMax = Math.Max(14, _origSeedBankMax);
                }
                else if (_hasOrigSeedBankMax)
                {
                    tdm.seedbankPacketMax = _origSeedBankMax;
                    _hasOrigSeedBankMax = false;
                }

                var ctrl = tdm.currentControl;
                if (ctrl != null && GodotObject.IsInstanceValid(ctrl))
                {
                    var sbFeat = ctrl.GetFeature((StringName)"SeedBank") as TowerDefenseBattleFeatureSeedBank;
                    if (sbFeat != null && sbFeat.seedBank != null && GodotObject.IsInstanceValid(sbFeat.seedBank))
                    {
                        try { sbFeat.seedBank.UpdateDisplay(); } catch { }
                    }
                }
            }
            catch { }
        }

        private void RestoreAllGemConfigs()
        {
            foreach (var kv in _gemOriginalCosts)
            {
                try
                {
                    var cfg = kv.Value.cfg;
                    if (cfg != null && GodotObject.IsInstanceValid(cfg))
                    {
                        cfg.fillHoleCost = kv.Value.fillCost;
                        cfg.refreshBoardCost = kv.Value.refreshCost;
                    }
                }
                catch { }
            }
            _gemOriginalCosts.Clear();

            foreach (var kv in _gemOriginalUpgradeCosts)
            {
                var saved = kv.Value;
                if (saved == null) continue;
                for (int i = 0; i < saved.Count; i++)
                {
                    try { saved[i].dict["cost"] = saved[i].origCost; } catch { }
                }
            }
            _gemOriginalUpgradeCosts.Clear();
        }

        private void ApplyGemFree(bool enabled)
        {
            try
            {
                if (!enabled)
                {
                    RestoreAllGemConfigs();
                    RefreshAllPacketCards();
                    return;
                }

                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var gem = ctrl.GetFeature((StringName)"GemMatch") as TowerDefenseBattleFeatureGemMatch;
                if (gem == null || !GodotObject.IsInstanceValid(gem) || gem.config == null) return;

                ulong gid = gem.config.GetInstanceId();
                if (!_gemOriginalCosts.ContainsKey(gid))
                {
                    _gemOriginalCosts[gid] = (gem.config, gem.config.fillHoleCost, gem.config.refreshBoardCost);
                }
                gem.config.fillHoleCost = 0;
                gem.config.refreshBoardCost = 0;

                if (!_gemOriginalUpgradeCosts.ContainsKey(gid))
                {
                    var saved = new List<(Godot.Collections.Dictionary, Variant)>();
                    var seenDicts = new HashSet<Godot.Collections.Dictionary>();
                    if (gem.config.plantUpgradeList != null)
                    {
                        for (int i = 0; i < gem.config.plantUpgradeList.Count; i++)
                        {
                            var d = gem.config.plantUpgradeList[i];
                            if (d != null && d.ContainsKey("cost") && seenDicts.Add(d))
                            {
                                saved.Add((d, d["cost"]));
                                d["cost"] = Variant.From(0);
                            }
                        }
                    }
                    try
                    {
                        var upgField = typeof(TowerDefenseBattleFeatureGemMatchConfig).GetField("_upgradeMap", BindingFlags.Instance | BindingFlags.NonPublic);
                        var upgMap = upgField?.GetValue(gem.config) as Dictionary<StringName, Godot.Collections.Dictionary>;
                        if (upgMap != null)
                        {
                            foreach (var kv in upgMap)
                            {
                                var d = kv.Value;
                                if (d != null && d.ContainsKey("cost") && seenDicts.Add(d))
                                {
                                    saved.Add((d, d["cost"]));
                                    d["cost"] = Variant.From(0);
                                }
                            }
                        }
                    }
                    catch { }
                    _gemOriginalUpgradeCosts[gid] = saved;
                }
                else
                {
                    var saved = _gemOriginalUpgradeCosts[gid];
                    for (int i = 0; i < saved.Count; i++)
                    {
                        try { saved[i].dict["cost"] = Variant.From(0); } catch { }
                    }
                }
                RefreshAllPacketCards();
            }
            catch { }
        }

        private int ClearAllObstacles()
        {
            int cleared = 0;
            try
            {
                var tdm = TowerDefenseManager.Instance;
                if (tdm != null && GodotObject.IsInstanceValid(tdm))
                {
                    var reg = tdm.characterRegistry;
                    if (reg != null && GodotObject.IsInstanceValid(reg))
                    {
                        var list = reg.GetCleanCharactersList();
                        if (list != null)
                        {
                            var snapshot = new List<TowerDefenseCharacter>();
                            for (int i = 0; i < list.Count; i++)
                            {
                                var ch = list[i];
                                if (ch == null || !GodotObject.IsInstanceValid(ch) || ch.die) continue;
                                if (ch is TowerDefenseCrater || ch is TowerDefenseGravestone)
                                {
                                    snapshot.Add(ch);
                                }
                            }
                            for (int i = 0; i < snapshot.Count; i++)
                            {
                                try
                                {
                                    snapshot[i].Destroy(false);
                                    cleared++;
                                }
                                catch { }
                            }
                        }
                    }

                    var ctrl = tdm.currentControl;
                    if (ctrl != null && GodotObject.IsInstanceValid(ctrl))
                    {
                        var map = ctrl.GetFeature((StringName)"Map") as TowerDefenseBattleFeatureMap;
                        if (map != null && GodotObject.IsInstanceValid(map) && map.config != null)
                        {
                            int rows = map.config.gridNum.Y;
                            for (int line = 1; line <= rows; line++)
                            {
                                try
                                {
                                    var ice = map.GetGroundPath("Ice", line) as TowerDefenseIceCap;
                                    if (ice != null && GodotObject.IsInstanceValid(ice))
                                    {
                                        TowerDefenseIceCap.MeltRow(map, line);
                                        cleared++;
                                    }
                                }
                                catch { }
                            }
                            try { map.ClearGroundPaths(); } catch { }
                        }
                    }
                }
            }
            catch { }
            return cleared;
        }

        private int BreakAllVases()
        {
            int broken = 0;
            try
            {
                var tdm = TowerDefenseManager.Instance;
                if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return 0;
                var reg = tdm.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return 0;
                var list = reg.GetCleanCharactersList();
                if (list == null) return 0;

                var snapshot = new List<TowerDefenseVase>();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is TowerDefenseVase v && GodotObject.IsInstanceValid(v) && !v.die)
                    {
                        snapshot.Add(v);
                    }
                }
                for (int i = 0; i < snapshot.Count; i++)
                {
                    try
                    {
                        snapshot[i].Destroy(true);
                        broken++;
                    }
                    catch { }
                }
            }
            catch { }
            return broken;
        }

        private string SetSurvivalRound(int targetRound)
        {
            int r = Math.Max(1, targetRound);
            var wave = TowerDefenseBattleFeatureWave.Instance;
            if (wave == null || !GodotObject.IsInstanceValid(wave) || !wave.isSurvival || wave.survivalRunner == null)
            {
                return "当前不在无尽/生存模式中，无法跳轮数";
            }
            try
            {
                wave.survivalRunner.AdvanceRoundState(r);
                try { wave.ShowInformation(); } catch { }
                return "已将无尽/生存模式跳至第 " + r + " 轮";
            }
            catch (Exception ex)
            {
                return "跳轮失败：" + ex.Message;
            }
        }

        private static bool IsInGameBackgrounderEnabled(GameSaveManager gsm)
        {
            if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return false;
            try
            {
                var v = gsm.GetConfigValue("Backgrounder");
                return v.VariantType != Variant.Type.Nil && v.AsBool();
            }
            catch
            {
                return false;
            }
        }

        private static void SyncOpenBattleOptionBackgrounderCheckbox(bool checkedState)
        {
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                var root = tree?.Root;
                if (root == null || !GodotObject.IsInstanceValid(root)) return;
                var opt = FindFirstNodeOfType<BattleOption>(root);
                if (opt != null && GodotObject.IsInstanceValid(opt))
                {
                    var cb = opt.GetNodeOrNull<BaseButton>("%BackgrounderCheckBox");
                    if (cb != null && GodotObject.IsInstanceValid(cb))
                    {
                        cb.SetPressedNoSignal(checkedState);
                    }
                }
            }
            catch { }
        }

        private bool SetSmartNoPauseEnabled(bool enabled, bool forceDisableGameBackgrounder)
        {
            var gsm = GameSaveManager.Instance;
            bool gsmValid = gsm != null && GodotObject.IsInstanceValid(gsm);
            var tree = Engine.GetMainLoop() as SceneTree;

            if (enabled)
            {
                bool currentBg = IsInGameBackgrounderEnabled(gsm);
                if (!_smartNoPause && gsmValid && !_hasOrigBackgrounder)
                {
                    _origBackgrounder = currentBg;
                    _hasOrigBackgrounder = true;
                }
                _smartNoPause = true;
                if (currentBg)
                {
                    // Game's built-in "后台运行" is enabled: let it override smart focus-pause
                    _backgrounderOverride = true;
                    _origBackgrounder = true;
                    _lastAppliedBackgrounder = true;
                }
                else
                {
                    _backgrounderOverride = false;
                    _lastAppliedBackgrounder = null;
                }
                if (tree != null && !_physicsFrameHooked)
                {
                    tree.PhysicsFrame += OnSmartNoPausePhysicsFrame;
                    _physicsFrameHooked = true;
                }
                OnSmartNoPausePhysicsFrame();
                return _backgrounderOverride;
            }
            else
            {
                bool wasGameBgOn = _backgrounderOverride || IsInGameBackgrounderEnabled(gsm);
                _smartNoPause = false;
                if (tree != null && _physicsFrameHooked)
                {
                    tree.PhysicsFrame -= OnSmartNoPausePhysicsFrame;
                    _physicsFrameHooked = false;
                }
                if (forceDisableGameBackgrounder)
                {
                    _backgrounderOverride = false;
                    _hasOrigBackgrounder = false;
                    _origBackgrounder = false;
                    if (gsmValid)
                    {
                        try
                        {
                            gsm.SetConfigValue("Backgrounder", Variant.From(false));
                            gsm.SaveGameConfig();
                        }
                        catch { }
                    }
                    SyncOpenBattleOptionBackgrounderCheckbox(false);
                }
                else
                {
                    // Detach / trainer exited: preserve user's own in-game "后台运行" if it was overriding
                    if (gsmValid && _hasOrigBackgrounder && !_backgrounderOverride)
                    {
                        try
                        {
                            gsm.SetConfigValue("Backgrounder", Variant.From(_origBackgrounder));
                        }
                        catch { }
                    }
                    _backgrounderOverride = false;
                    _hasOrigBackgrounder = false;
                }
                _lastAppliedBackgrounder = null;
                return wasGameBgOn;
            }
        }

        private static bool IsProcessAlive(int pid)
        {
            if (pid <= 0) return false;
            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(0x1000, false, (uint)pid);
                if (h == IntPtr.Zero) return false;
                return GetExitCodeProcess(h, out uint exitCode) && exitCode == 259;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (h != IntPtr.Zero) CloseHandle(h);
            }
        }

        private void OnSmartNoPausePhysicsFrame()
        {
            if (!_smartNoPause) return;
            var gsm = GameSaveManager.Instance;
            if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return;

            bool currentBg = IsInGameBackgrounderEnabled(gsm);
            if (_backgrounderOverride)
            {
                if (!currentBg)
                {
                    // User unchecked in-game "后台运行" -> resume smart focus-aware mode
                    _backgrounderOverride = false;
                    _origBackgrounder = false;
                    _lastAppliedBackgrounder = false;
                }
                else
                {
                    // Game's built-in "后台运行" takes precedence; still watch trainer liveness
                    int pidCheck = _trainerPid;
                    if (pidCheck > 0)
                    {
                        ulong now = Time.GetTicksMsec();
                        if (now - _lastPidCheckTickMsec >= 2000)
                        {
                            _lastPidCheckTickMsec = now;
                            if (!IsProcessAlive(pidCheck))
                            {
                                _trainerPid = 0;
                                SetSmartNoPauseEnabled(false, false);
                            }
                        }
                    }
                    return;
                }
            }
            else if (currentBg && _lastAppliedBackgrounder.HasValue && !_lastAppliedBackgrounder.Value)
            {
                // User manually enabled in-game "后台运行" -> let it override smart focus-pause
                _backgrounderOverride = true;
                _origBackgrounder = true;
                _lastAppliedBackgrounder = true;
                return;
            }

            bool trainerFocused = false;
            int targetPid = _trainerPid;
            if (targetPid > 0)
            {
                ulong now = Time.GetTicksMsec();
                if (now - _lastPidCheckTickMsec >= 2000)
                {
                    _lastPidCheckTickMsec = now;
                    if (!IsProcessAlive(targetPid))
                    {
                        _trainerPid = 0;
                        SetSmartNoPauseEnabled(false, false);
                        return;
                    }
                }

                IntPtr fg = GetForegroundWindow();
                if (fg != IntPtr.Zero)
                {
                    uint fgPid;
                    GetWindowThreadProcessId(fg, out fgPid);
                    trainerFocused = ((int)fgPid == targetPid);
                }
            }

            if (!_lastAppliedBackgrounder.HasValue || _lastAppliedBackgrounder.Value != trainerFocused)
            {
                _lastAppliedBackgrounder = trainerFocused;
                try
                {
                    gsm.SetConfigValue("Backgrounder", Variant.From(trainerFocused));
                }
                catch { }
            }
        }

        private sealed class SceneContextInfo
        {
            public string SceneKey = "mainmenu";
            public string LevelTitle = "游戏主菜单";
            public string LevelSource = "非战斗界面";
            public string ProcessType = "";
            public readonly List<string> Traits = new List<string>();
            public readonly List<string> TraitLabels = new List<string>();

            public void AddTrait(string key, string label = null)
            {
                if (!string.IsNullOrEmpty(key) && !Traits.Contains(key))
                {
                    Traits.Add(key);
                }
                if (!string.IsNullOrEmpty(label) && !TraitLabels.Contains(label))
                {
                    TraitLabels.Add(label);
                }
            }
        }

        private static string TranslateSafe(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            try
            {
                string tr = TranslationServer.Translate((StringName)raw);
                if (!string.IsNullOrWhiteSpace(tr)) return tr.Trim();
            }
            catch { }
            return raw.Trim();
        }

        private static string StripBbCode(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            bool inTag = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '[') { inTag = true; continue; }
                if (c == ']' && inTag) { inTag = false; continue; }
                if (!inTag) sb.Append(c);
            }
            return sb.ToString().Replace('\r', ' ').Replace('\n', ' ').Trim();
        }

        private static bool HasVisibleNodeOfType<T>(Node node, int maxDepth) where T : Node
        {
            if (node == null || maxDepth < 0 || !GodotObject.IsInstanceValid(node)) return false;
            if (node is T)
            {
                if (node is CanvasItem ci) return ci.IsVisibleInTree();
                return true;
            }
            if (maxDepth == 0) return false;
            int cnt = node.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                if (HasVisibleNodeOfType<T>(node.GetChild(i), maxDepth - 1)) return true;
            }
            return false;
        }

        private static bool HasFeature(TowerDefenseControlNew ctrl, string name)
        {
            if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return false;
            try
            {
                var f = ctrl.GetFeature((StringName)name);
                return f != null && GodotObject.IsInstanceValid(f);
            }
            catch
            {
                return false;
            }
        }

        private SceneContextInfo DetectSceneContext(
            TowerDefenseManager tdm, bool tdmValid, Global g,
            bool inBattle, long sun, int plantCount, int zombieCount, int vaseCount, int obstacleCount,
            TowerDefenseBattleFeatureWave wave)
        {
            var info = new SceneContextInfo();
            string curScene = "";
            try { curScene = SceneManager.CurrentScene ?? ""; } catch { }

            if (inBattle && tdmValid)
            {
                info.SceneKey = "battle";
                var ctrl = (tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl)) ? tdm.currentControl : null;

                // 1. Detect level title universally (official, DIY, online, mod)
                string title = "";
                try
                {
                    var cfg = tdm.currentLevelConfig;
                    if (cfg != null && GodotObject.IsInstanceValid(cfg))
                    {
                        string lName = TranslateSafe(cfg.levelName);
                        string lNum = cfg.levelNumber > 0 ? cfg.levelNumber.ToString(CultureInfo.InvariantCulture) : "";
                        string cName = TranslateSafe(cfg.name);
                        if (!string.IsNullOrEmpty(lName))
                        {
                            title = (!string.IsNullOrEmpty(lNum) && lName.IndexOf(lNum, StringComparison.OrdinalIgnoreCase) < 0)
                                ? (lName + " " + lNum)
                                : lName;
                        }
                        else if (!string.IsNullOrEmpty(cName))
                        {
                            title = (!string.IsNullOrEmpty(lNum) && cName.IndexOf(lNum, StringComparison.OrdinalIgnoreCase) < 0)
                                ? (cName + " " + lNum)
                                : cName;
                        }
                        else if (!string.IsNullOrEmpty(lNum))
                        {
                            title = "关卡 " + lNum;
                        }
                    }
                }
                catch { }

                if (string.IsNullOrEmpty(title))
                {
                    try
                    {
                        var iglc = TowerDefenseInGameLevelControl.instance;
                        if (iglc != null && GodotObject.IsInstanceValid(iglc) &&
                            iglc.worldEntryLabel != null && GodotObject.IsInstanceValid(iglc.worldEntryLabel))
                        {
                            string wt = StripBbCode(iglc.worldEntryLabel.Text);
                            if (!string.IsNullOrEmpty(wt)) title = wt;
                        }
                    }
                    catch { }
                }
                info.LevelTitle = string.IsNullOrEmpty(title) ? "战斗关卡" : title;

                // 2. Detect level source (official vs player-made custom vs online vs mod)
                try
                {
                    bool isEditor = string.Equals(curScene, "LevelEditorStage", StringComparison.OrdinalIgnoreCase);
                    bool isDiy = g != null && GodotObject.IsInstanceValid(g) && !string.IsNullOrEmpty(g.currentDiyLevelUid);
                    bool isOnlineBattle = g != null && GodotObject.IsInstanceValid(g) && g.enterLevelIsBattle;
                    bool isModLevel = ctrl != null && ctrl.ModLevelIdentity != null && ctrl.ModLevelIdentity.IsMod;

                    if (isEditor) info.LevelSource = "自制关试玩";
                    else if (isDiy) info.LevelSource = "玩家自制关卡";
                    else if (isOnlineBattle) info.LevelSource = "在线玩家自制关";
                    else if (isModLevel) info.LevelSource = "模组关卡";
                    else if (ctrl != null && ctrl.process is TowerDefenseBattleProcessSandbox) info.LevelSource = "沙盒模式";
                    else info.LevelSource = "官方关卡";
                }
                catch { info.LevelSource = "战斗关卡"; }

                // 3. Detect battle process type
                if (ctrl != null && ctrl.process != null && GodotObject.IsInstanceValid(ctrl.process))
                {
                    var proc = ctrl.process;
                    if (proc is TowerDefenseBattleProcessVase)
                    {
                        info.ProcessType = "砸罐子";
                        info.AddTrait("feat_vase", "砸罐子");
                    }
                    else if (proc is TowerDefenseBattleProcessIZM)
                    {
                        info.ProcessType = "我是僵尸";
                        info.AddTrait("feat_izm", "我是僵尸");
                    }
                    else if (proc is TowerDefenseBattleProcessIZM2)
                    {
                        info.ProcessType = "我是僵尸2";
                        info.AddTrait("feat_izm2", "我是僵尸2");
                    }
                    else if (proc is TowerDefenseBattleProcessQuiz)
                    {
                        info.ProcessType = "解谜答题";
                        info.AddTrait("feat_quiz", "解谜");
                    }
                    else if (proc is TowerDefenseBattleProcessSandbox)
                    {
                        info.ProcessType = "沙盒测试";
                        info.AddTrait("feat_sandbox", "沙盒");
                    }
                    else if (proc is TowerDefenseBattleProcessWave)
                    {
                        bool surv = wave != null && GodotObject.IsInstanceValid(wave) && wave.isSurvival;
                        info.ProcessType = surv ? "生存无尽" : "波次防守";
                        info.AddTrait("feat_wave", surv ? "生存无尽" : "波次防守");
                        if (surv) info.AddTrait("feat_survival");
                    }
                    else if (proc is TowerDefenseBattleProcessEmpty)
                    {
                        info.ProcessType = "自定义流程";
                        info.AddTrait("feat_custom_proc", "自定义流程");
                    }
                    else
                    {
                        info.ProcessType = "扩展玩法";
                        info.AddTrait("feat_custom_proc", "扩展玩法");
                    }
                }
                else if (wave != null && GodotObject.IsInstanceValid(wave))
                {
                    info.ProcessType = wave.isSurvival ? "生存无尽" : "波次防守";
                    info.AddTrait("feat_wave", info.ProcessType);
                    if (wave.isSurvival) info.AddTrait("feat_survival");
                }

                // 4. Universal runtime feature probing + player camp detection (official & custom levels)
                bool isZombieSide = false;
                try
                {
                    if (ctrl != null && ctrl.process != null && GodotObject.IsInstanceValid(ctrl.process))
                    {
                        if (ctrl.process is TowerDefenseBattleProcessIZM || ctrl.process is TowerDefenseBattleProcessIZM2)
                        {
                            isZombieSide = true;
                        }
                    }
                    if (!isZombieSide)
                    {
                        try { if (tdm.IsIZMMode() || tdm.IsIZM2Mode()) isZombieSide = true; } catch { }
                    }
                }
                catch { }

                if (ctrl != null)
                {
                    try
                    {
                        var fog = ctrl.GetFeature((StringName)"Fog") as TowerDefenseBattleFeatureFog;
                        if (fog != null && GodotObject.IsInstanceValid(fog) && (fog.config == null || fog.config.open))
                        {
                            info.AddTrait("feat_fog", "迷雾");
                        }
                        if (HasFeature(ctrl, "ConveyorBelt"))
                        {
                            info.AddTrait("feat_conveyor", "传送带");
                        }
                        if (HasFeature(ctrl, "SlotMachine"))
                        {
                            info.AddTrait("feat_slot", "老虎机");
                        }
                        if (HasFeature(ctrl, "RainMode"))
                        {
                            info.AddTrait("feat_rain", "雷雨掉落");
                        }
                        if (HasFeature(ctrl, "Brain"))
                        {
                            info.AddTrait("feat_brain", "大脑目标");
                        }
                        if (HasFeature(ctrl, "GemMatch"))
                        {
                            info.AddTrait("feat_gemmatch", "宝石迷阵");
                        }
                        if (HasFeature(ctrl, "LookStar"))
                        {
                            info.AddTrait("feat_lookstar", "观星排阵");
                        }
                        if (HasFeature(ctrl, "Hammer"))
                        {
                            info.AddTrait("feat_hammer", "锤子模式");
                        }
                        if (HasFeature(ctrl, "Portal"))
                        {
                            info.AddTrait("feat_portal", "传送门");
                        }
                        if (HasFeature(ctrl, "WarningLine"))
                        {
                            info.AddTrait("feat_warningline", "警戒红线");
                        }

                        var sunFeat = ctrl.GetFeature((StringName)"Sun") as TowerDefenseBattleFeatureSun;
                        if (sunFeat != null && GodotObject.IsInstanceValid(sunFeat))
                        {
                            info.AddTrait("feat_sun", "阳光经济");
                            if (!isZombieSide && !string.IsNullOrEmpty(sunFeat.type) &&
                                sunFeat.type.IndexOf("Brain", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                isZombieSide = true;
                            }
                        }
                        else if (sun >= 0)
                        {
                            info.AddTrait("feat_sun", "阳光经济");
                        }

                        var sbFeat = ctrl.GetFeature((StringName)"SeedBank") as TowerDefenseBattleFeatureSeedBank;
                        if (sbFeat != null && GodotObject.IsInstanceValid(sbFeat))
                        {
                            info.AddTrait("feat_seedbank", "卡槽种植");
                            if (!isZombieSide && sbFeat.seedBank != null && GodotObject.IsInstanceValid(sbFeat.seedBank) && sbFeat.seedBank.packetList != null)
                            {
                                int zCards = 0, totalCards = 0;
                                for (int i = 0; i < sbFeat.seedBank.packetList.Count; i++)
                                {
                                    var pkt = sbFeat.seedBank.packetList[i];
                                    if (pkt != null && GodotObject.IsInstanceValid(pkt) && pkt.config != null && GodotObject.IsInstanceValid(pkt.config))
                                    {
                                        totalCards++;
                                        string pt = pkt.config.type.ToString();
                                        if (pt.IndexOf("Zombie", StringComparison.OrdinalIgnoreCase) >= 0) zCards++;
                                    }
                                }
                                if (totalCards > 0 && zCards * 2 > totalCards)
                                {
                                    isZombieSide = true;
                                }
                            }
                        }
                        if (HasFeature(ctrl, "PacketBank"))
                        {
                            info.AddTrait("feat_packetbank");
                            if (ctrl.isView) info.AddTrait("stage_pick", "选卡阶段");
                        }
                        if (HasFeature(ctrl, "Mower"))
                        {
                            info.AddTrait("feat_mower", "小推车");
                        }
                        if (HasFeature(ctrl, "Wave"))
                        {
                            info.AddTrait("feat_wave");
                        }
                        if (HasFeature(ctrl, "Glove"))
                        {
                            info.AddTrait("feat_glove");
                        }
                        var mapFeat = ctrl.GetFeature((StringName)"Map") as TowerDefenseBattleFeatureMap;
                        if (mapFeat != null && GodotObject.IsInstanceValid(mapFeat) && mapFeat.mapConfig != null)
                        {
                            if (!mapFeat.mapConfig.isNight) info.AddTrait("map_day");
                            try
                            {
                                int rows = mapFeat.mapConfig.gridNum.Y;
                                for (int line = 1; line <= rows; line++)
                                {
                                    var ice = mapFeat.GetGroundPath("Ice", line) as TowerDefenseIceCap;
                                    if (ice != null && GodotObject.IsInstanceValid(ice)) { obstacleCount++; break; }
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                else if (sun >= 0)
                {
                    info.AddTrait("feat_sun", "阳光经济");
                }

                info.AddTrait(isZombieSide ? "side_zombie" : "side_plant", isZombieSide ? "僵尸阵营" : null);

                // 5. Live entity traits (catches custom-event levels that spawn vases/zombies/plants/obstacles dynamically)
                if (vaseCount > 0) info.AddTrait("feat_vase", "砸罐子");
                if (obstacleCount > 0) info.AddTrait("has_obstacles", "障碍物");
                if (plantCount > 0) info.AddTrait("has_plants");
                if (zombieCount > 0) info.AddTrait("has_zombies");

                return info;
            }

            // Non-battle UI / menus / overlays
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree?.Root != null)
            {
                if (HasVisibleNodeOfType<Almanac>(tree.Root, 5))
                {
                    info.SceneKey = "almanac";
                    info.LevelTitle = "图鉴界面";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_almanac", "图鉴与装扮");
                    return info;
                }
                if (HasVisibleNodeOfType<Shop>(tree.Root, 5))
                {
                    info.SceneKey = "shop";
                    info.LevelTitle = "戴夫商店";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_shop", "商店购物");
                    return info;
                }
            }

            switch (curScene)
            {
                case "LevelChoose":
                    info.SceneKey = "levelchoose";
                    info.LevelTitle = "关卡选择";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_levelchoose", "选关界面");
                    break;
                case "ZenGarden":
                    info.SceneKey = "zengarden";
                    info.LevelTitle = "禅境花园";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_zengarden", "花园养成");
                    break;
                case "LevelEditorStage":
                    info.SceneKey = "editor";
                    info.LevelTitle = "关卡编辑器";
                    info.LevelSource = "自制工坊";
                    info.AddTrait("scene_editor", "自制关卡工坊");
                    break;
                case "Sandbox":
                    info.SceneKey = "sandbox";
                    info.LevelTitle = "沙盒模式";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_sandbox", "沙盒");
                    break;
                case "AwardSettlement":
                    info.SceneKey = "award";
                    info.LevelTitle = "通关结算";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_mainmenu", "通关结算");
                    break;
                default:
                    info.SceneKey = "mainmenu";
                    info.LevelTitle = "游戏主菜单";
                    info.LevelSource = "非战斗界面";
                    info.AddTrait("scene_mainmenu", "主菜单");
                    break;
            }
            return info;
        }

        private void StartPipeServer()
        {
            _pipeThread = new Thread(PipeThreadEntry)
            {
                IsBackground = true,
                Name = "PvzTrainerBridgePipe"
            };
            _pipeThread.Start();
        }

        private void PipeThreadEntry()
        {
            try
            {
                PipeLoop();
            }
            catch (Exception ex)
            {
                try { GD.PushWarning("[PvzTrainerBridge] Pipe thread stopped: " + ex); } catch { }
            }
        }

        private void PipeLoop()
        {
            const int MaxRequestBytes = 65536;
            byte[] chunk = new byte[1024];
            while (!_stopping)
            {
                IntPtr hPipe = CreateNamedPipeW(
                    PipeName,
                    PIPE_ACCESS_DUPLEX,
                    PIPE_TYPE_BYTE | PIPE_READMODE_BYTE | PIPE_WAIT | PIPE_REJECT_REMOTE_CLIENTS,
                    PIPE_UNLIMITED_INSTANCES,
                    8192,
                    4096,
                    0,
                    IntPtr.Zero);

                if (hPipe == INVALID_HANDLE_VALUE || hPipe == IntPtr.Zero)
                {
                    if (_stopping) break;
                    Thread.Sleep(250);
                    continue;
                }

                try
                {
                    bool connected = ConnectNamedPipe(hPipe, IntPtr.Zero);
                    if (!connected)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != ERROR_PIPE_CONNECTED)
                        {
                            continue;
                        }
                    }

                    if (_stopping)
                    {
                        DisconnectNamedPipe(hPipe);
                        break;
                    }

                    using var reqStream = new MemoryStream(512);
                    bool sawNewline = false;
                    while (reqStream.Length < MaxRequestBytes)
                    {
                        uint toRead = (uint)Math.Min(chunk.Length, MaxRequestBytes - (int)reqStream.Length);
                        if (!ReadFile(hPipe, chunk, toRead, out uint read, IntPtr.Zero) || read == 0)
                        {
                            break;
                        }
                        int nl = -1;
                        for (int i = 0; i < (int)read; i++)
                        {
                            if (chunk[i] == (byte)'\n')
                            {
                                nl = i;
                                break;
                            }
                        }
                        if (nl >= 0)
                        {
                            if (nl > 0) reqStream.Write(chunk, 0, nl);
                            sawNewline = true;
                            break;
                        }
                        reqStream.Write(chunk, 0, (int)read);
                    }

                    if (reqStream.Length > 0 && (sawNewline || reqStream.Length < MaxRequestBytes))
                    {
                        byte[] reqBytes = reqStream.ToArray();
                        string req = Encoding.UTF8.GetString(reqBytes, 0, reqBytes.Length).Trim();
                        if (!string.IsNullOrEmpty(req))
                        {
                            string resp = DispatchOnMainThread(req) + "\n";
                            byte[] outBytes = Encoding.UTF8.GetBytes(resp);
                            int offset = 0;
                            while (offset < outBytes.Length)
                            {
                                byte[] slice = offset == 0 ? outBytes : outBytes[offset..];
                                if (!WriteFile(hPipe, slice, (uint)slice.Length, out uint written, IntPtr.Zero) || written == 0)
                                {
                                    break;
                                }
                                offset += (int)written;
                            }
                            FlushFileBuffers(hPipe);
                        }
                    }

                    DisconnectNamedPipe(hPipe);
                }
                catch
                {
                    try { DisconnectNamedPipe(hPipe); } catch { }
                }
                finally
                {
                    CloseHandle(hPipe);
                }
            }
        }

        private string DispatchOnMainThread(string requestJson)
        {
            var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            try
            {
                Callable.From(() =>
                {
                    string resp;
                    try
                    {
                        resp = ProcessRequestOnMainThread(requestJson);
                    }
                    catch (Exception ex)
                    {
                        resp = "{\"ok\":false,\"error\":" + JsonEscape(ex.Message) + "}";
                    }
                    tcs.TrySetResult(resp);
                }).CallDeferred();

                if (!tcs.Task.Wait(2500, CancellationToken.None))
                {
                    return "{\"ok\":false,\"error\":\"main_thread_timeout\"}";
                }
                return tcs.Task.Result;
            }
            catch (Exception ex)
            {
                return "{\"ok\":false,\"error\":" + JsonEscape(ex.Message) + "}";
            }
        }

        private string ProcessRequestOnMainThread(string requestJson)
        {
            EnsureAccelBoxHooked();

            using var doc = JsonDocument.Parse(requestJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("pid", out var pidEl) && pidEl.ValueKind == JsonValueKind.Number)
            {
                int p = pidEl.GetInt32();
                if (p > 0) _trainerPid = p;
            }
            string cmd = root.TryGetProperty("cmd", out var cmdEl) ? (cmdEl.GetString() ?? "") : "";

            switch (cmd)
            {
                case "ping":
                    return "{\"ok\":true,\"bridgeVersion\":\"" + BridgeVersion + "\"}";

                case "status":
                    return BuildStatusJson(null);

                case "toggle":
                {
                    string key = root.TryGetProperty("key", out var kEl) ? (kEl.GetString() ?? "") : "";
                    bool val = root.TryGetProperty("value", out var vEl) && vEl.GetBoolean();
                    string msg = ApplyToggle(key, val);
                    return BuildStatusJson(msg);
                }

                case "set_sun":
                {
                    long val = root.TryGetProperty("value", out var vEl) ? vEl.GetInt64() : 0;
                    if (val < 0) val = 0;
                    return BuildStatusJson(SetSunValue(val, false));
                }

                case "add_sun":
                {
                    long delta = root.TryGetProperty("value", out var vEl) ? vEl.GetInt64() : 0;
                    return BuildStatusJson(SetSunValue(delta, true));
                }

                case "set_coin":
                {
                    long val = root.TryGetProperty("value", out var vEl) ? vEl.GetInt64() : 0;
                    if (val < 0) val = 0;
                    return BuildStatusJson(SetCoinValue(val, false));
                }

                case "add_coin":
                {
                    long delta = root.TryGetProperty("value", out var vEl) ? vEl.GetInt64() : 0;
                    return BuildStatusJson(SetCoinValue(delta, true));
                }

                case "set_crystal":
                {
                    int val = root.TryGetProperty("value", out var vEl) ? vEl.GetInt32() : 0;
                    if (val < 0) val = 0;
                    return BuildStatusJson(SetCrystalValue(val, false));
                }

                case "add_crystal":
                {
                    int delta = root.TryGetProperty("value", out var vEl) ? vEl.GetInt32() : 0;
                    return BuildStatusJson(SetCrystalValue(delta, true));
                }

                case "hotkey":
                {
                    int idx = root.TryGetProperty("index", out var iEl) && iEl.ValueKind == JsonValueKind.Number ? iEl.GetInt32() : 0;
                    string msg = ExecuteHotkey(idx);
                    return BuildStatusJson(msg);
                }

                case "set_speed":
                {
                    double speed = root.TryGetProperty("value", out var vEl) ? vEl.GetDouble() : 1.0;
                    if (double.IsNaN(speed) || double.IsInfinity(speed)) speed = 1.0;
                    speed = Math.Clamp(speed, 0.2, 10.0);
                    Global.TimeScale = speed;
                    return BuildStatusJson("已设置当前倍速为 " + speed.ToString("F1", CultureInfo.InvariantCulture) + "x");
                }

                case "set_accel_speed":
                {
                    double speed = root.TryGetProperty("value", out var vEl) ? vEl.GetDouble() : 1.5;
                    if (double.IsNaN(speed) || double.IsInfinity(speed)) speed = 1.5;
                    speed = Math.Clamp(speed, 0.5, 10.0);
                    _customAccelSpeed = speed;

                    var lc = GetActiveLevelControl();
                    if (lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X) && lc.checkBox2X.ButtonPressed)
                    {
                        ApplyCustomAccelSpeed(lc);
                    }
                    return BuildStatusJson("已将游戏内「加速」按钮倍率设为 " + speed.ToString("F1", CultureInfo.InvariantCulture) + "x");
                }

                case "set_shovel":
                {
                    string shovelName = root.TryGetProperty("value", out var vEl) ? (vEl.GetString() ?? "") : "";
                    return BuildStatusJson(SetShovelByName(shovelName));
                }

                case "give_packet":
                {
                    string pktKey = root.TryGetProperty("value", out var vEl) ? (vEl.GetString() ?? "") : "";
                    return BuildStatusJson(GivePacketToPlayer(pktKey));
                }

                case "action":
                {
                    string name = root.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? "") : "";
                    int intVal = root.TryGetProperty("value", out var vEl) && vEl.ValueKind == JsonValueKind.Number ? vEl.GetInt32() : 0;
                    string msg = ExecuteAction(name, intVal);
                    return BuildStatusJson(msg);
                }

                default:
                    return "{\"ok\":false,\"error\":\"unknown_cmd\"}";
            }
        }

        private string SetSunValue(long amount, bool isDelta)
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm != null && GodotObject.IsInstanceValid(tdm))
            {
                long cur = tdm.GetSun();
                if (cur >= 0)
                {
                    ulong battleId = GetCurrentBattleId();
                    if (!_hasSunBackup || _sunBackupBattleId != battleId)
                    {
                        _sunBeforeEdit = cur;
                        _sunBackupBattleId = battleId;
                        _hasSunBackup = true;
                    }
                    long target = isDelta ? Math.Max(0L, cur + amount) : Math.Max(0L, amount);
                    tdm.SetSun(target);
                    return isDelta ? ("阳光已 +" + amount + "（当前 " + target + "）") : ("已设置阳光为 " + target);
                }
            }
            return "当前不在战斗关卡中，无法修改阳光";
        }

        private string SetCoinValue(long amount, bool isDelta)
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.coinBank != null && GodotObject.IsInstanceValid(tdm.coinBank))
            {
                long cur = Math.Max(0L, tdm.coinBank.num);
                if (!_hasCoinBackup)
                {
                    _coinBeforeEdit = cur;
                    _hasCoinBackup = true;
                }
                long target = isDelta ? Math.Max(0L, cur + amount) : Math.Max(0L, amount);
                tdm.coinBank.SetNum(target);
                var gsm = GameSaveManager.Instance;
                if (gsm != null && GodotObject.IsInstanceValid(gsm))
                {
                    gsm.Save();
                }
                return isDelta ? ("金币已 +" + amount + "（当前 " + target + "）") : ("已设置金币为 " + target);
            }
            return "金币银行尚未就绪";
        }

        private string SetCrystalValue(int amount, bool isDelta)
        {
            var gsm = GameSaveManager.Instance;
            if (gsm != null && GodotObject.IsInstanceValid(gsm))
            {
                int cur = 0;
                try
                {
                    var v = gsm.GetKeyValue("CrystalNum");
                    if (v.VariantType != Variant.Type.Nil) cur = Math.Max(0, v.AsInt32());
                }
                catch { }
                if (!_hasCrystalBackup)
                {
                    _crystalBeforeEdit = cur;
                    _hasCrystalBackup = true;
                }
                long raw = isDelta ? ((long)cur + amount) : amount;
                int target = (int)Math.Clamp(raw, 0L, 2147483647L);
                gsm.SetKeyValue("CrystalNum", Variant.From(target));
                gsm.Save();
                return isDelta ? ("钻石已 +" + amount + "（当前 " + target + "）") : ("已设置钻石为 " + target);
            }
            return "存档管理器尚未就绪";
        }

        private bool IsCurrentlyZombieSide()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return false;
            var ctrl = (tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl)) ? tdm.currentControl : null;
            if (ctrl == null) return false;

            if (ctrl.process != null && GodotObject.IsInstanceValid(ctrl.process))
            {
                if (ctrl.process is TowerDefenseBattleProcessIZM || ctrl.process is TowerDefenseBattleProcessIZM2)
                {
                    return true;
                }
            }
            try { if (tdm.IsIZMMode() || tdm.IsIZM2Mode()) return true; } catch { }
            try
            {
                var sunFeat = ctrl.GetFeature((StringName)"Sun") as TowerDefenseBattleFeatureSun;
                if (sunFeat != null && GodotObject.IsInstanceValid(sunFeat) && !string.IsNullOrEmpty(sunFeat.type)
                    && sunFeat.type.IndexOf("Brain", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
                var sbFeat = ctrl.GetFeature((StringName)"SeedBank") as TowerDefenseBattleFeatureSeedBank;
                if (sbFeat != null && GodotObject.IsInstanceValid(sbFeat) && sbFeat.seedBank != null && GodotObject.IsInstanceValid(sbFeat.seedBank) && sbFeat.seedBank.packetList != null)
                {
                    int zCards = 0, totalCards = 0;
                    for (int i = 0; i < sbFeat.seedBank.packetList.Count; i++)
                    {
                        var pkt = sbFeat.seedBank.packetList[i];
                        if (pkt != null && GodotObject.IsInstanceValid(pkt) && pkt.config != null && GodotObject.IsInstanceValid(pkt.config))
                        {
                            totalCards++;
                            string pt = pkt.config.type.ToString();
                            if (pt.IndexOf("Zombie", StringComparison.OrdinalIgnoreCase) >= 0) zCards++;
                        }
                    }
                    if (totalCards > 0 && zCards * 2 > totalCards)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private string ExecuteHotkey(int index)
        {
            var cm = CommandManager.Instance;
            bool cmValid = cm != null && GodotObject.IsInstanceValid(cm);
            bool zombieSide = IsCurrentlyZombieSide();

            switch (index)
            {
                case 1:
                    return ApplyToggle("sunMax", !_freePlant);
                case 2:
                    return ApplyToggle("noCooldown", !(cmValid && cm.debugPacketColdDown));
                case 3:
                    return zombieSide
                        ? ApplyToggle("zombieInvincible", !_zombieInvincible)
                        : ApplyToggle("plantInvincible", !_plantInvincible);
                case 4:
                    return zombieSide
                        ? ApplyToggle("zombieSpeed", !_zombieSpeed)
                        : ApplyToggle("unlimitedFire", !_unlimitedFire);
                case 5:
                    return SetSunValue(500, true);
                case 6:
                    return ExecuteAction(zombieSide ? "kill_plants" : "kill_zombies", 0);
                default:
                    return "未知快捷键：" + index;
            }
        }

        private string ApplyToggle(string key, bool val)
        {
            var cm = CommandManager.Instance;
            bool cmValid = cm != null && GodotObject.IsInstanceValid(cm);

            switch (key)
            {
                case "sunMax":
                    SetFreePlantEnabled(val);
                    return val ? "已开启无限阳光（种植 0 消耗，阳光不足也可种）" : "已关闭无限阳光，已恢复正常阳光消耗";

                case "coinMax":
                    if (cmValid) cm.debugCoinMax = val;
                    return val ? "已开启无限金币" : "已关闭无限金币";

                case "noCooldown":
                    if (cmValid) cm.debugPacketColdDown = val;
                    if (val) ClearAllPacketCooldowns();
                    return val ? "已开启卡牌无冷却（已清空当前冷却）" : "已关闭卡牌无冷却";

                case "packetOpenAll":
                    _packetOpenAll = val;
                    if (cmValid) cm.debugPacketOpenAll = _packetOpenAll || _unlockAllAlmanac;
                    return val ? "已开启全植物/道具解锁" : "已关闭全植物/道具解锁";

                case "packetSelect":
                    if (cmValid) cm.debugPacketSelect = val;
                    return val ? "已开启自由选卡" : "已关闭自由选卡";

                case "unlimitedFire":
                    _unlimitedFire = val;
                    if (cmValid) cm.debugUnlimitedFire = false;
                    if (val) ApplyRapidFireToAllPlants();
                    else RestoreAllPlantTimeScales();
                    return val ? "已开启无限火力（全植物 6 倍射速）" : "已关闭无限火力，已恢复植物原攻速";

                case "plantInvincible":
                    _plantInvincible = val;
                    if (cmValid) cm.debugPlantInvincible = val;
                    return val ? "已开启植物无敌" : "已关闭植物无敌";

                case "oneHitKill":
                    _oneHitKill = val;
                    return val ? "已开启僵尸一击必杀" : "已关闭僵尸一击必杀";

                case "zombieInvincible":
                    _zombieInvincible = val;
                    return val ? "已开启僵尸无敌（含靶子免疫伤害）" : "已关闭僵尸无敌";

                case "oneHitKillPlant":
                    _oneHitKillPlant = val;
                    return val ? "已开启植物一击必杀" : "已关闭植物一击必杀";

                case "zombieSpeed":
                    _zombieSpeed = val;
                    if (val) ApplySpeedToAllZombies();
                    else RestoreAllZombieTimeScales();
                    return val ? "已开启僵尸狂暴加速（3 倍速）" : "已关闭僵尸狂暴加速，已恢复原速";

                case "noLose":
                    if (cmValid) cm.debugNoLose = val;
                    return val ? "已开启战斗不失败" : "已关闭战斗不失败";

                case "brainInvincible":
                    _brainInvincible = val;
                    if (cmValid) cm.debugBrainInvincible = val;
                    return val ? "已开启大脑无敌" : "已关闭大脑无敌";

                case "autoCollectSun":
                    _autoCollectSun = val;
                    SyncCollectTimer();
                    return val ? "已开启自动收集阳光" : "已关闭自动收集阳光";

                case "autoCollectCoin":
                    _autoCollectCoin = val;
                    SyncCollectTimer();
                    return val ? "已开启自动收集金币" : "已关闭自动收集金币";

                case "wavePaused":
                    if (cmValid) cm.debugWavePaused = val;
                    return val ? "已暂停波次推进" : "已恢复波次推进";

                case "noZombieSpawn":
                    if (cmValid) cm.debugNoZombieSpawn = val;
                    return val ? "已禁止生成僵尸" : "已恢复生成僵尸";

                case "openAllLevel":
                    if (cmValid) cm.debugOpenAllLevel = val;
                    return val ? "已解锁全部关卡（重进选关生效）" : "已还原关卡解锁状态";

                case "openAllCustom":
                    _unlockAllAlmanac = val;
                    if (cmValid)
                    {
                        cm.debugOpenAllCustom = val;
                        cm.debugPacketOpenAll = _packetOpenAll || _unlockAllAlmanac;
                    }
                    RefreshOpenAlmanacIfAny();
                    return val ? "已解锁全部图鉴与装扮（植物/道具/皮肤全开）" : "已还原图鉴与装扮状态";

                case "openGlove":
                    if (cmValid) cm.debugOpenGlove = val;
                    return val ? "已开启植物手套（进关生效）" : "已关闭植物手套";

                case "debugPanel":
                    if (cmValid) cm.debug = val;
                    return val ? "已解锁游戏内置调试面板" : "已关闭游戏内置调试面板";

                case "clearFog":
                    _clearFog = val;
                    ApplyClearFog(val);
                    return val ? "已驱散当前关卡迷雾" : "已恢复迷雾显示";

                case "vaseXray":
                    _vaseXray = val;
                    SetVaseXrayHook(val);
                    return val ? "已开启罐子透视" : "已关闭罐子透视";

                case "conveyorFast":
                    _conveyorFast = val;
                    ApplyConveyorFast(val);
                    return val ? "已开启传送带极速发牌" : "已恢复传送带原发牌速度";

                case "slotFree":
                    _slotFree = val;
                    ApplySlotFree(val);
                    return val ? "已开启老虎机免费无冷却" : "已恢复老虎机原消耗与冷却";

                case "noSleep":
                    _noSleep = val;
                    if (val) WakeAllPlants();
                    return val ? "已开启植物不睡觉（自动唤醒蘑菇）" : "已关闭植物不睡觉";

                case "freePlace":
                    _freePlace = val;
                    ApplyFreePlace(val);
                    return val ? "已开启无视地形自由种植" : "已恢复原版地形种植限制";

                case "expandSlots":
                    _expandSlots = val;
                    ApplyExpandSlots(val);
                    return val ? "已将卡槽上限扩展至 14 格" : "已恢复原版卡槽上限";

                case "gemFree":
                    _gemFree = val;
                    ApplyGemFree(val);
                    return val ? "已开启宝石迷阵全免费（填坑 / 刷新 / 升级）" : "已恢复宝石迷阵原消耗";

                case "freezeZombies":
                    _freezeZombies = val;
                    ApplyFreezeZombies(val);
                    return val ? "已冻结全场僵尸（定身）" : "已解除僵尸冻结";

                case "dismemberEffect":
                    _dismemberEffect = val;
                    ApplyDismemberEffect(val);
                    return val ? "已开启僵尸肢解特效" : "已关闭僵尸肢解特效";

                case "hammerFast":
                    _hammerFast = val;
                    SetHammerFastHook(val);
                    return val ? "已开启锤子模式无冷却连锤" : "已关闭锤子模式无冷却连锤";

                case "shopFree":
                    _shopFree = val;
                    SetShopFreeHook(val);
                    return val ? "已开启商店免费购物（全部商品 0 金币）" : "已关闭商店免费购物，已恢复原价";

                case "clickEditHp":
                    _clickEditHp = val;
                    SetClickEditHpHook(val);
                    return val ? "已开启点击改血量（空手且未拿铲子时在游戏内点击植物/僵尸可改血）" : "已关闭点击改血量";

                case "fiveFoldPlant":
                    _fiveFoldPlant = val;
                    SetFiveFoldPlantHook(val);
                    return val ? "已开启五倍种植（原地种1变5，仅消耗1份阳光）" : "已关闭五倍种植";

                case "smartNoPause":
                {
                    bool gameBgInvolved = SetSmartNoPauseEnabled(val, !val);
                    if (val)
                    {
                        return gameBgInvolved
                            ? "游戏内已开启「后台运行」，当前以游戏后台运行为准（再次点击将一并关闭）"
                            : "已开启：操作修改器时不暂停，切其他窗口仍暂停";
                    }
                    return gameBgInvolved
                        ? "已同时关闭「操作不暂停」与游戏内置「后台运行」"
                        : "已关闭操作不暂停，恢复原版失焦行为";
                }

                default:
                    return "未知开关：" + key;
            }
        }

        private string ExecuteAction(string name, int val)
        {
            var cm = CommandManager.Instance;
            bool cmValid = cm != null && GodotObject.IsInstanceValid(cm);

            switch (name)
            {
                case "kill_zombies":
                    if (cmValid) cm.KillAllZombies();
                    return "已清空场内所有僵尸";

                case "kill_plants":
                {
                    int k = KillAllEnemyPlants();
                    return k > 0 ? ("已清空 " + k + " 株敌方植物") : "当前场上没有敌方植物";
                }

                case "instant_win":
                    if (cmValid) cm.InstantWin();
                    return "已触发直接胜利";

                case "skip_wave_wait":
                    if (cmValid) cm.SkipWaveWait();
                    return "已跳过当前波次等待";

                case "skip_to_wave":
                    _ = SkipToWaveAsync(Math.Max(1, val));
                    return "正在跳至第 " + Math.Max(1, val) + " 波";

                case "skip_final_wave":
                    _ = SkipToFinalWaveAsync();
                    return "正在跳至最终波";

                case "restore_mowers":
                    if (cmValid) cm.RestoreAllMowers();
                    return "已恢复所有小推车";

                case "remove_mowers":
                    if (cmValid) cm.RemoveAllMowers();
                    return "已移除所有小推车";

                case "reset_brains":
                    if (cmValid) cm.ResetAllBrains();
                    return "已重置所有大脑";

                case "collect_all":
                {
                    int n = CollectDropsOnce(true, true);
                    return n > 0 ? ("已收集 " + n + " 个掉落物") : "当前场上没有可收集的阳光或金币";
                }

                case "unlock_glove_save":
                {
                    var gsm = GameSaveManager.Instance;
                    if (gsm != null && GodotObject.IsInstanceValid(gsm))
                    {
                        gsm.SetFeatureValue("Glove", Variant.From(1));
                        gsm.Save();
                    }
                    if (cmValid) cm.debugOpenGlove = true;
                    return "已永久解锁手套功能并写入存档";
                }

                case "conveyor_spawn":
                {
                    var ctrl = TowerDefenseManager.Instance?.currentControl;
                    if (ctrl != null && GodotObject.IsInstanceValid(ctrl))
                    {
                        var conv = ctrl.GetFeature((StringName)"ConveyorBelt") as TowerDefenseBattleFeatureConveyorBelt;
                        if (conv != null && GodotObject.IsInstanceValid(conv))
                        {
                            conv.Spawn();
                            return "已从传送带立即发牌";
                        }
                    }
                    return "当前关卡没有传送带";
                }

                case "rain_spawn":
                {
                    var ctrl = TowerDefenseManager.Instance?.currentControl;
                    if (ctrl != null && GodotObject.IsInstanceValid(ctrl))
                    {
                        var rain = ctrl.GetFeature((StringName)"RainMode") as TowerDefenseBattleFeatureRainMode;
                        if (rain != null && GodotObject.IsInstanceValid(rain))
                        {
                            rain.Spawn();
                            return "已立即掉落一张卡牌";
                        }
                    }
                    return "当前关卡没有雷雨掉落机制";
                }

                case "clear_obstacles":
                {
                    int n = ClearAllObstacles();
                    return n > 0 ? ("已清理 " + n + " 处弹坑 / 墓碑 / 冰道") : "当前场上没有弹坑、墓碑或冰道";
                }

                case "break_all_vases":
                {
                    int n = BreakAllVases();
                    return n > 0 ? ("已砸开场上全部 " + n + " 个罐子") : "当前场上没有未开启的罐子";
                }

                case "set_survival_round":
                    return SetSurvivalRound(val);

                case "charm_zombies":
                    return CharmAllZombies();

                case "strip_zombie_armor":
                    return StripAllZombieArmor();

                case "heal_plants":
                    return HealAllPlants();

                case "lookstar_finish":
                    return FinishLookStarObjective();

                case "clear_warning_line":
                    return ClearAllWarningLines();

                case "portal_change_pos":
                    return ChangePortalPositions();

                case "portal_clear":
                    return ClearAllPortals();

                case "gem_shuffle":
                    return ShuffleGemBoard();

                case "gem_fill_hole":
                    return FillGemHoles();

                case "gem_complete":
                    return CompleteGemObjective();

                case "slot_spin":
                    return TriggerSlotSpin();

                case "slot_complete":
                    return CompleteSlotObjective();

                case "garden_max_supplies":
                    return RunGardenOperation("max_supplies", 0);

                case "garden_unlock_all":
                    return RunGardenOperation("unlock_all", 0);

                case "garden_care_all":
                    return RunGardenOperation("care_all", 0);

                case "garden_set_tree_height":
                    return RunGardenOperation("set_tree_height", val);

                case "unlock_all_features_save":
                    return UnlockAllFeaturesSave();

                case "unlock_all_levels_save":
                    return UnlockAllLevelsSave();

                case "unlock_all_packets_save":
                    return UnlockAllPacketsSave();

                case "skip_all_tutorials_save":
                    return SkipAllTutorialsSave();

                case "open_packet_picker":
                    return OpenInGamePacketPicker();

                case "clear_hp_rules":
                {
                    int totalRules = _matchHpRules.Count + _globalHpRules.Count;
                    _matchHpRules.Clear();
                    _globalHpRules.Clear();
                    _hpAppliedCharIds.Clear();
                    return totalRules > 0 ? ("已清除 " + totalRules + " 条自定义单位血量规则") : "当前没有已保存的自定义血量规则";
                }

                case "trainer_detach":
                    SetSmartNoPauseEnabled(false, false);
                    return "ok";

                case "reset_all":
                {
                    CloseInGamePacketPicker(true);
                    // Note: intentionally preserve "smartNoPause" (and GUI TopMost) as user window preferences
                    string[] keys = {
                        "sunMax", "coinMax", "noCooldown", "packetOpenAll", "packetSelect",
                        "unlimitedFire", "plantInvincible", "oneHitKill", "zombieInvincible", "oneHitKillPlant", "zombieSpeed",
                        "noLose", "brainInvincible",
                        "autoCollectSun", "autoCollectCoin", "wavePaused", "noZombieSpawn",
                        "openAllLevel", "openAllCustom", "openGlove", "debugPanel",
                        "clearFog", "vaseXray", "conveyorFast", "slotFree", "noSleep", "freePlace", "expandSlots", "gemFree",
                        "freezeZombies", "dismemberEffect", "hammerFast", "shopFree", "clickEditHp", "fiveFoldPlant"
                    };
                    foreach (var k in keys) ApplyToggle(k, false);
                    HideHpModal(false);
                    _matchHpRules.Clear();
                    _globalHpRules.Clear();
                    _hpAppliedCharIds.Clear();

                    _customAccelSpeed = 1.5;
                    var lc = GetActiveLevelControl();
                    if (lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X) && lc.checkBox2X.ButtonPressed)
                    {
                        ApplyCustomAccelSpeed(lc);
                    }
                    else
                    {
                        double baseScale = (lc != null && lc.levelConfig != null && GodotObject.IsInstanceValid(lc.levelConfig) && lc.levelConfig.baseTimeScale > 0.0)
                            ? lc.levelConfig.baseTimeScale : 1.0;
                        Global.TimeScale = baseScale;
                    }

                    Interlocked.Increment(ref _skipGeneration);

                    var restoredParts = new List<string>();
                    var tdm = TowerDefenseManager.Instance;
                    var gsm = GameSaveManager.Instance;
                    bool needSave = false;

                    if (_hasSunBackup && tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.GetSun() >= 0)
                    {
                        ulong curBattleId = GetCurrentBattleId();
                        if (curBattleId != 0 && curBattleId == _sunBackupBattleId)
                        {
                            tdm.SetSun(_sunBeforeEdit);
                            restoredParts.Add("阳光 " + _sunBeforeEdit);
                        }
                        _hasSunBackup = false;
                        _sunBackupBattleId = 0;
                    }

                    if (_hasCoinBackup && tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.coinBank != null && GodotObject.IsInstanceValid(tdm.coinBank))
                    {
                        tdm.coinBank.SetNum(_coinBeforeEdit);
                        restoredParts.Add("金币 " + _coinBeforeEdit);
                        _hasCoinBackup = false;
                        needSave = true;
                    }

                    if (_hasCrystalBackup && gsm != null && GodotObject.IsInstanceValid(gsm))
                    {
                        gsm.SetKeyValue("CrystalNum", Variant.From(_crystalBeforeEdit));
                        restoredParts.Add("钻石 " + _crystalBeforeEdit);
                        _hasCrystalBackup = false;
                        needSave = true;
                    }

                    if (_hasShovelBackup && !string.IsNullOrEmpty(_shovelBeforeEdit))
                    {
                        if (ApplyShovelInternal(_shovelBeforeEdit))
                        {
                            restoredParts.Add("铲子 " + _shovelBeforeEdit);
                            needSave = true;
                        }
                        _hasShovelBackup = false;
                        _shovelBeforeEdit = "";
                    }

                    if (needSave && gsm != null && GodotObject.IsInstanceValid(gsm))
                    {
                        try { gsm.Save(); } catch { }
                    }

                    return restoredParts.Count > 0
                        ? ("已重置修改项，并还原：" + string.Join(" / ", restoredParts))
                        : "已重置全部修改项（保留置顶与操作不暂停）";
                }

                default:
                    return "未知操作：" + name;
            }
        }

        private async Task SkipToWaveAsync(int targetWave)
        {
            int gen = Interlocked.Increment(ref _skipGeneration);
            var wave = TowerDefenseBattleFeatureWave.Instance;
            if (wave == null || !GodotObject.IsInstanceValid(wave)) return;
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree == null) return;

            if (!wave.waveStart) wave.waveStart = true;

            int guard = 0;
            while (gen == _skipGeneration && guard++ < 200)
            {
                if (!GodotObject.IsInstanceValid(wave)) break;
                if (wave.currentWave >= targetWave || wave.waveFinal) break;
                wave.timer = wave.nextWaveTime;
                wave.awaitSpawn = false;
                await tree.ToSignal(tree.CreateTimer(0.18, false, false, false), SceneTreeTimer.SignalName.Timeout);
            }
        }

        private async Task SkipToFinalWaveAsync()
        {
            int gen = Interlocked.Increment(ref _skipGeneration);
            var wave = TowerDefenseBattleFeatureWave.Instance;
            if (wave == null || !GodotObject.IsInstanceValid(wave)) return;
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree == null) return;

            if (!wave.waveStart) wave.waveStart = true;

            int guard = 0;
            while (gen == _skipGeneration && guard++ < 250)
            {
                if (!GodotObject.IsInstanceValid(wave)) break;
                if (wave.waveFinal) break;
                wave.timer = wave.nextWaveTime;
                wave.awaitSpawn = false;
                await tree.ToSignal(tree.CreateTimer(0.18, false, false, false), SceneTreeTimer.SignalName.Timeout);
            }
        }

        private void SyncCollectTimer()
        {
            bool need = _autoCollectSun || _autoCollectCoin;
            if (!need)
            {
                if (_collectTimer != null && GodotObject.IsInstanceValid(_collectTimer))
                {
                    _collectTimer.Stop();
                }
                return;
            }

            if (_collectTimer == null || !GodotObject.IsInstanceValid(_collectTimer))
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree?.Root == null) return;
                _collectTimer = new Godot.Timer
                {
                    Name = "PvzTrainerAutoCollectTimer",
                    WaitTime = 0.25,
                    OneShot = false,
                    Autostart = false,
                    ProcessMode = Node.ProcessModeEnum.Pausable
                };
                _collectTimer.Timeout += OnAutoCollectTick;
                tree.Root.AddChild(_collectTimer);
            }

            if (_collectTimer.IsStopped())
            {
                _collectTimer.Start();
            }
        }

        private void OnAutoCollectTick()
        {
            if (!_autoCollectSun && !_autoCollectCoin)
            {
                if (_collectTimer != null && GodotObject.IsInstanceValid(_collectTimer))
                {
                    _collectTimer.Stop();
                }
                return;
            }
            CollectDropsOnce(_autoCollectSun, _autoCollectCoin);
        }

        private int CollectDropsOnce(bool collectSun, bool collectCoin)
        {
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree == null) return 0;
            int count = 0;

            if (collectSun)
            {
                var suns = tree.GetNodesInGroup("Sun");
                for (int i = 0; i < suns.Count; i++)
                {
                    if (suns[i] is TowerDefenseSunBase sun && GodotObject.IsInstanceValid(sun) && !sun.die && !sun.isCollect)
                    {
                        try
                        {
                            sun.Collection();
                            count++;
                        }
                        catch { }
                    }
                }
            }

            if (collectCoin)
            {
                var coins = tree.GetNodesInGroup("Coin");
                for (int i = 0; i < coins.Count; i++)
                {
                    if (coins[i] is TowerDefenseCoinBase coin && GodotObject.IsInstanceValid(coin) && !coin.die && !coin.isCollect)
                    {
                        try
                        {
                            coin.Collection();
                            count++;
                        }
                        catch { }
                    }
                }
            }

            return count;
        }

        // ==================== NEW v1.7.0 FEATURES ====================

        private void ApplyFreezeZombies(bool enabled)
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                if (tdm != null && GodotObject.IsInstanceValid(tdm))
                {
                    tdm.pauseZombie = enabled;
                }
            }
            catch { }
        }

        private void ApplyDismemberEffect(bool enabled)
        {
            try
            {
                DismemberComponent.dismemberEnabled = enabled;
                if (enabled) DismemberComponent.InjectAll();
                else DismemberComponent.RemoveAll();
            }
            catch { }
        }

        private void SetHammerFastHook(bool enabled)
        {
            var tree = Engine.GetMainLoop() as SceneTree;
            if (enabled)
            {
                if (tree != null && !_hammerProcessFrameHooked)
                {
                    tree.ProcessFrame += OnHammerFastProcessFrame;
                    _hammerProcessFrameHooked = true;
                }
            }
            else
            {
                if (tree != null && _hammerProcessFrameHooked)
                {
                    tree.ProcessFrame -= OnHammerFastProcessFrame;
                    _hammerProcessFrameHooked = false;
                }
            }
        }

        private void OnHammerFastProcessFrame()
        {
            if (!_hammerFast) return;
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var hf = ctrl.GetFeature((StringName)"Hammer") as TowerDefenseBattleFeatureHammer;
                if (hf != null && GodotObject.IsInstanceValid(hf) && hf.hammerModeNode is TowerDefenseHammerMode hm && GodotObject.IsInstanceValid(hm))
                {
                    if (hm.isAttack) hm.isAttack = false;
                }
            }
            catch { }
        }

        private void SetShopFreeHook(bool enabled)
        {
            var tree = Engine.GetMainLoop() as SceneTree;
            if (enabled)
            {
                if (tree != null && !_shopProcessFrameHooked)
                {
                    tree.ProcessFrame += OnShopFreeProcessFrame;
                    _shopProcessFrameHooked = true;
                }
                ApplyShopFreeToScene(true);
            }
            else
            {
                if (tree != null && _shopProcessFrameHooked)
                {
                    tree.ProcessFrame -= OnShopFreeProcessFrame;
                    _shopProcessFrameHooked = false;
                }
                ApplyShopFreeToScene(false);
            }
        }

        private void OnShopFreeProcessFrame()
        {
            if (!_shopFree) return;
            ulong now = Time.GetTicksMsec();
            if (now - _lastShopFreeTickMsec < 300) return;
            _lastShopFreeTickMsec = now;
            ApplyShopFreeToScene(true);
        }

        private static T FindFirstNodeOfType<T>(Node root) where T : Node
        {
            if (root == null || !GodotObject.IsInstanceValid(root)) return null;
            if (root is T found) return found;
            int cnt = root.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                var res = FindFirstNodeOfType<T>(root.GetChild(i));
                if (res != null) return res;
            }
            return null;
        }

        private static void CollectNodesOfType<T>(Node root, List<T> output) where T : Node
        {
            if (root == null || !GodotObject.IsInstanceValid(root)) return;
            if (root is T match) output.Add(match);
            int cnt = root.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                CollectNodesOfType(root.GetChild(i), output);
            }
        }

        private void ApplyShopFreeToScene(bool enabled)
        {
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                var root = tree?.Root;
                if (enabled)
                {
                    if (root == null || !GodotObject.IsInstanceValid(root)) return;
                    // Shop is a DialogBoxBase mounted under DialogManager (child of tree.Root), NOT under tree.CurrentScene
                    var shop = FindFirstNodeOfType<Shop>(root);
                    if (shop == null || shop.config == null || shop.config.pageList == null) return;
                    bool changed = false;
                    for (int p = 0; p < shop.config.pageList.Count; p++)
                    {
                        var page = shop.config.pageList[p];
                        if (page == null || page.itemList == null) continue;
                        for (int i = 0; i < page.itemList.Count; i++)
                        {
                            var itemCfg = page.itemList[i];
                            if (itemCfg == null || itemCfg.stageList == null) continue;
                            for (int s = 0; s < itemCfg.stageList.Count; s++)
                            {
                                var stg = itemCfg.stageList[s];
                                if (stg == null || !GodotObject.IsInstanceValid(stg)) continue;
                                ulong sid = stg.GetInstanceId();
                                if (!_shopOriginalCosts.ContainsKey(sid))
                                {
                                    _shopOriginalCosts[sid] = stg.cost;
                                    _shopModifiedStages.Add(stg);
                                }
                                if (stg.cost != 0)
                                {
                                    stg.cost = 0;
                                    changed = true;
                                }
                            }
                        }
                    }
                    if (changed)
                    {
                        var items = new List<ShopItem>();
                        CollectNodesOfType(shop, items);
                        for (int i = 0; i < items.Count; i++)
                        {
                            try { items[i].Refresh(); } catch { }
                        }
                    }
                }
                else
                {
                    for (int i = 0; i < _shopModifiedStages.Count; i++)
                    {
                        var stg = _shopModifiedStages[i];
                        if (stg != null && GodotObject.IsInstanceValid(stg))
                        {
                            int orig;
                            if (_shopOriginalCosts.TryGetValue(stg.GetInstanceId(), out orig))
                            {
                                stg.cost = orig;
                            }
                        }
                    }
                    _shopModifiedStages.Clear();
                    _shopOriginalCosts.Clear();
                    if (root != null && GodotObject.IsInstanceValid(root))
                    {
                        var shop = FindFirstNodeOfType<Shop>(root);
                        if (shop != null)
                        {
                            var items = new List<ShopItem>();
                            CollectNodesOfType(shop, items);
                            for (int i = 0; i < items.Count; i++)
                            {
                                try { items[i].Refresh(); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private string CharmAllZombies()
        {
            int count = 0;
            try
            {
                var reg = TowerDefenseManager.Instance?.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return "当前不在战斗关卡中";
                var list = reg.GetCleanCharactersList();
                if (list == null) return "当前场上没有僵尸";
                var snapshot = new List<TowerDefenseZombie>();
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is TowerDefenseZombie z && GodotObject.IsInstanceValid(z) && !z.die && z.camp != TowerDefenseEnum.CHARACTER_CAMP.PLANT)
                    {
                        snapshot.Add(z);
                    }
                }
                for (int i = 0; i < snapshot.Count; i++)
                {
                    try
                    {
                        // -1.0 means permanent hypnosis in TowerDefenseCharacterBuffHypnoses.Step (0.0 expires immediately on next frame)
                        snapshot[i].Hypnoses(-1.0, false, null);
                        count++;
                    }
                    catch { }
                }
            }
            catch { }
            return count > 0 ? ("已永久魅惑全场 " + count + " 只僵尸") : "当前场上没有可魅惑的敌方僵尸";
        }

        private string StripAllZombieArmor()
        {
            int count = 0;
            try
            {
                var reg = TowerDefenseManager.Instance?.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return "当前不在战斗关卡中";
                var list = reg.GetCleanCharactersList();
                if (list == null) return "当前场上没有僵尸";
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is TowerDefenseZombie z && GodotObject.IsInstanceValid(z) && !z.die && z.camp != TowerDefenseEnum.CHARACTER_CAMP.PLANT)
                    {
                        try
                        {
                            if (z.HasShield() || z.HasHelm() || (z.GetArmor() != null && z.GetArmor().Count > 0))
                            {
                                z.ClearArmorAll();
                                count++;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return count > 0 ? ("已清空 " + count + " 只僵尸的全部护甲") : "当前场上没有带护甲的敌方僵尸";
        }

        private string HealAllPlants()
        {
            int count = 0;
            try
            {
                var reg = TowerDefenseManager.Instance?.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return "当前不在战斗关卡中";
                var list = reg.GetCleanCharactersList();
                if (list == null) return "当前场上没有植物";
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] is TowerDefensePlant p && GodotObject.IsInstanceValid(p) && !p.die && p.camp == TowerDefenseEnum.CHARACTER_CAMP.PLANT)
                    {
                        try
                        {
                            double maxHp = p.GetTotalHitPoint();
                            double curHp = p.GetCurrentHitPoint();
                            if (maxHp > curHp && maxHp > 0.0)
                            {
                                p.Health(maxHp - curHp);
                                count++;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return count > 0 ? ("已将 " + count + " 株受损植物恢复满血") : "当前场上所有植物均已满血";
        }

        private string FinishLookStarObjective()
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                var ctrl = tdm?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var ls = ctrl.GetFeature((StringName)"LookStar") as TowerDefenseBattleFeatureLookStar;
                if (ls == null || !GodotObject.IsInstanceValid(ls) || ls.config == null || ls.config.checkList == null)
                {
                    return "当前关卡不是观星模式";
                }
                int planted = 0;
                for (int i = 0; i < ls.config.checkList.Count; i++)
                {
                    var chk = ls.config.checkList[i];
                    if (chk == null || string.IsNullOrEmpty(chk.packetName)) continue;
                    var cell = TowerDefenseManager.GetMapCell(chk.gridPos);
                    if (cell == null || !GodotObject.IsInstanceValid(cell)) continue;
                    if (cell.HasCharacter(chk.packetName)) continue;
                    try
                    {
                        var pktCfg = TowerDefenseManager.GetPacketConfig(chk.packetName);
                        var pos = TowerDefenseManager.GetMapCellPlantPos(chk.gridPos);
                        var ch = TowerDefenseCharacter.CreateCharacter(chk.packetName, pos, chk.gridPos, 0.0, null);
                        if (ch != null && GodotObject.IsInstanceValid(ch))
                        {
                            cell.CharacterPlant(pktCfg, ch, true, false);
                            planted++;
                        }
                    }
                    catch { }
                }
                try { ls.FreshGround(); } catch { }
                return planted > 0 ? ("已自动补齐 " + planted + " 株观星阵型植物") : "观星阵型已全部满足";
            }
            catch (Exception ex)
            {
                return "观星自动补齐失败：" + ex.Message;
            }
        }

        private string ClearAllWarningLines()
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var wl = ctrl.GetFeature((StringName)"WarningLine") as TowerDefenseBattleFeatureWarningLine;
                if (wl == null || !GodotObject.IsInstanceValid(wl)) return "当前关卡没有警戒红线";
                var mi = typeof(TowerDefenseBattleFeatureWarningLine).GetMethod("ClearWarningLines", BindingFlags.Instance | BindingFlags.NonPublic);
                mi?.Invoke(wl, null);
                return "已移除当前关卡的全部警戒红线";
            }
            catch (Exception ex)
            {
                return "移除警戒线失败：" + ex.Message;
            }
        }

        private string ChangePortalPositions()
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var portal = ctrl.GetFeature((StringName)"Portal") as TowerDefenseBattleFeaturePortal;
                if (portal == null || !GodotObject.IsInstanceValid(portal)) return "当前关卡没有传送门";
                portal.PortalChangePos();
                return "已重随场上全部传送门位置";
            }
            catch (Exception ex)
            {
                return "重随传送门失败：" + ex.Message;
            }
        }

        private string ClearAllPortals()
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var portal = ctrl.GetFeature((StringName)"Portal") as TowerDefenseBattleFeaturePortal;
                if (portal == null || !GodotObject.IsInstanceValid(portal)) return "当前关卡没有传送门";
                int cnt = 0;
                if (portal.portalList != null)
                {
                    for (int i = 0; i < portal.portalList.Count; i++)
                    {
                        var p = portal.portalList[i];
                        if (p != null && GodotObject.IsInstanceValid(p))
                        {
                            p.QueueFree();
                            cnt++;
                        }
                    }
                    portal.portalList.Clear();
                }
                return cnt > 0 ? ("已清除 " + cnt + " 个传送门") : "当前场上没有传送门";
            }
            catch (Exception ex)
            {
                return "清除传送门失败：" + ex.Message;
            }
        }

        private string ShuffleGemBoard()
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var gem = ctrl.GetFeature((StringName)"GemMatch") as TowerDefenseBattleFeatureGemMatch;
                if (gem == null || !GodotObject.IsInstanceValid(gem)) return "当前关卡不是宝石迷阵模式";
                gem.ShuffleBoard(0);
                return "已重新洗牌宝石迷阵棋盘";
            }
            catch (Exception ex)
            {
                return "洗牌失败：" + ex.Message;
            }
        }

        private string FillGemHoles()
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                var ctrl = tdm?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var gem = ctrl.GetFeature((StringName)"GemMatch") as TowerDefenseBattleFeatureGemMatch;
                if (gem == null || !GodotObject.IsInstanceValid(gem)) return "当前关卡不是宝石迷阵模式";
                var mi = typeof(TowerDefenseBattleFeatureGemMatch).GetMethod("ExecuteFillHole", BindingFlags.Instance | BindingFlags.NonPublic);
                if (mi == null) return "未找到补坑接口";
                bool ok = (bool)(mi.Invoke(gem, new object[] { tdm.GetLocalSunAccountId() }) ?? false);
                return ok ? "已填补棋盘坑洞" : "当前没有坑洞或棋盘正在动画中";
            }
            catch (Exception ex)
            {
                return "补坑失败：" + ex.Message;
            }
        }

        private string CompleteGemObjective()
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var gem = ctrl.GetFeature((StringName)"GemMatch") as TowerDefenseBattleFeatureGemMatch;
                if (gem == null || !GodotObject.IsInstanceValid(gem) || gem.config == null) return "当前关卡不是宝石迷阵模式";
                if (gem.config.clearMatchCount > 0 && gem.currentMatchCount < gem.config.clearMatchCount)
                {
                    gem.currentMatchCount = gem.config.clearMatchCount;
                }
                if (gem.config.clearMatchValue > 0 && gem.currentMatchValue < gem.config.clearMatchValue)
                {
                    gem.currentMatchValue = gem.config.clearMatchValue;
                }
                var mi = typeof(TowerDefenseBattleFeatureGemMatch).GetMethod("TryCompleteMatchObjective", BindingFlags.Instance | BindingFlags.NonPublic);
                mi?.Invoke(gem, null);
                return "已触发宝石迷阵目标达成";
            }
            catch (Exception ex)
            {
                return "触发消除目标失败：" + ex.Message;
            }
        }

        private string TriggerSlotSpin()
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var slot = ctrl.GetFeature((StringName)"SlotMachine") as TowerDefenseBattleFeatureSlotMachine;
                if (slot == null || !GodotObject.IsInstanceValid(slot)) return "当前关卡没有老虎机";
                slot.cooldownTimer = 0.0;
                slot.RequestSpin();
                return "已触发老虎机开转";
            }
            catch (Exception ex)
            {
                return "触发老虎机失败：" + ex.Message;
            }
        }

        private string CompleteSlotObjective()
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                var ctrl = tdm?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return "当前不在战斗关卡中";
                var slot = ctrl.GetFeature((StringName)"SlotMachine") as TowerDefenseBattleFeatureSlotMachine;
                if (slot == null || !GodotObject.IsInstanceValid(slot)) return "当前关卡没有老虎机";
                if (slot.clearSunReward > 0 && tdm.GetSun() < slot.clearSunReward)
                {
                    tdm.SetSun(slot.clearSunReward);
                }
                bool ok = slot.TryCompleteObjective();
                return ok ? "已达成老虎机收集目标" : "当前老虎机暂无可结算目标";
            }
            catch (Exception ex)
            {
                return "结算老虎机目标失败：" + ex.Message;
            }
        }

        private List<string> GetAvailableShovelNames()
        {
            var res = new List<string>();
            try
            {
                var arr = ShovelCommand.GetShovelNames();
                if (arr != null)
                {
                    for (int i = 0; i < arr.Count; i++)
                    {
                        string s = arr[i].ToString();
                        if (!string.IsNullOrWhiteSpace(s)) res.Add(s);
                    }
                }
            }
            catch { }
            return res;
        }

        private static bool ApplyShovelInternal(string shovelName)
        {
            var cfg = TowerDefenseManager.GetShovel(shovelName);
            if (cfg == null) return false;
            ShovelCommand.currentShovel = shovelName;
            var gsm = GameSaveManager.Instance;
            if (gsm != null && GodotObject.IsInstanceValid(gsm))
            {
                gsm.SetKeyValue("CurrentShovel", Variant.From(shovelName));
            }
            try
            {
                var mi = typeof(ShovelCommand).GetMethod("_UpdateShovelManager", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                mi?.Invoke(null, new object[] { cfg });
            }
            catch { }
            return true;
        }

        private string SetShovelByName(string shovelName)
        {
            try
            {
                string trimmed = (shovelName ?? "").Trim();
                if (string.IsNullOrEmpty(trimmed)) return "请输入或选择一个铲子名称";
                if (TowerDefenseManager.GetShovel(trimmed) == null)
                {
                    return "未找到铲子：" + trimmed;
                }
                if (!_hasShovelBackup)
                {
                    string prev = "";
                    try { prev = ShovelCommand._GetCurrentShovel() ?? ShovelCommand.currentShovel ?? ""; } catch { }
                    if (!string.IsNullOrEmpty(prev))
                    {
                        _shovelBeforeEdit = prev;
                        _hasShovelBackup = true;
                    }
                }
                if (!ApplyShovelInternal(trimmed))
                {
                    return "切换铲子失败：" + trimmed;
                }
                return "已切换铲子为：" + trimmed;
            }
            catch (Exception ex)
            {
                return "切换铲子失败：" + ex.Message;
            }
        }

        private string OpenInGamePacketPicker()
        {
            try
            {
                var tdm = TowerDefenseManager.Instance;
                var ctrl = (tdm != null && GodotObject.IsInstanceValid(tdm)) ? tdm.currentControl : null;
                var tree = Engine.GetMainLoop() as SceneTree;

                if (tdm == null || !GodotObject.IsInstanceValid(tdm) || ctrl == null || !GodotObject.IsInstanceValid(ctrl) || !tdm.IsGameRunning() || tree == null)
                {
                    return "请先进入战斗关卡后再唤起内置选卡界面";
                }

                if (ctrl.isView)
                {
                    try { DisplayServer.WindowMoveToForeground(); } catch { }
                    return "当前已处于开局选卡阶段，请直接在游戏内选卡";
                }

                var seedBank = tdm.GetSeedBank();
                var conv = ctrl.GetFeature((StringName)"ConveyorBelt") as TowerDefenseBattleFeatureConveyorBelt;
                bool hasVisibleSeedBank = seedBank != null && GodotObject.IsInstanceValid(seedBank) && seedBank.IsVisibleInTree();
                bool conveyorMode = !hasVisibleSeedBank && conv != null && GodotObject.IsInstanceValid(conv);
                if (!conveyorMode && (seedBank == null || !GodotObject.IsInstanceValid(seedBank)))
                {
                    return "当前关卡既没有卡槽也没有传送带，无法唤起选卡界面";
                }

                if (_midBattlePickerActive)
                {
                    if (_pickerControl == ctrl && _pickerFeature != null && GodotObject.IsInstanceValid(_pickerFeature)
                        && _pickerFeature.packetBank != null && GodotObject.IsInstanceValid(_pickerFeature.packetBank))
                    {
                        try { DisplayServer.WindowMoveToForeground(); } catch { }
                        return _midBattlePickerConveyorMode
                            ? "传送带选卡界面已打开，点击卡牌即可加入列表（可连选/重复选），选好后点「一起摇滚吧」"
                            : "内置选卡界面已打开，选好后请点击面板上的「一起摇滚吧」恢复战斗";
                    }
                    CloseInGamePacketPicker(false);
                }

                // Release any card currently picked up on the cursor
                var pickCtrl = tdm.GetPacketPickControl();
                if (pickCtrl != null && GodotObject.IsInstanceValid(pickCtrl) && pickCtrl.IsPicking())
                {
                    try { pickCtrl.PacketPickRelease(); } catch { }
                }

                // Obtain or dynamically attach native PacketBank feature (never trigger SeedBank dependency in conveyor levels)
                var feat = ctrl.GetFeature((StringName)"PacketBank") as TowerDefenseBattleFeaturePacketBank;
                bool addedDynamically = false;
                if (feat == null || !GodotObject.IsInstanceValid(feat))
                {
                    if (conveyorMode)
                    {
                        if (_conveyorTempPacketBankCtrl == ctrl && _conveyorTempPacketBankFeature != null && GodotObject.IsInstanceValid(_conveyorTempPacketBankFeature))
                        {
                            feat = _conveyorTempPacketBankFeature;
                        }
                        else
                        {
                            DestroyConveyorTempPacketBank();
                            feat = new TowerDefenseBattleFeaturePacketBank();
                            feat.control = ctrl;
                            feat.Init(new Godot.Collections.Dictionary());
                            _conveyorTempPacketBankFeature = feat;
                            _conveyorTempPacketBankCtrl = ctrl;
                            addedDynamically = true;
                        }
                    }
                    else
                    {
                        ctrl.AddFeature((StringName)"PacketBank", new Godot.Collections.Dictionary());
                        feat = ctrl.GetFeature((StringName)"PacketBank") as TowerDefenseBattleFeaturePacketBank;
                        addedDynamically = true;
                    }
                }

                if (feat == null || !GodotObject.IsInstanceValid(feat) || feat.packetBank == null || !GodotObject.IsInstanceValid(feat.packetBank))
                {
                    return "当前关卡无法初始化内置选卡面板";
                }

                var pb = feat.packetBank;
                pb.seedBank = conveyorMode ? null : seedBank;

                // Ensure native category/button signals are connected on dynamically added or skipped PacketBank
                try
                {
                    var sigField = typeof(TowerDefenseBattleFeaturePacketBank).GetField("_signalsConnected", BindingFlags.Instance | BindingFlags.NonPublic);
                    bool connected = sigField != null && (bool)sigField.GetValue(feat);
                    if (!connected)
                    {
                        var connMethod = typeof(TowerDefenseBattleFeaturePacketBank).GetMethod("_ConnectPacketBankSignals", BindingFlags.Instance | BindingFlags.NonPublic);
                        connMethod?.Invoke(feat, null);
                    }
                }
                catch (Exception ex)
                {
                    LogWarnThrottled("picker_connect_signals", ex);
                }

                // Save pause/time/process state and pause the battlefield while keeping SeedBank & PacketBank interactive
                _pickerPrevPaused = tree.Paused;
                _pickerPrevTimeScale = Engine.TimeScale;
                _pickerPrevPacketBankMode = pb.ProcessMode;
                _pickerPacketBankLayer = pb.GetParent() as CanvasLayer;
                if (_pickerPacketBankLayer != null && GodotObject.IsInstanceValid(_pickerPacketBankLayer))
                {
                    _pickerPrevPacketBankLayerMode = _pickerPacketBankLayer.ProcessMode;
                    _pickerPacketBankLayer.ProcessMode = Node.ProcessModeEnum.Always;
                }
                pb.ProcessMode = Node.ProcessModeEnum.Always;
                Engine.TimeScale = 1.0;
                tree.Paused = true;

                _pickerControl = ctrl;
                _pickerFeature = feat;
                _pickerSeedBank = conveyorMode ? null : seedBank;
                _midBattlePickerConveyorMode = conveyorMode;
                _pickerConveyor = conveyorMode ? conv : null;
                _midBattlePickerActive = true;

                if (!conveyorMode && seedBank != null && GodotObject.IsInstanceValid(seedBank))
                {
                    _pickerPrevSeedBankMode = seedBank.ProcessMode;
                    seedBank.ProcessMode = Node.ProcessModeEnum.Always;
                    // Switch SeedBank into native pick mode (saves existing cooldowns & lets player click top cards to remove)
                    seedBank.Prepare();

                    // Convert newly added cards (added while IsGameRunning()==true) to pick-mode DeletePacket too
                    if (seedBank.packetContainer != null && GodotObject.IsInstanceValid(seedBank.packetContainer))
                    {
                        seedBank.packetContainer.ChildEnteredTree += OnPickerSeedCardEntered;
                        _pickerSeedChildHooked = true;
                    }
                }
                else if (conveyorMode)
                {
                    _conveyorPickedQueue.Clear();
                    if (!_conveyorPickerProcessFrameHooked)
                    {
                        tree.ProcessFrame += OnConveyorPickerProcessFrame;
                        _conveyorPickerProcessFrameHooked = true;
                    }
                }

                pb.TreeExiting += OnPickerNodeTreeExiting;
                _pickerTreeExitingHooked = true;

                // Populate card pool AFTER seedBank.Prepare() so already-selected cards appear dimmed properly
                bool isIzm = tdm.IsIZMMode() || tdm.IsIZM2Mode();
                var cm = CommandManager.Instance;
                bool openAll = cm != null && GodotObject.IsInstanceValid(cm) && cm.debugPacketOpenAll;

                if (openAll)
                {
                    var totalData = TowerDefenseManager.GetPacketBankData("Total");
                    if (totalData != null && GodotObject.IsInstanceValid(totalData))
                    {
                        feat.SetPacketBankData(totalData);
                    }
                    if (pb.cardZombie != null && GodotObject.IsInstanceValid(pb.cardZombie)) pb.cardZombie.Visible = true;
                    if (pb.cardItem != null && GodotObject.IsInstanceValid(pb.cardItem)) pb.cardItem.Visible = true;
                    if (pb.cardGraveStone != null && GodotObject.IsInstanceValid(pb.cardGraveStone)) pb.cardGraveStone.Visible = true;
                }
                else if (conveyorMode || addedDynamically || feat.packetBankData == null || !GodotObject.IsInstanceValid(feat.packetBankData))
                {
                    string bankKey = (feat.config != null && !string.IsNullOrEmpty(feat.config.packetBankType))
                        ? feat.config.packetBankType
                        : (isIzm ? "GeneralZombie" : "GeneralPlant");
                    var data = TowerDefenseManager.GetPacketBankData(bankKey)
                        ?? TowerDefenseManager.GetPacketBankData(isIzm ? "GeneralZombie" : "GeneralPlant")
                        ?? TowerDefenseManager.GetPacketBankData("Total");
                    if (data != null && GodotObject.IsInstanceValid(data))
                    {
                        feat.SetPacketBankData(data);
                    }
                    if (conveyorMode)
                    {
                        var gInst = Global.Instance;
                        string enterMode = (gInst != null && GodotObject.IsInstanceValid(gInst)) ? (gInst.enterLevelMode ?? "") : "";
                        bool showSpecial = string.Equals(enterMode, "OnlineLevel", StringComparison.Ordinal)
                            || string.Equals(enterMode, "LoadLevel", StringComparison.Ordinal)
                            || string.Equals(enterMode, "DiyLevel", StringComparison.Ordinal);
                        if (pb.cardZombie != null && GodotObject.IsInstanceValid(pb.cardZombie)) pb.cardZombie.Visible = showSpecial;
                        if (pb.cardItem != null && GodotObject.IsInstanceValid(pb.cardItem)) pb.cardItem.Visible = showSpecial;
                        if (pb.cardGraveStone != null && GodotObject.IsInstanceValid(pb.cardGraveStone)) pb.cardGraveStone.Visible = showSpecial;
                    }
                }
                else
                {
                    string cat = !string.IsNullOrEmpty(feat.currentCategory)
                        ? feat.currentCategory
                        : (isIzm ? "Zombie" : "White");
                    feat.CategoryChoose(cat, true);
                }

                // Rewire RockButton to our confirm handler (do NOT emit pre-battle OnChooseOver!) and hide ViewButton
                _pickerRockButton = pb.translate != null && GodotObject.IsInstanceValid(pb.translate)
                    ? pb.translate.GetNodeOrNull<NinePatchButtonBase>("RockButton")
                    : null;
                if (_pickerRockButton != null && GodotObject.IsInstanceValid(_pickerRockButton))
                {
                    _pickerRockButton.OnPressed -= feat.RockButtonPressed;
                    _pickerRockButton.OnPressed += OnMidBattlePickerConfirm;
                }

                _pickerViewButton = pb.translate != null && GodotObject.IsInstanceValid(pb.translate)
                    ? pb.translate.GetNodeOrNull<CanvasItem>("ViewButton")
                    : null;
                if (_pickerViewButton != null && GodotObject.IsInstanceValid(_pickerViewButton))
                {
                    _pickerPrevViewButtonVisible = _pickerViewButton.Visible;
                    _pickerViewButton.Visible = false;
                }

                if (conveyorMode && pb.translate != null && GodotObject.IsInstanceValid(pb.translate))
                {
                    _pickerReSelectButton = pb.translate.GetNodeOrNull<CanvasItem>("ReSelectButton");
                    if (_pickerReSelectButton != null && GodotObject.IsInstanceValid(_pickerReSelectButton))
                    {
                        _pickerPrevReSelectVisible = _pickerReSelectButton.Visible;
                        _pickerReSelectButton.Visible = false;
                    }
                    _pickerPacketGroup = pb.translate.GetNodeOrNull<CanvasItem>("PacketGroup");
                    if (_pickerPacketGroup != null && GodotObject.IsInstanceValid(_pickerPacketGroup))
                    {
                        _pickerPrevPacketGroupVisible = _pickerPacketGroup.Visible;
                        _pickerPacketGroup.Visible = false;
                    }
                }

                var legacyShop = pb.GetNodeOrNull<CanvasItem>("ShopButton");
                if (legacyShop != null && GodotObject.IsInstanceValid(legacyShop)) legacyShop.Visible = false;
                var legacyAlmanac = pb.GetNodeOrNull<CanvasItem>("AlmanacButton");
                if (legacyAlmanac != null && GodotObject.IsInstanceValid(legacyAlmanac)) legacyAlmanac.Visible = false;

                // Slide native PacketBank panel onto screen
                pb.Visible = true;
                if (pb.translate != null && GodotObject.IsInstanceValid(pb.translate)) pb.translate.Visible = true;

                string enterAnim = pb.mobilePreset ? "MobileEnter" : "Enter";
                if (pb.packetBankAnimationPlayer != null && GodotObject.IsInstanceValid(pb.packetBankAnimationPlayer)
                    && pb.packetBankAnimationPlayer.HasAnimation(enterAnim))
                {
                    pb.packetBankAnimationPlayer.Play(enterAnim);
                }
                else if (pb.translate != null && GodotObject.IsInstanceValid(pb.translate))
                {
                    pb.translate.Position = pb.mobilePreset ? new Vector2(210f, 72f) : new Vector2(0f, 86f);
                }

                if (conveyorMode)
                {
                    ShowConveyorPickerBarUI(pb.mobilePreset);
                }

                try { DisplayServer.WindowMoveToForeground(); } catch { }
                return conveyorMode
                    ? "已暂停战斗并唤起传送带选卡（可多选/连选同卡，点「一起摇滚吧」立即加入传送带）"
                    : "已暂停战斗并唤起内置选卡界面（点顶部卡槽可退卡，选完点「一起摇滚吧」恢复战斗）";
            }
            catch (Exception ex)
            {
                CloseInGamePacketPicker(true);
                return "唤起内置选卡界面失败：" + ex.Message;
            }
        }

        private void OnConveyorPickerProcessFrame()
        {
            if (!_midBattlePickerActive || !_midBattlePickerConveyorMode) return;
            var feat = _pickerFeature;
            if (feat == null || !GodotObject.IsInstanceValid(feat) || feat.packetList == null) return;
            try
            {
                for (int i = 0; i < feat.packetList.Count; i++)
                {
                    var pkt = feat.packetList[i];
                    if (pkt == null || !GodotObject.IsInstanceValid(pkt)) continue;
                    pkt.OnPressed -= OnConveyorPickerCardPressed;
                    pkt.OnPressed += OnConveyorPickerCardPressed;
                    if (pkt.select)
                    {
                        pkt.Reset();
                    }
                    if (pkt.button != null && GodotObject.IsInstanceValid(pkt.button))
                    {
                        pkt.button.MouseFilter = Control.MouseFilterEnum.Pass;
                    }
                }
            }
            catch { }
        }

        private void OnConveyorPickerCardPressed(TowerDefenseInGamePacketShow pkt)
        {
            if (!_midBattlePickerActive || !_midBattlePickerConveyorMode) return;
            if (pkt == null || !GodotObject.IsInstanceValid(pkt) || pkt.config == null || !GodotObject.IsInstanceValid(pkt.config)) return;
            try
            {
                string key = pkt.config.saveKey ?? "";
                if (string.IsNullOrEmpty(key)) return;
                string rawName = !string.IsNullOrEmpty(pkt.config.name) ? TranslateSafe(pkt.config.name) : "";
                string displayName = string.IsNullOrWhiteSpace(rawName) ? key : rawName;
                _conveyorPickedQueue.Add((key, displayName));
                pkt.Reset();
                pkt.alive = true;
                if (pkt.button != null && GodotObject.IsInstanceValid(pkt.button))
                {
                    pkt.button.MouseFilter = Control.MouseFilterEnum.Pass;
                }
                UpdateConveyorPickerBarUI();
            }
            catch { }
        }

        private void DestroyConveyorTempPacketBank()
        {
            var feat = _conveyorTempPacketBankFeature;
            _conveyorTempPacketBankFeature = null;
            _conveyorTempPacketBankCtrl = null;
            if (feat != null && GodotObject.IsInstanceValid(feat))
            {
                try { feat.Destroy(); } catch { }
            }
        }

        private void InsertConveyorPriorityPacket(TowerDefenseBattleFeatureConveyorBelt conv, TowerDefenseLevelPacketConfig lpc)
        {
            if (conv == null || !GodotObject.IsInstanceValid(conv) || lpc == null) return;
            if (conv.packetPrioritySpawnList == null)
            {
                conv.packetPrioritySpawnList = new Godot.Collections.Array<TowerDefenseLevelPacketConfig>();
            }

            // Prune trainer priority entries already consumed by ConveyorBelt.Spawn()
            for (int i = _conveyorTrainerPriorityQueue.Count - 1; i >= 0; i--)
            {
                if (!conv.packetPrioritySpawnList.Contains(_conveyorTrainerPriorityQueue[i]))
                {
                    _conveyorTrainerPriorityQueue.RemoveAt(i);
                }
            }

            int insertIdx = 0;
            for (int i = 0; i < conv.packetPrioritySpawnList.Count; i++)
            {
                if (_conveyorTrainerPriorityQueue.Contains(conv.packetPrioritySpawnList[i]))
                {
                    insertIdx = i + 1;
                }
            }

            conv.packetPrioritySpawnList.Insert(insertIdx, lpc);
            _conveyorTrainerPriorityQueue.Add(lpc);
        }

        private string ApplyConveyorPickedQueue(TowerDefenseBattleFeatureConveyorBelt conv, List<(string SaveKey, string DisplayName)> picked)
        {
            if (conv == null || !GodotObject.IsInstanceValid(conv) || picked == null || picked.Count == 0)
            {
                return "";
            }

            int maxCount = (conv.config != null && conv.config.maxPacketCount > 0) ? conv.config.maxPacketCount : 10;
            int immediateAdded = 0;
            int queuedCount = 0;

            for (int i = 0; i < picked.Count; i++)
            {
                string saveKey = picked[i].SaveKey;
                if (string.IsNullOrEmpty(saveKey)) continue;

                int curCount = (conv.conveyorBeltManager != null && GodotObject.IsInstanceValid(conv.conveyorBeltManager))
                    ? conv.conveyorBeltManager.GetPacketCount()
                    : maxCount;

                if (curCount < maxCount)
                {
                    var baseCfg = TowerDefenseManager.GetPacketConfig(saveKey);
                    if (baseCfg != null && GodotObject.IsInstanceValid(baseCfg))
                    {
                        var runtimeCfg = baseCfg.CreateSpawnRuntimeCopy() ?? baseCfg;
                        var spawned = conv.SpawnPacket(runtimeCfg);
                        if (spawned != null && GodotObject.IsInstanceValid(spawned))
                        {
                            if (immediateAdded > 0 && conv.conveyorBeltManager != null && GodotObject.IsInstanceValid(conv.conveyorBeltManager))
                            {
                                if (conv.conveyorBeltManager.isMobileUI)
                                {
                                    spawned.Position = new Vector2(spawned.Position.X, spawned.Position.Y + immediateAdded * 61f);
                                }
                                else
                                {
                                    spawned.Position = new Vector2(spawned.Position.X + immediateAdded * 61f, spawned.Position.Y);
                                }
                            }
                            if (Global.IsMultiplayerMode && MultiPlayerManager.IsHost && MultiPlayerManager.Instance != null)
                            {
                                try { MultiPlayerManager.Instance.SendConveyorSpawn(runtimeCfg.saveKey, conv.config?.type ?? ""); } catch { }
                            }
                            immediateAdded++;
                            continue;
                        }
                    }
                }

                var lpc = new TowerDefenseLevelPacketConfig();
                lpc.packetName = saveKey;
                InsertConveyorPriorityPacket(conv, lpc);
                queuedCount++;
            }

            if (immediateAdded > 0 && queuedCount > 0)
            {
                return $"传送带已立即追加 {immediateAdded} 张卡牌，其余 {queuedCount} 张将在传送带下次发牌时依次出现";
            }
            if (immediateAdded > 0)
            {
                return $"已将 {immediateAdded} 张选中卡牌立即添加到传送带末尾";
            }
            if (queuedCount > 0)
            {
                return $"传送带已满，已将 {queuedCount} 张选中卡牌排入下一次发牌队列";
            }
            return "";
        }

        private void OnPickerSeedCardEntered(Node node)
        {
            if (!_midBattlePickerActive) return;
            if (node is TowerDefenseInGamePacketShow pkt && GodotObject.IsInstanceValid(pkt))
            {
                var sb = _pickerSeedBank;
                Callable.From(() => ConvertNewSeedCardToPickMode(pkt, sb)).CallDeferred();
            }
        }

        private void ConvertNewSeedCardToPickMode(TowerDefenseInGamePacketShow pkt, TowerDefenseInGameSeedBank sb)
        {
            if (!_midBattlePickerActive) return;
            if (pkt == null || !GodotObject.IsInstanceValid(pkt) || sb == null || !GodotObject.IsInstanceValid(sb)) return;
            try
            {
                pkt.alive = true;
                pkt.@lock = false;
                pkt.onlyDraw = false;
                pkt.enforceRuntimeAvailabilityOnPress = false;
                pkt.start = false;
                if (pkt.coldDownProgressBar != null && GodotObject.IsInstanceValid(pkt.coldDownProgressBar))
                {
                    pkt.coldDownProgressBar.Visible = false;
                }
                var tdm = TowerDefenseManager.Instance;
                var pickCtrl = (tdm != null && GodotObject.IsInstanceValid(tdm)) ? tdm.GetPacketPickControl() : null;
                if (pickCtrl != null && GodotObject.IsInstanceValid(pickCtrl))
                {
                    pkt.OnPressed -= pickCtrl.PickPacket;
                }
                pkt.OnPressed -= sb.DeletePacket;
                pkt.OnPressed += sb.DeletePacket;
            }
            catch { }
        }

        private void OnPickerNodeTreeExiting()
        {
            if (_midBattlePickerActive)
            {
                CloseInGamePacketPicker(false);
            }
        }

        private void OnMidBattlePickerConfirm()
        {
            CloseInGamePacketPicker(true);
        }

        private void CloseInGamePacketPicker(bool restoreBattle)
        {
            if (!_midBattlePickerActive) return;
            _midBattlePickerActive = false;

            bool conveyorMode = _midBattlePickerConveyorMode;
            var conv = _pickerConveyor;
            var pickedSnapshot = (conveyorMode && _conveyorPickedQueue.Count > 0)
                ? new List<(string SaveKey, string DisplayName)>(_conveyorPickedQueue)
                : null;
            var reSelectBtn = _pickerReSelectButton;
            bool prevReSelectVis = _pickerPrevReSelectVisible;
            var packetGroup = _pickerPacketGroup;
            bool prevPacketGroupVis = _pickerPrevPacketGroupVisible;
            bool unhookConvFrame = _conveyorPickerProcessFrameHooked;

            var feat = _pickerFeature;
            var seedBank = _pickerSeedBank;
            var rockBtn = _pickerRockButton;
            var viewBtn = _pickerViewButton;
            bool prevViewVis = _pickerPrevViewButtonVisible;
            bool prevPaused = _pickerPrevPaused;
            double prevTimeScale = _pickerPrevTimeScale;
            var prevSeedMode = _pickerPrevSeedBankMode;
            var prevPbMode = _pickerPrevPacketBankMode;
            var pbLayer = _pickerPacketBankLayer;
            var prevLayerMode = _pickerPrevPacketBankLayerMode;
            bool unhookChild = _pickerSeedChildHooked;
            bool unhookExit = _pickerTreeExitingHooked;

            _midBattlePickerConveyorMode = false;
            _pickerConveyor = null;
            _pickerReSelectButton = null;
            _pickerPacketGroup = null;
            _conveyorPickerProcessFrameHooked = false;
            _conveyorPickedQueue.Clear();

            _pickerControl = null;
            _pickerFeature = null;
            _pickerSeedBank = null;
            _pickerRockButton = null;
            _pickerViewButton = null;
            _pickerPacketBankLayer = null;
            _pickerSeedChildHooked = false;
            _pickerTreeExitingHooked = false;

            HideConveyorPickerBarUI();

            try
            {
                if (unhookConvFrame)
                {
                    var t = Engine.GetMainLoop() as SceneTree;
                    if (t != null) t.ProcessFrame -= OnConveyorPickerProcessFrame;
                }
            }
            catch { }

            try
            {
                if (conveyorMode && feat != null && GodotObject.IsInstanceValid(feat) && feat.packetList != null)
                {
                    for (int i = 0; i < feat.packetList.Count; i++)
                    {
                        var pkt = feat.packetList[i];
                        if (pkt != null && GodotObject.IsInstanceValid(pkt))
                        {
                            pkt.OnPressed -= OnConveyorPickerCardPressed;
                        }
                    }
                }
            }
            catch { }

            try
            {
                if (unhookChild && seedBank != null && GodotObject.IsInstanceValid(seedBank)
                    && seedBank.packetContainer != null && GodotObject.IsInstanceValid(seedBank.packetContainer))
                {
                    seedBank.packetContainer.ChildEnteredTree -= OnPickerSeedCardEntered;
                }
            }
            catch { }

            try
            {
                if (unhookExit && feat != null && GodotObject.IsInstanceValid(feat)
                    && feat.packetBank != null && GodotObject.IsInstanceValid(feat.packetBank))
                {
                    feat.packetBank.TreeExiting -= OnPickerNodeTreeExiting;
                }
            }
            catch { }

            try
            {
                if (rockBtn != null && GodotObject.IsInstanceValid(rockBtn))
                {
                    rockBtn.OnPressed -= OnMidBattlePickerConfirm;
                    if (feat != null && GodotObject.IsInstanceValid(feat))
                    {
                        rockBtn.OnPressed += feat.RockButtonPressed;
                    }
                }
            }
            catch { }

            try
            {
                if (viewBtn != null && GodotObject.IsInstanceValid(viewBtn))
                {
                    viewBtn.Visible = prevViewVis;
                }
                if (reSelectBtn != null && GodotObject.IsInstanceValid(reSelectBtn))
                {
                    reSelectBtn.Visible = prevReSelectVis;
                }
                if (packetGroup != null && GodotObject.IsInstanceValid(packetGroup))
                {
                    packetGroup.Visible = prevPacketGroupVis;
                }
            }
            catch { }

            try
            {
                if (feat != null && GodotObject.IsInstanceValid(feat)
                    && feat.packetBank != null && GodotObject.IsInstanceValid(feat.packetBank))
                {
                    var pb = feat.packetBank;
                    pb.ClearAnimeNode();

                    if (restoreBattle)
                    {
                        string exitAnim = pb.mobilePreset ? "MobileExit" : "Exit";
                        var anim = pb.packetBankAnimationPlayer;
                        if (anim != null && GodotObject.IsInstanceValid(anim) && anim.HasAnimation(exitAnim))
                        {
                            AnimationMixer.AnimationFinishedEventHandler onDone = null;
                            onDone = (StringName finishedName) =>
                            {
                                if (finishedName == exitAnim)
                                {
                                    if (GodotObject.IsInstanceValid(anim)) anim.AnimationFinished -= onDone;
                                    if (!_midBattlePickerActive && GodotObject.IsInstanceValid(feat))
                                    {
                                        try { feat.PacketClear(); } catch { }
                                    }
                                }
                            };
                            anim.AnimationFinished += onDone;
                            anim.Play(exitAnim);
                        }
                        else
                        {
                            if (pb.translate != null && GodotObject.IsInstanceValid(pb.translate))
                            {
                                pb.translate.Position = pb.mobilePreset ? new Vector2(210f, 600f) : new Vector2(0f, 600f);
                            }
                            feat.PacketClear();
                        }
                    }

                    pb.ProcessMode = prevPbMode;
                }
            }
            catch { }

            try
            {
                if (pbLayer != null && GodotObject.IsInstanceValid(pbLayer))
                {
                    pbLayer.ProcessMode = prevLayerMode;
                }
            }
            catch { }

            if (restoreBattle && conveyorMode && pickedSnapshot != null && pickedSnapshot.Count > 0
                && conv != null && GodotObject.IsInstanceValid(conv))
            {
                try
                {
                    string convMsg = ApplyConveyorPickedQueue(conv, pickedSnapshot);
                    if (!string.IsNullOrEmpty(convMsg))
                    {
                        ShowDesktopToast(convMsg);
                    }
                }
                catch (Exception ex)
                {
                    LogWarnThrottled("picker_apply_conveyor", ex);
                }
            }

            if (restoreBattle && seedBank != null && GodotObject.IsInstanceValid(seedBank))
            {
                try
                {
                    if (seedBank.packetList != null)
                    {
                        foreach (var pkt in seedBank.packetList)
                        {
                            if (pkt != null && GodotObject.IsInstanceValid(pkt))
                            {
                                pkt.Visible = true;
                            }
                        }
                    }
                    seedBank.Start();
                    var cm = CommandManager.Instance;
                    if (cm != null && GodotObject.IsInstanceValid(cm) && cm.debugPacketColdDown)
                    {
                        ClearAllPacketCooldowns();
                    }
                    if (_freePlant)
                    {
                        RefreshAllPacketCards();
                    }
                    seedBank.ProcessMode = prevSeedMode;
                }
                catch (Exception ex)
                {
                    LogWarnThrottled("picker_restore_seedbank", ex);
                }
            }
            else if (seedBank != null && GodotObject.IsInstanceValid(seedBank))
            {
                try { seedBank.ProcessMode = prevSeedMode; } catch { }
            }

            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (restoreBattle)
                {
                    Engine.TimeScale = prevTimeScale > 0.0 ? prevTimeScale : 1.0;
                    var lc = GetActiveLevelControl();
                    if (lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X) && lc.checkBox2X.ButtonPressed)
                    {
                        ApplyCustomAccelSpeed(lc);
                    }
                    if (tree != null) tree.Paused = prevPaused;
                }
                else
                {
                    Engine.TimeScale = 1.0;
                    if (tree != null) tree.Paused = false;
                }
            }
            catch { }
        }

        // ==================== Desktop In-Game UI Layer (Conveyor Bar, HP Modal, Toast) ====================

        private static readonly Color BridgeBgColor = new Color(0.08f, 0.11f, 0.10f, 0.96f);
        private static readonly Color BridgeCardColor = new Color(0.11f, 0.16f, 0.14f, 0.98f);
        private static readonly Color BridgeAccentColor = new Color(0.22f, 0.62f, 0.42f, 1.0f);

        private void EnsureDesktopUiLayer()
        {
            if (_desktopUiLayer != null && GodotObject.IsInstanceValid(_desktopUiLayer)) return;
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree == null || tree.Root == null) return;

            _desktopUiLayer = new CanvasLayer
            {
                Name = "PvzDesktopBridgeUiLayer",
                Layer = 128,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            tree.Root.AddChild(_desktopUiLayer);

            _desktopUiRoot = new Control
            {
                Name = "BridgeUiRoot",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _desktopUiRoot.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _desktopUiLayer.AddChild(_desktopUiRoot);

            EnsureDesktopModalCreated();
        }

        private void CleanupDesktopUi()
        {
            HideHpModal(false);
            HideConveyorPickerBarUI();
            if (_desktopUiLayer != null && GodotObject.IsInstanceValid(_desktopUiLayer))
            {
                try { _desktopUiLayer.QueueFree(); } catch { }
            }
            _desktopUiLayer = null;
            _desktopUiRoot = null;
            _conveyorPickerBar = null;
            _conveyorPickerBarLabel = null;
            _hpModalBackdrop = null;
            _hpModalCard = null;
            _hpModalTitleLabel = null;
            _hpModalBodyLabel = null;
            _hpModalBodyBox = null;
            _hpModalActionsRow = null;
            _desktopToastCard = null;
            _desktopToastLabel = null;
        }

        private static StyleBoxFlat MakeBridgeBox(Color bg, Color border, int radius, int borderWidth, int padH, int padV)
        {
            return new StyleBoxFlat
            {
                BgColor = bg,
                BorderColor = border,
                BorderWidthLeft = borderWidth,
                BorderWidthRight = borderWidth,
                BorderWidthTop = borderWidth,
                BorderWidthBottom = borderWidth,
                CornerRadiusTopLeft = radius,
                CornerRadiusTopRight = radius,
                CornerRadiusBottomLeft = radius,
                CornerRadiusBottomRight = radius,
                ContentMarginLeft = padH,
                ContentMarginRight = padH,
                ContentMarginTop = padV,
                ContentMarginBottom = padV
            };
        }

        private static Button CreateBridgeButton(string text, Color bg, Action onClick)
        {
            var btn = new Button
            {
                Text = text,
                FocusMode = Control.FocusModeEnum.None,
                ClipText = true
            };
            btn.AddThemeFontSizeOverride("font_size", 13);
            btn.AddThemeColorOverride("font_color", Colors.White);
            btn.AddThemeColorOverride("font_hover_color", Colors.White);
            btn.AddThemeColorOverride("font_pressed_color", Colors.White);
            btn.AddThemeStyleboxOverride("normal", MakeBridgeBox(bg, bg.Lightened(0.22f), 7, 1, 10, 6));
            btn.AddThemeStyleboxOverride("hover", MakeBridgeBox(bg.Lightened(0.10f), bg.Lightened(0.32f), 7, 1, 10, 6));
            btn.AddThemeStyleboxOverride("pressed", MakeBridgeBox(bg.Darkened(0.12f), bg.Lightened(0.25f), 7, 1, 10, 6));
            btn.Pressed += onClick;
            return btn;
        }

        private static LineEdit CreateBridgeNumberEdit(string initial, string placeholder, Action<string> onChanged, float minWidth)
        {
            var edit = new LineEdit
            {
                Text = initial,
                PlaceholderText = placeholder,
                CustomMinimumSize = new Vector2(minWidth, 36),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            edit.AddThemeFontSizeOverride("font_size", 14);
            edit.AddThemeStyleboxOverride("normal", MakeBridgeBox(new Color(0.11f, 0.15f, 0.13f, 0.98f), new Color(0.26f, 0.36f, 0.31f, 0.85f), 6, 1, 8, 4));
            edit.AddThemeStyleboxOverride("focus", MakeBridgeBox(new Color(0.13f, 0.18f, 0.16f, 0.98f), BridgeAccentColor, 6, 1, 8, 4));
            edit.AddThemeColorOverride("font_color", Colors.White);
            edit.TextChanged += txt => onChanged(txt ?? "");
            return edit;
        }

        private void ShowDesktopToast(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            EnsureDesktopUiLayer();
            if (_desktopUiRoot == null || !GodotObject.IsInstanceValid(_desktopUiRoot)) return;

            if (_desktopToastCard == null || !GodotObject.IsInstanceValid(_desktopToastCard))
            {
                _desktopToastCard = new PanelContainer
                {
                    Name = "BridgeToastCard",
                    Visible = false,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    ProcessMode = Node.ProcessModeEnum.Always
                };
                _desktopToastCard.AddThemeStyleboxOverride("panel", MakeBridgeBox(BridgeBgColor, BridgeAccentColor, 9, 2, 14, 8));
                _desktopUiRoot.AddChild(_desktopToastCard);

                _desktopToastLabel = new Label
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                _desktopToastLabel.AddThemeFontSizeOverride("font_size", 14);
                _desktopToastLabel.AddThemeColorOverride("font_color", new Color(0.92f, 0.97f, 0.94f));
                _desktopToastCard.AddChild(_desktopToastLabel);
            }

            _desktopToastLabel.Text = text;
            _desktopToastCard.Visible = true;
            _desktopToastCard.ResetSize();
            Vector2 vp = _desktopUiRoot.GetViewportRect().Size;
            Vector2 sz = _desktopToastCard.Size;
            float w = Math.Max(sz.X, 240f);
            float h = Math.Max(sz.Y, 38f);
            _desktopToastCard.Position = new Vector2((vp.X - w) * 0.5f, 16f);

            ulong hideAt = Time.GetTicksMsec() + 3400;
            _desktopToastHideMsec = hideAt;
            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree != null)
            {
                var timer = tree.CreateTimer(3.5, true, false, true);
                timer.Timeout += () =>
                {
                    if (Time.GetTicksMsec() + 50 >= _desktopToastHideMsec
                        && _desktopToastCard != null && GodotObject.IsInstanceValid(_desktopToastCard))
                    {
                        _desktopToastCard.Visible = false;
                    }
                };
            }
        }

        private void EnsureDesktopModalCreated()
        {
            if (_desktopUiRoot == null || !GodotObject.IsInstanceValid(_desktopUiRoot)) return;
            if (_hpModalBackdrop != null && GodotObject.IsInstanceValid(_hpModalBackdrop)) return;

            _hpModalBackdrop = new ColorRect
            {
                Name = "HpModalBackdrop",
                Visible = false,
                Color = new Color(0f, 0f, 0f, 0.58f),
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _hpModalBackdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _desktopUiRoot.AddChild(_hpModalBackdrop);

            _hpModalCard = new PanelContainer
            {
                Name = "HpModalCard",
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _hpModalCard.AddThemeStyleboxOverride("panel", MakeBridgeBox(BridgeBgColor, BridgeAccentColor, 12, 2, 16, 14));
            _desktopUiRoot.AddChild(_hpModalCard);

            var rootVbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
            rootVbox.AddThemeConstantOverride("separation", 8);
            _hpModalCard.AddChild(rootVbox);

            _hpModalTitleLabel = new Label { Text = "血量修改" };
            _hpModalTitleLabel.AddThemeFontSizeOverride("font_size", 17);
            _hpModalTitleLabel.AddThemeColorOverride("font_color", Colors.White);
            rootVbox.AddChild(_hpModalTitleLabel);

            _hpModalBodyLabel = new Label
            {
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                CustomMinimumSize = new Vector2(360, 0),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            _hpModalBodyLabel.AddThemeFontSizeOverride("font_size", 13);
            _hpModalBodyLabel.AddThemeColorOverride("font_color", new Color(0.84f, 0.91f, 0.87f));
            rootVbox.AddChild(_hpModalBodyLabel);

            _hpModalBodyBox = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill
            };
            _hpModalBodyBox.AddThemeConstantOverride("separation", 8);
            rootVbox.AddChild(_hpModalBodyBox);

            _hpModalActionsRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            _hpModalActionsRow.AddThemeConstantOverride("separation", 8);
            rootVbox.AddChild(_hpModalActionsRow);
        }

        private bool IsHpModalVisible()
        {
            return _hpModalCard != null && GodotObject.IsInstanceValid(_hpModalCard) && _hpModalCard.Visible;
        }

        private void ClearHpModalContent()
        {
            if (_hpModalBodyBox != null && GodotObject.IsInstanceValid(_hpModalBodyBox))
            {
                foreach (Node c in _hpModalBodyBox.GetChildren())
                {
                    _hpModalBodyBox.RemoveChild(c);
                    c.QueueFree();
                }
            }
            if (_hpModalActionsRow != null && GodotObject.IsInstanceValid(_hpModalActionsRow))
            {
                foreach (Node c in _hpModalActionsRow.GetChildren())
                {
                    _hpModalActionsRow.RemoveChild(c);
                    c.QueueFree();
                }
            }
        }

        private void HideHpModal(bool restoreBattle = true)
        {
            if (_hpModalBackdrop != null && GodotObject.IsInstanceValid(_hpModalBackdrop)) _hpModalBackdrop.Visible = false;
            if (_hpModalCard != null && GodotObject.IsInstanceValid(_hpModalCard)) _hpModalCard.Visible = false;
            ClearHpModalContent();
            if (_hpModalFrozeGame)
            {
                _hpModalFrozeGame = false;
                try
                {
                    var tree = Engine.GetMainLoop() as SceneTree;
                    if (restoreBattle)
                    {
                        Engine.TimeScale = _hpModalPrevTimeScale > 0.0 ? _hpModalPrevTimeScale : 1.0;
                        var lc = GetActiveLevelControl();
                        if (lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X) && lc.checkBox2X.ButtonPressed)
                        {
                            ApplyCustomAccelSpeed(lc);
                        }
                        if (tree != null) tree.Paused = _hpModalPrevPaused;
                    }
                    else
                    {
                        Engine.TimeScale = 1.0;
                        if (tree != null) tree.Paused = false;
                    }
                }
                catch { }
            }
        }

        private void ShowUnitHpEditorModal(TowerDefenseCharacter targetChar)
        {
            if (targetChar == null || !GodotObject.IsInstanceValid(targetChar) || targetChar.die || targetChar.isDestroy) return;
            var inst = targetChar.instance;
            if (inst == null || !GodotObject.IsInstanceValid(inst)) return;

            EnsureDesktopUiLayer();
            if (_hpModalBackdrop == null || _hpModalCard == null) return;

            ClearHpModalContent();

            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree != null && !_hpModalFrozeGame)
            {
                _hpModalPrevPaused = tree.Paused;
                _hpModalPrevTimeScale = Engine.TimeScale;
                Engine.TimeScale = 1.0;
                tree.Paused = true;
                _hpModalFrozeGame = true;
            }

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

            _hpModalTitleLabel.Text = (isPlant ? "植物" : "僵尸") + "血量修改 · " + displayName;
            _hpModalBodyLabel.Visible = true;
            _hpModalBodyLabel.Text = bodyText;

            var vbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            vbox.AddThemeConstantOverride("separation", 8);
            _hpModalBodyBox.AddChild(vbox);

            string draftMax = FormatHpValue(maxHp);
            string draftCur = FormatHpValue(curHp);

            var maxRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            maxRow.AddThemeConstantOverride("separation", 6);
            vbox.AddChild(maxRow);

            var lblMax = new Label { Text = "血量上限", CustomMinimumSize = new Vector2(68, 36), VerticalAlignment = VerticalAlignment.Center };
            lblMax.AddThemeFontSizeOverride("font_size", 14);
            lblMax.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 0.90f));
            maxRow.AddChild(lblMax);

            var maxEdit = CreateBridgeNumberEdit(draftMax, "输入上限", v => draftMax = v, 110);
            maxRow.AddChild(maxEdit);

            var btnMul10 = CreateBridgeButton("×10", new Color(0.18f, 0.25f, 0.22f), () =>
            {
                if (double.TryParse((maxEdit.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0)
                {
                    string s = FormatHpValue(Math.Min(1e9, v * 10.0));
                    draftMax = s;
                    maxEdit.Text = s;
                }
            });
            btnMul10.CustomMinimumSize = new Vector2(56, 36);
            maxRow.AddChild(btnMul10);

            var btnMax99999 = CreateBridgeButton("99999", new Color(0.18f, 0.25f, 0.22f), () =>
            {
                draftMax = "99999";
                maxEdit.Text = "99999";
            });
            btnMax99999.CustomMinimumSize = new Vector2(68, 36);
            maxRow.AddChild(btnMax99999);

            var curRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            curRow.AddThemeConstantOverride("separation", 6);
            vbox.AddChild(curRow);

            var lblCur = new Label { Text = "当前血量", CustomMinimumSize = new Vector2(68, 36), VerticalAlignment = VerticalAlignment.Center };
            lblCur.AddThemeFontSizeOverride("font_size", 14);
            lblCur.AddThemeColorOverride("font_color", new Color(0.88f, 0.94f, 0.90f));
            curRow.AddChild(lblCur);

            var curEdit = CreateBridgeNumberEdit(draftCur, "输入当前", v => draftCur = v, 110);
            curRow.AddChild(curEdit);

            var btnSyncMax = CreateBridgeButton("=上限", new Color(0.18f, 0.25f, 0.22f), () =>
            {
                string s = (maxEdit.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(s))
                {
                    draftCur = s;
                    curEdit.Text = s;
                }
            });
            btnSyncMax.CustomMinimumSize = new Vector2(56, 36);
            curRow.AddChild(btnSyncMax);

            var btnOne = CreateBridgeButton("1血", new Color(0.18f, 0.25f, 0.22f), () =>
            {
                draftCur = "1";
                curEdit.Text = "1";
            });
            btnOne.CustomMinimumSize = new Vector2(68, 36);
            curRow.AddChild(btnOne);

            var hintLbl = new Label
            {
                Text = "说明：选择「仅当局全部同类型」或「以后都用此血量」时，其他及后续单位将直接沿用「血量上限」。",
                CustomMinimumSize = new Vector2(260, 0),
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
                    _hpModalBodyLabel.Text = "请输入有效的血量上限（至少为 1）";
                    return;
                }
                if (!double.TryParse(rawCur, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedCur) || parsedCur < 0.0 || double.IsNaN(parsedCur) || double.IsInfinity(parsedCur))
                {
                    _hpModalBodyLabel.Text = "请输入有效的当前血量（至少为 0）";
                    return;
                }

                string msg = ApplyUnitHpModification(targetChar, parsedMax, parsedCur, scopeMode);
                HideHpModal(true);
                ShowDesktopToast(msg);
            }

            var scopeGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            scopeGrid.AddThemeConstantOverride("h_separation", 8);
            scopeGrid.AddThemeConstantOverride("v_separation", 8);
            vbox.AddChild(scopeGrid);

            var btnSingle = CreateBridgeButton("仅改当前这一个", new Color(0.18f, 0.25f, 0.22f), () => TryApplyScope(0));
            btnSingle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            btnSingle.CustomMinimumSize = new Vector2(0, 38);
            scopeGrid.AddChild(btnSingle);

            var btnMatch = CreateBridgeButton("仅当局全部同类型", new Color(0.20f, 0.34f, 0.28f), () => TryApplyScope(1));
            btnMatch.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            btnMatch.CustomMinimumSize = new Vector2(0, 38);
            scopeGrid.AddChild(btnMatch);

            var btnGlobal = CreateBridgeButton("以后这个" + (isPlant ? "植物" : "僵尸") + "都用此血量上限", BridgeAccentColor, () => TryApplyScope(2));
            btnGlobal.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            btnGlobal.CustomMinimumSize = new Vector2(0, 40);
            vbox.AddChild(btnGlobal);

            if (!string.IsNullOrEmpty(ruleSummary))
            {
                var btnClearRule = CreateBridgeButton("取消该类型已保存的血量规则", new Color(0.38f, 0.22f, 0.22f), () =>
                {
                    ClearHpRuleForType(typeKey);
                    HideHpModal(true);
                    ShowDesktopToast($"已取消「{displayName}」的血量规则（后续新生成恢复默认）");
                });
                btnClearRule.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                btnClearRule.CustomMinimumSize = new Vector2(0, 36);
                vbox.AddChild(btnClearRule);
            }

            var cancelBtn = CreateBridgeButton("取消", new Color(0.18f, 0.22f, 0.20f), () => HideHpModal(true));
            cancelBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            cancelBtn.CustomMinimumSize = new Vector2(0, 38);
            _hpModalActionsRow.AddChild(cancelBtn);

            Vector2 vp = _desktopUiRoot.GetViewportRect().Size;
            float modalW = Math.Clamp(vp.X * 0.42f, 400f, 480f);
            float modalH = !string.IsNullOrEmpty(ruleSummary) ? 355f : 312f;
            _hpModalCard.CustomMinimumSize = new Vector2(modalW, modalH);
            _hpModalCard.Size = new Vector2(modalW, modalH);
            _hpModalCard.Position = new Vector2((vp.X - modalW) * 0.5f, (vp.Y - modalH) * 0.5f);

            _hpModalBackdrop.Visible = true;
            _hpModalCard.Visible = true;
        }

        private void EnsureConveyorPickerBarCreated()
        {
            EnsureDesktopUiLayer();
            if (_desktopUiRoot == null || !GodotObject.IsInstanceValid(_desktopUiRoot)) return;
            if (_conveyorPickerBar != null && GodotObject.IsInstanceValid(_conveyorPickerBar)) return;

            _conveyorPickerBar = new PanelContainer
            {
                Name = "ConveyorPickerBar",
                Visible = false,
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = Node.ProcessModeEnum.Always
            };
            _conveyorPickerBar.AddThemeStyleboxOverride("panel", MakeBridgeBox(BridgeBgColor, BridgeAccentColor, 10, 2, 12, 8));
            _desktopUiRoot.AddChild(_conveyorPickerBar);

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

            var undoBtn = CreateBridgeButton("撤销", new Color(0.24f, 0.28f, 0.26f), () =>
            {
                if (_conveyorPickedQueue.Count > 0)
                {
                    _conveyorPickedQueue.RemoveAt(_conveyorPickedQueue.Count - 1);
                    UpdateConveyorPickerBarUI();
                }
            });
            undoBtn.CustomMinimumSize = new Vector2(56, 34);
            hbox.AddChild(undoBtn);

            var clearBtn = CreateBridgeButton("清空", new Color(0.32f, 0.22f, 0.22f), () =>
            {
                _conveyorPickedQueue.Clear();
                UpdateConveyorPickerBarUI();
            });
            clearBtn.CustomMinimumSize = new Vector2(56, 34);
            hbox.AddChild(clearBtn);

            var cancelBtn = CreateBridgeButton("关闭", new Color(0.20f, 0.22f, 0.25f), () =>
            {
                _conveyorPickedQueue.Clear();
                CloseInGamePacketPicker(true);
            });
            cancelBtn.CustomMinimumSize = new Vector2(56, 34);
            hbox.AddChild(cancelBtn);
        }

        private void ShowConveyorPickerBarUI(bool mobilePreset)
        {
            EnsureConveyorPickerBarCreated();
            _conveyorPickerBarMobile = mobilePreset;
            if (_conveyorPickerBar == null || !GodotObject.IsInstanceValid(_conveyorPickerBar)) return;
            _conveyorPickerBar.Visible = true;
            UpdateConveyorPickerBarUI();
            Vector2 vp = (_desktopUiRoot != null && GodotObject.IsInstanceValid(_desktopUiRoot))
                ? _desktopUiRoot.GetViewportRect().Size
                : new Vector2(1280f, 720f);
            LayoutConveyorPickerBar(vp);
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
            _conveyorPickerBar.CustomMinimumSize = new Vector2(barW, 48f);
            _conveyorPickerBar.Size = new Vector2(barW, 48f);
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

        // ==================== Click-to-Edit Plant/Zombie HP ====================

        private void SetClickEditHpHook(bool enabled)
        {
            _hpMouseWasDown = false;
            _hpClickPending = false;
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree == null) return;
                if (enabled && !_hpProcessFrameHooked)
                {
                    tree.ProcessFrame += OnClickEditHpProcessFrame;
                    _hpProcessFrameHooked = true;
                }
                else if (!enabled && _hpProcessFrameHooked)
                {
                    tree.ProcessFrame -= OnClickEditHpProcessFrame;
                    _hpProcessFrameHooked = false;
                }
            }
            catch { }
        }

        private void OnClickEditHpProcessFrame()
        {
            if (_stopping || !_clickEditHp) return;
            try
            {
                var tdm = TowerDefenseManager.Instance;
                var ctrl = (tdm != null && GodotObject.IsInstanceValid(tdm)) ? tdm.currentControl : null;
                var tree = Engine.GetMainLoop() as SceneTree;
                var vp = tree?.Root;
                if (tdm == null || !GodotObject.IsInstanceValid(tdm) || !tdm.IsGameRunning()
                    || ctrl == null || !GodotObject.IsInstanceValid(ctrl) || ctrl.isView
                    || tree == null || tree.Paused || vp == null)
                {
                    _hpMouseWasDown = false;
                    _hpClickPending = false;
                    return;
                }

                if (_midBattlePickerActive || IsHpModalVisible())
                {
                    _hpMouseWasDown = false;
                    _hpClickPending = false;
                    return;
                }

                bool isDown = false;
                try
                {
                    isDown = Input.IsMouseButtonPressed(MouseButton.Left) || Input.IsActionPressed((StringName)"Press");
                }
                catch { }

                Vector2 screenPos = vp.GetMousePosition();
                var pickCtrl = tdm.GetPacketPickControl();

                if (isDown && !_hpMouseWasDown)
                {
                    _hpMouseWasDown = true;
                    _hpClickDownScreenPos = screenPos;
                    _hpClickDownWasPicking = IsCurrentlyPickingAnything(ctrl, pickCtrl);
                    _hpClickPending = !_hpClickDownWasPicking && !IsPointerBlockedByUi(vp, ctrl, tdm, screenPos);
                    return;
                }

                bool released = !isDown && _hpMouseWasDown;
                bool instantFallback = false;
                if (!isDown && !_hpMouseWasDown)
                {
                    try { instantFallback = Input.IsActionJustReleased((StringName)"Press"); } catch { }
                }

                if (released || instantFallback)
                {
                    _hpMouseWasDown = false;
                    bool pending = released ? _hpClickPending : (!IsCurrentlyPickingAnything(ctrl, pickCtrl) && !IsPointerBlockedByUi(vp, ctrl, tdm, screenPos));
                    _hpClickPending = false;
                    if (!pending) return;

                    if (released && _hpClickDownScreenPos.DistanceTo(screenPos) > 28f) return;
                    if (IsCurrentlyPickingAnything(ctrl, pickCtrl)) return;
                    if (pickCtrl != null && GodotObject.IsInstanceValid(pickCtrl) && pickCtrl.HasPacketInteractionThisFrame) return;
                    if (IsPointerBlockedByUi(vp, ctrl, tdm, screenPos)) return;

                    var clicked = TryFindClickedCharacter(tdm, screenPos);
                    if (clicked != null)
                    {
                        ShowUnitHpEditorModal(clicked);
                    }
                }
            }
            catch { }
        }

        private static bool IsCurrentlyPickingAnything(TowerDefenseControlNew ctrl, PacketPickControl pickCtrl)
        {
            if (pickCtrl != null && GodotObject.IsInstanceValid(pickCtrl) && pickCtrl.IsPicking())
            {
                return true;
            }
            try
            {
                var sh = ctrl.GetFeature((StringName)"Shovel") as TowerDefenseBattleFeatureShovel;
                if (sh != null && GodotObject.IsInstanceValid(sh) && sh.shovelManager != null
                    && GodotObject.IsInstanceValid(sh.shovelManager) && sh.shovelManager.shovelPick)
                {
                    return true;
                }
            }
            catch { }
            try
            {
                var gl = ctrl.GetFeature((StringName)"Glove") as TowerDefenseBattleFeatureGlove;
                if (gl != null && GodotObject.IsInstanceValid(gl) && gl.glovePick)
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private bool IsPointerBlockedByUi(Viewport vp, TowerDefenseControlNew ctrl, TowerDefenseManager tdm, Vector2 screenPos)
        {
            try
            {
                if (TowerDefenseManager.IsPointerInPacketBankArea(screenPos))
                {
                    return true;
                }
            }
            catch { }

            try
            {
                var hovered = vp.GuiGetHoveredControl();
                while (hovered != null && GodotObject.IsInstanceValid(hovered))
                {
                    if (hovered.IsVisibleInTree() && hovered.MouseFilter != Control.MouseFilterEnum.Ignore
                        && hovered.GetGlobalRect().HasPoint(screenPos))
                    {
                        if (hovered is BaseButton || hovered is Godot.Range || hovered is LineEdit
                            || hovered is TextEdit || hovered is ItemList || hovered is Tree
                            || hovered is TabBar || hovered is ScrollContainer || hovered is TowerDefenseInGamePacketShow)
                        {
                            return true;
                        }
                    }
                    hovered = hovered.GetParent() as Control;
                }
            }
            catch { }

            try
            {
                var sb = tdm.GetSeedBank();
                if (sb != null && GodotObject.IsInstanceValid(sb) && sb.IsVisibleInTree() && sb.GetGlobalRect().HasPoint(screenPos))
                {
                    return true;
                }
                var conv = ctrl.GetFeature((StringName)"ConveyorBelt") as TowerDefenseBattleFeatureConveyorBelt;
                if (conv != null && GodotObject.IsInstanceValid(conv) && conv.conveyorBeltManager != null
                    && GodotObject.IsInstanceValid(conv.conveyorBeltManager) && conv.conveyorBeltManager.IsVisibleInTree()
                    && conv.conveyorBeltManager.GetGlobalRect().HasPoint(screenPos))
                {
                    return true;
                }
                var sh = ctrl.GetFeature((StringName)"Shovel") as TowerDefenseBattleFeatureShovel;
                if (sh != null && GodotObject.IsInstanceValid(sh) && sh.shovelManager != null
                    && GodotObject.IsInstanceValid(sh.shovelManager) && sh.shovelManager.shovelButton != null
                    && GodotObject.IsInstanceValid(sh.shovelManager.shovelButton)
                    && sh.shovelManager.shovelButton.IsVisibleInTree()
                    && sh.shovelManager.shovelButton.GetGlobalRect().HasPoint(screenPos))
                {
                    return true;
                }
                var gl = ctrl.GetFeature((StringName)"Glove") as TowerDefenseBattleFeatureGlove;
                if (gl != null && GodotObject.IsInstanceValid(gl) && gl.gloveManager is Control glCtrl
                    && GodotObject.IsInstanceValid(glCtrl) && glCtrl.IsVisibleInTree()
                    && glCtrl.GetGlobalRect().HasPoint(screenPos))
                {
                    return true;
                }
                var lc = GetActiveLevelControl();
                if (lc != null && HasVisibleInteractiveButtonAtPoint(lc, screenPos, 6))
                {
                    return true;
                }
                if (HasVisibleInteractiveButtonAtPoint(ctrl, screenPos, 5))
                {
                    return true;
                }
            }
            catch { }

            return false;
        }

        private static bool HasVisibleInteractiveButtonAtPoint(Node root, Vector2 screenPos, int maxDepth)
        {
            if (root == null || maxDepth < 0 || !GodotObject.IsInstanceValid(root)) return false;
            if (root is CanvasItem ci && !ci.IsVisibleInTree()) return false;
            if (root is BaseButton btn && btn.MouseFilter != Control.MouseFilterEnum.Ignore && btn.GetGlobalRect().HasPoint(screenPos))
            {
                return true;
            }
            if (maxDepth == 0) return false;
            int count = root.GetChildCount();
            for (int i = 0; i < count; i++)
            {
                if (HasVisibleInteractiveButtonAtPoint(root.GetChild(i), screenPos, maxDepth - 1))
                {
                    return true;
                }
            }
            return false;
        }

        private static TowerDefenseCharacter TryFindClickedCharacter(TowerDefenseManager tdm, Vector2 screenPos)
        {
            var reg = tdm.characterRegistry;
            if (reg == null || !GodotObject.IsInstanceValid(reg)) return null;
            var list = reg.GetCleanCharactersList();
            if (list == null || list.Count == 0) return null;

            TowerDefenseCharacter best = null;
            bool bestExact = false;
            float bestDistSq = 1e30f;

            for (int i = 0; i < list.Count; i++)
            {
                var ch = list[i];
                if (ch == null || !GodotObject.IsInstanceValid(ch)) continue;
                if (!(ch is TowerDefensePlant) && !(ch is TowerDefenseZombie)) continue;
                if (ch.die || ch.isDestroy || !ch.IsVisibleInTree()) continue;
                if (ch.instance == null || !GodotObject.IsInstanceValid(ch.instance)) continue;

                Vector2 worldPos;
                try
                {
                    worldPos = ch.GetCanvasTransform().AffineInverse() * screenPos;
                }
                catch
                {
                    continue;
                }

                Rect2 rect = ch.WorldHitRect;
                if (rect.Size.X < 8f || rect.Size.Y < 8f)
                {
                    Vector2 c = ch.GetLogicalGlobalPosition();
                    rect = new Rect2(c - new Vector2(32f, 36f), new Vector2(64f, 72f));
                }

                bool exact = rect.HasPoint(worldPos);
                bool padded = exact || rect.Grow(12f).HasPoint(worldPos);
                if (!padded) continue;

                float distSq = rect.GetCenter().DistanceSquaredTo(worldPos);
                if (best == null || (exact && !bestExact) || (exact == bestExact && distSq < bestDistSq))
                {
                    best = ch;
                    bestExact = exact;
                    bestDistSq = distSq;
                }
            }

            return best;
        }

        private static string GetCharacterHpRuleKey(TowerDefenseCharacter ch)
        {
            if (ch == null || !GodotObject.IsInstanceValid(ch)) return "";
            string side = ch is TowerDefensePlant ? "P:" : "Z:";
            string raw = "";
            try { raw = ch.config != null ? (ch.config.name ?? "") : ""; } catch { }
            if (string.IsNullOrEmpty(raw))
            {
                try { raw = ch.packet != null ? (ch.packet.saveKey ?? "") : ""; } catch { }
            }
            if (string.IsNullOrEmpty(raw))
            {
                raw = ch.GetType().Name;
            }
            return side + raw;
        }

        private static string GetCharacterDisplayName(TowerDefenseCharacter ch, string typeKey)
        {
            if (ch != null && GodotObject.IsInstanceValid(ch))
            {
                try
                {
                    if (ch.packet != null && GodotObject.IsInstanceValid(ch.packet) && !string.IsNullOrWhiteSpace(ch.packet.name))
                    {
                        string tr = TranslateSafe(ch.packet.name);
                        if (!string.IsNullOrWhiteSpace(tr)) return tr;
                    }
                }
                catch { }
                try
                {
                    string cfgName = ch.config != null ? (ch.config.name ?? "") : "";
                    if (!string.IsNullOrWhiteSpace(cfgName))
                    {
                        var pktCfg = TowerDefenseManager.GetPacketConfigReadOnly(cfgName);
                        if (pktCfg != null && GodotObject.IsInstanceValid(pktCfg) && !string.IsNullOrWhiteSpace(pktCfg.name))
                        {
                            string tr = TranslateSafe(pktCfg.name);
                            if (!string.IsNullOrWhiteSpace(tr)) return tr;
                        }
                        string trCfg = TranslateSafe(cfgName);
                        if (!string.IsNullOrWhiteSpace(trCfg)) return trCfg;
                    }
                }
                catch { }
            }
            return string.IsNullOrEmpty(typeKey) ? "未知单位" : typeKey;
        }

        private static void ApplyHpToCharacter(TowerDefenseCharacter ch, double newMaxHp, double newCurHp)
        {
            if (ch == null || !GodotObject.IsInstanceValid(ch) || ch.die || ch.isDestroy) return;
            var inst = ch.instance;
            if (inst == null || !GodotObject.IsInstanceValid(inst)) return;

            double prevHp = inst.hitpoints;
            double safeMax = Math.Max(1.0, newMaxHp);
            double safeCur = Math.Max(0.0, newCurHp);

            inst.hitpointsSave = safeMax;
            if (safeMax <= inst.hitpointsNearDeath)
            {
                inst.hitpointsNearDeath = 0.0;
            }
            inst.hitpointsBase = Math.Max(0.0, safeMax - inst.hitpointsNearDeath);
            inst.hitpoints = safeCur;

            try { inst.RefreshDamagePoint(true); } catch { }
            if (ch.showHealthComponent != null && !ch.showHealthComponent.IsReleased)
            {
                try { ch.showHealthComponent.MarkDirty(); } catch { }
            }
            if (ch is TowerDefensePlant plant && safeCur > prevHp && prevHp > 0.0 && !inst.die && !ch.IsEffectImmune)
            {
                try
                {
                    var onRestored = typeof(TowerDefensePlant).GetMethod("OnBodyHealthRestored", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    onRestored?.Invoke(plant, new object[] { prevHp });
                }
                catch { }
            }
            if (safeCur <= 0.0 && !inst.die && !ch.die)
            {
                try { ch.Hurt(1e12, false, Vector2.Zero, false, -1.0); } catch { }
            }
        }

        private void ApplyCustomHpRulesToNewUnits()
        {
            if (_matchHpRules.Count == 0 && _globalHpRules.Count == 0) return;
            try
            {
                var reg = TowerDefenseManager.Instance?.characterRegistry;
                if (reg == null || !GodotObject.IsInstanceValid(reg)) return;
                var list = reg.GetCleanCharactersList();
                if (list == null) return;

                for (int i = 0; i < list.Count; i++)
                {
                    var ch = list[i];
                    if (ch == null || !GodotObject.IsInstanceValid(ch)) continue;
                    if (!(ch is TowerDefensePlant) && !(ch is TowerDefenseZombie)) continue;
                    if (ch.die || ch.isDestroy || ch.instance == null || !GodotObject.IsInstanceValid(ch.instance)) continue;

                    ulong id = ch.GetInstanceId();
                    if (_hpAppliedCharIds.Contains(id)) continue;
                    _hpAppliedCharIds.Add(id);

                    string key = GetCharacterHpRuleKey(ch);
                    if (string.IsNullOrEmpty(key)) continue;

                    if (_matchHpRules.TryGetValue(key, out double targetMax) || _globalHpRules.TryGetValue(key, out targetMax))
                    {
                        ApplyHpToCharacter(ch, targetMax, targetMax);
                    }
                }
            }
            catch { }
        }

        private string ApplyUnitHpModification(TowerDefenseCharacter targetChar, double newMaxHp, double newCurHp, int scopeMode)
        {
            if (targetChar == null || !GodotObject.IsInstanceValid(targetChar) || targetChar.die || targetChar.isDestroy)
            {
                return "目标单位已失效或已死亡，未修改血量";
            }

            double safeMax = Math.Max(1.0, newMaxHp);
            double safeCur = Math.Max(0.0, newCurHp);
            string typeKey = GetCharacterHpRuleKey(targetChar);
            string displayName = GetCharacterDisplayName(targetChar, typeKey);

            // Always apply exact Max + Current HP to the clicked target unit
            ApplyHpToCharacter(targetChar, safeMax, safeCur);
            ulong targetId = targetChar.GetInstanceId();
            _hpAppliedCharIds.Add(targetId);

            if (scopeMode == 0)
            {
                return $"已修改「{displayName}」血量：{FormatHpValue(safeCur)} / {FormatHpValue(safeMax)}";
            }

            if (scopeMode == 1)
            {
                _matchHpRules[typeKey] = safeMax;
            }
            else if (scopeMode == 2)
            {
                _matchHpRules.Remove(typeKey);
                _globalHpRules[typeKey] = safeMax;
            }

            int otherCount = 0;
            try
            {
                var reg = TowerDefenseManager.Instance?.characterRegistry;
                var list = (reg != null && GodotObject.IsInstanceValid(reg)) ? reg.GetCleanCharactersList() : null;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var ch = list[i];
                        if (ch == null || !GodotObject.IsInstanceValid(ch) || ch.die || ch.isDestroy) continue;
                        if (!(ch is TowerDefensePlant) && !(ch is TowerDefenseZombie)) continue;
                        if (ch.GetInstanceId() == targetId) continue;
                        if (!string.Equals(GetCharacterHpRuleKey(ch), typeKey, StringComparison.Ordinal)) continue;

                        // Other existing & future units inherit Max HP rather than Current HP
                        ApplyHpToCharacter(ch, safeMax, safeMax);
                        _hpAppliedCharIds.Add(ch.GetInstanceId());
                        otherCount++;
                    }
                }
            }
            catch { }

            string scopeText = scopeMode == 1 ? "仅当局同类型" : "以后全局同类型";
            string extra = otherCount > 0 ? $"（另有 {otherCount} 个同类型已按上限 {FormatHpValue(safeMax)} 同步）" : $"（后续同类型将沿用上限 {FormatHpValue(safeMax)}）";
            return $"[{scopeText}] 已修改「{displayName}」{FormatHpValue(safeCur)}/{FormatHpValue(safeMax)}{extra}";
        }

        private void ClearHpRuleForType(string typeKey)
        {
            if (string.IsNullOrEmpty(typeKey)) return;
            _matchHpRules.Remove(typeKey);
            _globalHpRules.Remove(typeKey);
        }

        private string GetActiveHpRuleSummary(string typeKey)
        {
            if (string.IsNullOrEmpty(typeKey)) return "";
            if (_matchHpRules.TryGetValue(typeKey, out double mVal))
            {
                return "当前规则：仅当局上限 " + FormatHpValue(mVal);
            }
            if (_globalHpRules.TryGetValue(typeKey, out double gVal))
            {
                return "当前规则：以后全局上限 " + FormatHpValue(gVal);
            }
            return "";
        }

        private static string FormatHpValue(double val)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return "0";
            if (Math.Abs(val - Math.Round(val)) < 0.005)
            {
                return ((long)Math.Round(val)).ToString(CultureInfo.InvariantCulture);
            }
            return val.ToString("0.##", CultureInfo.InvariantCulture);
        }

        // ==================== Five-Fold Planting (1 -> 5 at Same Spot, Single Cost) ====================

        private void SetFiveFoldPlantHook(bool enabled)
        {
            try
            {
                if (_fiveFoldEventBus != null && GodotObject.IsInstanceValid(_fiveFoldEventBus))
                {
                    _fiveFoldEventBus.OnPlantManuallyPlanted -= OnFiveFoldPlantManuallyPlanted;
                }
            }
            catch { }
            _fiveFoldEventBus = null;

            if (!enabled) return;

            try
            {
                var bus = BattleEventBus.Instance;
                if (bus != null && GodotObject.IsInstanceValid(bus))
                {
                    bus.OnPlantManuallyPlanted += OnFiveFoldPlantManuallyPlanted;
                    _fiveFoldEventBus = bus;
                }
            }
            catch { }
        }

        private void AcquireCoverSelfBypass(TowerDefenseCharacterConfig cfg, out bool bypassed)
        {
            bypassed = false;
            if (cfg == null || !GodotObject.IsInstanceValid(cfg)) return;
            if (cfg.plantCoverSelf)
            {
                cfg.plantCoverSelf = false;
                _coverSelfRestoreCounts[cfg] = _coverSelfRestoreCounts.TryGetValue(cfg, out int c) ? (c + 1) : 1;
                bypassed = true;
            }
            else if (_coverSelfRestoreCounts.ContainsKey(cfg))
            {
                _coverSelfRestoreCounts[cfg] = _coverSelfRestoreCounts[cfg] + 1;
                bypassed = true;
            }
        }

        private void ReleaseCoverSelfBypassDeferred(TowerDefenseCharacterConfig cfg)
        {
            if (cfg == null) return;
            Callable.From(() =>
            {
                if (!_coverSelfRestoreCounts.TryGetValue(cfg, out int c)) return;
                if (c <= 1)
                {
                    _coverSelfRestoreCounts.Remove(cfg);
                    if (GodotObject.IsInstanceValid(cfg))
                    {
                        cfg.plantCoverSelf = true;
                    }
                }
                else
                {
                    _coverSelfRestoreCounts[cfg] = c - 1;
                }
            }).CallDeferred();
        }

        private void SpawnFiveFoldUseCellChain(
            TowerDefensePacketConfig pkt,
            Vector2I gridPos,
            EconomyAccountId accountId,
            int remaining,
            TowerDefenseCharacterConfig coverSelfCfg)
        {
            if (_stopping || !_fiveFoldPlant || remaining <= 0 || pkt == null || !GodotObject.IsInstanceValid(pkt))
            {
                if (coverSelfCfg != null) ReleaseCoverSelfBypassDeferred(coverSelfCfg);
                return;
            }

            Callable.From(() =>
            {
                if (_stopping || !_fiveFoldPlant || !GodotObject.IsInstanceValid(pkt))
                {
                    if (coverSelfCfg != null) ReleaseCoverSelfBypassDeferred(coverSelfCfg);
                    return;
                }

                _isSpawningFiveFoldClone = true;
                try
                {
                    pkt.Plant(gridPos, false, true, accountId, true, false, null);
                }
                catch { }
                finally
                {
                    _isSpawningFiveFoldClone = false;
                }

                SpawnFiveFoldUseCellChain(pkt, gridPos, accountId, remaining - 1, coverSelfCfg);
            }).CallDeferred();
        }

        private void OnFiveFoldPlantManuallyPlanted(TowerDefenseCharacter planted)
        {
            if (_stopping || !_fiveFoldPlant || _isSpawningFiveFoldClone) return;
            if (planted == null || !GodotObject.IsInstanceValid(planted) || planted.die || planted.isDestroy) return;

            var pkt = planted.packet;
            if (pkt == null || !GodotObject.IsInstanceValid(pkt)) return;

            var tdm = TowerDefenseManager.Instance;
            if (tdm == null || !GodotObject.IsInstanceValid(tdm) || !tdm.IsGameRunning()) return;

            EconomyAccountId accountId = default(EconomyAccountId);
            try { accountId = tdm.GetLocalSunAccountId(); } catch { }

            _isSpawningFiveFoldClone = true;
            try
            {
                var plantObj = planted as TowerDefensePlant;
                if (plantObj != null && GodotObject.IsInstanceValid(plantObj.targetPlant)
                    && !plantObj.targetPlant.die && !plantObj.targetPlant.isDestroy
                    && (pkt.requiresPlantTarget || pkt.RequiresFriendlyCharacterTarget))
                {
                    for (int i = 0; i < 4; i++)
                    {
                        pkt.PlantOnPlant(plantObj.targetPlant, false, accountId, false);
                    }
                    return;
                }

                if (plantObj != null && GodotObject.IsInstanceValid(plantObj.targetZombie)
                    && !plantObj.targetZombie.die && !plantObj.targetZombie.isDestroy
                    && pkt.canPlaceOnZombie)
                {
                    bool hyp = false;
                    try { hyp = pkt.GetHypnoses(); } catch { }
                    for (int i = 0; i < 4; i++)
                    {
                        pkt.PlantOnZombie(plantObj.targetZombie, hyp, false, accountId);
                    }
                    return;
                }

                if (pkt.requiresPlantTarget || pkt.RequiresFriendlyCharacterTarget)
                {
                    return;
                }

                var charCfg = pkt.characterConfig;
                AcquireCoverSelfBypass(charCfg, out bool bypassedCoverSelf);
                TowerDefenseCharacterConfig restoreCfg = bypassedCoverSelf ? charCfg : null;

                if (pkt.plantUseCell)
                {
                    SpawnFiveFoldUseCellChain(pkt, planted.gridPos, accountId, 4, restoreCfg);
                    return;
                }

                try
                {
                    for (int i = 0; i < 4; i++)
                    {
                        pkt.Plant(planted.gridPos, false, true, accountId, true, false, null);
                    }
                }
                finally
                {
                    if (restoreCfg != null)
                    {
                        ReleaseCoverSelfBypassDeferred(restoreCfg);
                    }
                }
            }
            catch { }
            finally
            {
                _isSpawningFiveFoldClone = false;
            }
        }

        private string GivePacketToPlayer(string packetKey)
        {
            try
            {
                string key = (packetKey ?? "").Trim();
                if (string.IsNullOrEmpty(key)) return "请输入卡牌 Key（如 PlantPeashooter）";
                var tdm = TowerDefenseManager.Instance;
                if (tdm == null || !GodotObject.IsInstanceValid(tdm) || !tdm.IsGameRunning())
                {
                    return "请先进入战斗关卡后再发卡";
                }
                var cfg = TowerDefenseManager.GetPacketConfig(key);
                if (cfg == null)
                {
                    return "未找到卡牌配置：" + key;
                }
                var sb = tdm.GetSeedBank();
                if (sb != null && GodotObject.IsInstanceValid(sb) && sb.CanAddPacket())
                {
                    tdm.AddPacket(key, null);
                    return "已将卡牌「" + key + "」加入卡槽";
                }
                var spawnPos = tdm.GetRewardSpawnPosition();
                tdm.SpawnPacket(cfg, spawnPos, 60.0, true, false, false, null);
                return "卡槽已满，已将卡牌「" + key + "」掉落到场上";
            }
            catch (Exception ex)
            {
                return "发卡失败：" + ex.Message;
            }
        }

        private string RunGardenOperation(string op, int intVal)
        {
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                var screen = (tree?.CurrentScene != null && GodotObject.IsInstanceValid(tree.CurrentScene))
                    ? FindFirstNodeOfType<ZenGardenScreen>(tree.CurrentScene)
                    : null;

                if (screen != null && screen.Session != null && screen.Session.State != null)
                {
                    string msg = MutateGardenState(screen.Session.State, op, intVal);
                    EnqueueGardenTask(() => SaveAndRefreshGardenScreenAsync(screen));
                    return msg;
                }

                EnqueueGardenTask(() => RunGardenSessionOfflineAsync(op, intVal));
                switch (op)
                {
                    case "max_supplies": return "正在后台写入：花园全部消耗品已设为 999";
                    case "unlock_all": return "正在后台写入：已解锁全部花园升级与蜗牛";
                    case "care_all": return "正在后台写入：花园全部植物已满成熟并收取金币";
                    case "set_tree_height": return "正在后台写入：智慧树高度已设为 " + Math.Max(0, intVal) + " 英尺";
                    default: return "已提交花园修改";
                }
            }
            catch (Exception ex)
            {
                return "禅境花园操作失败：" + ex.Message;
            }
        }

        private void EnqueueGardenTask(Func<Task> work)
        {
            Task prev = _gardenOpTail ?? Task.CompletedTask;
            _gardenOpTail = RunSerializedGardenAsync(prev, work);
        }

        private async Task RunSerializedGardenAsync(Task prev, Func<Task> work)
        {
            try { await prev; } catch { }
            try { await work(); }
            catch (Exception ex)
            {
                LogWarnThrottled("garden_queue", ex);
            }
        }

        private static string MutateGardenState(ZenGardenState state, string op, int intVal)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long thirtyDays = 86400L * 30L;
            switch (op)
            {
                case "max_supplies":
                    state.Fertilizer = 999;
                    state.Spray = 999;
                    state.Chocolate = 999;
                    state.TreeFood = 999;
                    return "已将肥料 / 杀虫剂 / 巧克力 / 智慧树肥料全部设为 999";

                case "unlock_all":
                    state.HasSnail = true;
                    state.SnailAwakeUntil = now + thirtyDays;
                    state.SnailChocolateUntil = now + thirtyDays;
                    if (state.Upgrades != null)
                    {
                        foreach (ZenGardenUpgrade up in Enum.GetValues(typeof(ZenGardenUpgrade)))
                        {
                            state.Upgrades.Add(up);
                        }
                    }
                    return "已解锁全部花园升级、蜗牛及 30 天巧克力加速";

                case "care_all":
                {
                    int plants = 0;
                    if (state.Plants != null)
                    {
                        for (int i = 0; i < state.Plants.Count; i++)
                        {
                            var pl = state.Plants[i];
                            if (pl == null) continue;
                            pl.Age = 3;
                            pl.Waterings = pl.WaterTarget;
                            pl.WantsMusic = false;
                            pl.HappySince = now;
                            pl.HappyUntil = now + thirtyDays;
                            pl.ChocolateUntil = now + thirtyDays;
                            pl.NextCareAt = 0;
                            pl.NextCoinAt = 0;
                            plants++;
                        }
                    }
                    long coins = 0;
                    if (state.Drops != null && state.Drops.Count > 0)
                    {
                        long threshold = Math.Max(now, state.LastObservedTime);
                        for (int i = state.Drops.Count - 1; i >= 0; i--)
                        {
                            var drop = state.Drops[i];
                            if (drop == null) continue;
                            if (drop.ExpiresAt > threshold && drop.Value > 0)
                            {
                                coins += drop.Value;
                            }
                            state.Drops.RemoveAt(i);
                        }
                        if (coins > 0)
                        {
                            var tdm = TowerDefenseManager.Instance;
                            if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.coinBank != null && GodotObject.IsInstanceValid(tdm.coinBank))
                            {
                                long cur = Math.Max(0L, tdm.coinBank.num);
                                tdm.coinBank.SetNum(cur + coins);
                                var gsm = GameSaveManager.Instance;
                                if (gsm != null && GodotObject.IsInstanceValid(gsm))
                                {
                                    try { gsm.Save(); } catch { }
                                }
                            }
                        }
                    }
                    return "已照料 " + plants + " 株植物（全成熟且开心）" + (coins > 0 ? ("，并入账 " + coins + " 金币") : "");
                }

                case "set_tree_height":
                {
                    int h = Math.Max(0, intVal);
                    state.TreeHeight = h;
                    return "已将智慧树高度设为 " + h + " 英尺";
                }

                default:
                    return "未知花园操作";
            }
        }

        private async Task SaveAndRefreshGardenScreenAsync(ZenGardenScreen screen)
        {
            try
            {
                if (screen == null || !GodotObject.IsInstanceValid(screen) || screen.Session == null) return;
                if (screen.Session.IsSaving && screen.Session.PendingSave != null)
                {
                    try { await screen.Session.PendingSave; } catch { }
                }
                if (!GodotObject.IsInstanceValid(screen) || screen.Session == null) return;
                await screen.Session.Save();
                if (GodotObject.IsInstanceValid(screen))
                {
                    var mRef = typeof(ZenGardenScreen).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
                    mRef?.Invoke(screen, null);
                    var mTools = typeof(ZenGardenScreen).GetMethod("RefreshTools", BindingFlags.Instance | BindingFlags.NonPublic);
                    mTools?.Invoke(screen, null);
                }
            }
            catch (Exception ex)
            {
                LogWarnThrottled("garden_save", "SaveAndRefreshGardenScreenAsync failed: " + ex.Message);
            }
        }

        private async Task RunGardenSessionOfflineAsync(string op, int intVal)
        {
            try
            {
                var session = await ZenGardenSession.CreateAsync();
                if (session == null || session.State == null) return;
                MutateGardenState(session.State, op, intVal);
                await session.Save();
            }
            catch (Exception ex)
            {
                LogWarnThrottled("garden_offline", "RunGardenSessionOfflineAsync failed: " + ex.Message);
            }
        }

        private static Godot.Collections.Dictionary GetSaveInitDict(string memberName)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            var t = typeof(GameSaveManager);
            var f = t.GetField(memberName, flags);
            if (f != null && f.GetValue(null) is Godot.Collections.Dictionary fd) return fd;
            var p = t.GetProperty(memberName, flags);
            if (p != null && p.GetValue(null) is Godot.Collections.Dictionary pd) return pd;
            return null;
        }

        private string UnlockAllFeaturesSave()
        {
            try
            {
                var gsm = GameSaveManager.Instance;
                var gfm = GlobalFeatureManager.Instance;
                if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return "存档管理器未就绪";
                var initDict = GetSaveInitDict("FEATURE_INIT_DICT");
                if (initDict == null) return "未读取到特性定义表";
                int count = 0;
                foreach (var k in initDict.Keys)
                {
                    string key = k.ToString();
                    if (string.IsNullOrEmpty(key)) continue;
                    try
                    {
                        if (gfm != null && GodotObject.IsInstanceValid(gfm) && gfm.IsRegistered(key))
                        {
                            gfm.Unlock(key, false);
                        }
                        else if (gsm.GetFeatureValue(key) <= 0)
                        {
                            gsm.SetFeatureValue(key, Variant.From(1));
                        }
                        count++;
                    }
                    catch { }
                }
                gsm.Save();
                return "已永久解锁全部 " + count + " 项全局特性并写入存档";
            }
            catch (Exception ex)
            {
                return "解锁全局特性失败：" + ex.Message;
            }
        }

        private string UnlockAllLevelsSave()
        {
            try
            {
                var gsm = GameSaveManager.Instance;
                if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return "存档管理器未就绪";
                var initDict = GetSaveInitDict("LEVEL_INIT_DICT");
                if (initDict == null) return "未读取到关卡定义表";
                int count = 0;
                foreach (var k in initDict.Keys)
                {
                    string key = k.ToString();
                    if (string.IsNullOrEmpty(key)) continue;
                    try
                    {
                        var val = gsm.GetLevelValue(key) ?? new Godot.Collections.Dictionary();
                        val["Finish"] = Variant.From(true);
                        val["Normal"] = Variant.From(true);
                        gsm.SetLevelValue(key, val);
                        count++;
                    }
                    catch { }
                }
                gsm.Save();
                return "已永久解锁全部 " + count + " 个关卡并写入存档";
            }
            catch (Exception ex)
            {
                return "永久解锁关卡失败：" + ex.Message;
            }
        }

        private string UnlockAllPacketsSave()
        {
            try
            {
                var gsm = GameSaveManager.Instance;
                if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return "存档管理器未就绪";
                var initDict = GetSaveInitDict("TOWER_DEFENSE_PACKET_INIT_DICT");
                if (initDict == null) return "未读取到卡牌定义表";
                int count = 0;
                foreach (var k in initDict.Keys)
                {
                    string key = k.ToString();
                    if (string.IsNullOrEmpty(key)) continue;
                    try
                    {
                        var val = gsm.GetTowerDefensePacketValue(key) ?? new Godot.Collections.Dictionary();
                        val["Unlock"] = Variant.From(true);
                        gsm.SetTowerDefensePacketValue(key, val);
                        count++;
                    }
                    catch { }
                }
                gsm.Save();
                return "已永久解锁全部 " + count + " 张植物/道具卡牌并写入存档";
            }
            catch (Exception ex)
            {
                return "永久解锁卡牌失败：" + ex.Message;
            }
        }

        private string SkipAllTutorialsSave()
        {
            try
            {
                var gsm = GameSaveManager.Instance;
                if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return "存档管理器未就绪";
                var initDict = GetSaveInitDict("TUTORIAL_INIT_DICT");
                if (initDict == null) return "未读取到教程定义表";
                int count = 0;
                foreach (var k in initDict.Keys)
                {
                    string key = k.ToString();
                    if (string.IsNullOrEmpty(key)) continue;
                    try
                    {
                        gsm.SetTutorialValue(key, true);
                        count++;
                    }
                    catch { }
                }
                gsm.Save();
                return "已标记跳过全部 " + count + " 项新手教程并写入存档";
            }
            catch (Exception ex)
            {
                return "跳过教程失败：" + ex.Message;
            }
        }

        private string BuildStatusJson(string message)
        {
            var cm = CommandManager.Instance;
            bool cmValid = cm != null && GodotObject.IsInstanceValid(cm);

            var tdm = TowerDefenseManager.Instance;
            bool tdmValid = tdm != null && GodotObject.IsInstanceValid(tdm);

            var gsm = GameSaveManager.Instance;
            bool gsmValid = gsm != null && GodotObject.IsInstanceValid(gsm);

            var g = Global.Instance;
            string gameVer = (g != null && GodotObject.IsInstanceValid(g)) ? (g.version ?? "") : "";

            long sun = -1;
            long coin = -1;
            int crystal = -1;
            bool inBattle = false;
            int plantCount = 0;
            int zombieCount = 0;
            int vaseCount = 0;
            int obstacleCount = 0;

            if (tdmValid)
            {
                try
                {
                    sun = tdm.GetSun();
                    inBattle = sun >= 0 || (tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl));
                }
                catch { }

                try
                {
                    if (tdm.coinBank != null && GodotObject.IsInstanceValid(tdm.coinBank))
                    {
                        coin = tdm.coinBank.num;
                    }
                }
                catch { }

                try
                {
                    var reg = tdm.characterRegistry;
                    if (reg != null && GodotObject.IsInstanceValid(reg))
                    {
                        var list = reg.GetCleanCharactersList();
                        if (list != null)
                        {
                            for (int i = 0; i < list.Count; i++)
                            {
                                var ch = list[i];
                                if (ch == null || !GodotObject.IsInstanceValid(ch)) continue;
                                if (ch is TowerDefenseVase) vaseCount++;
                                else if (ch is TowerDefenseCrater || ch is TowerDefenseGravestone) obstacleCount++;
                                else if (ch is TowerDefensePlant) plantCount++;
                                else if (ch is TowerDefenseZombie) zombieCount++;
                            }
                        }
                    }
                }
                catch { }
            }

            if (gsmValid)
            {
                try
                {
                    var v = gsm.GetKeyValue("CrystalNum");
                    if (v.VariantType != Variant.Type.Nil)
                    {
                        crystal = v.AsInt32();
                    }
                }
                catch { }
            }

            int currentWave = 0;
            int totalWaves = 0;
            double waveHp = 0;
            double waveHpTotal = 0;
            var wave = TowerDefenseBattleFeatureWave.Instance;
            if (wave != null && GodotObject.IsInstanceValid(wave))
            {
                inBattle = true;
                currentWave = wave.currentWave;
                totalWaves = wave.config?.wave?.Count ?? 0;
                waveHp = wave.currentHpPoint;
                waveHpTotal = wave.currentHpPointTotal;
            }

            bool inGameAccelOn = false;
            var lc = GetActiveLevelControl();
            if (lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X))
            {
                inGameAccelOn = lc.checkBox2X.ButtonPressed;
                if (inGameAccelOn)
                {
                    double baseScale = (lc.levelConfig != null && GodotObject.IsInstanceValid(lc.levelConfig) && lc.levelConfig.baseTimeScale > 0.0)
                        ? lc.levelConfig.baseTimeScale : 1.0;
                    double targetScale = baseScale * _customAccelSpeed;
                    var tree = Engine.GetMainLoop() as SceneTree;
                    bool isPaused = tree != null && tree.Paused;
                    if (!isPaused && Math.Abs(Engine.TimeScale - targetScale) > 0.02)
                    {
                        ApplyCustomAccelSpeed(lc);
                    }
                }
            }

            if (inBattle)
            {
                if (_clearFog) ApplyClearFog(true);
                if (_conveyorFast) ApplyConveyorFast(true);
                if (_slotFree) ApplySlotFree(true);
                if (_noSleep) WakeAllPlants();
                if (_freePlace) ApplyFreePlace(true);
                if (_expandSlots) ApplyExpandSlots(true);
            }

            var ctx = DetectSceneContext(tdm, tdmValid, g, inBattle, sun, plantCount, zombieCount, vaseCount, obstacleCount, wave);

            bool isSurvival = wave != null && GodotObject.IsInstanceValid(wave) && wave.isSurvival;
            int survivalRound = (isSurvival && wave.survivalRunner != null) ? wave.survivalRunner.roundNum : 0;

            double fps = Engine.GetFramesPerSecond();
            double speed = Global.TimeScale;

            var sb = new StringBuilder(1024);
            sb.Append("{\"ok\":true");
            if (message != null)
            {
                sb.Append(",\"message\":").Append(JsonEscape(message));
            }
            sb.Append(",\"version\":").Append(JsonEscape(gameVer));
            sb.Append(",\"bridgeVersion\":\"").Append(BridgeVersion).Append('"');
            sb.Append(",\"inBattle\":").Append(inBattle ? "true" : "false");
            sb.Append(",\"sceneKey\":").Append(JsonEscape(ctx.SceneKey));
            sb.Append(",\"levelTitle\":").Append(JsonEscape(ctx.LevelTitle));
            sb.Append(",\"levelSource\":").Append(JsonEscape(ctx.LevelSource));
            sb.Append(",\"processType\":").Append(JsonEscape(ctx.ProcessType));
            sb.Append(",\"traits\":");
            AppendStringArray(sb, ctx.Traits);
            sb.Append(",\"traitLabels\":");
            AppendStringArray(sb, ctx.TraitLabels);
            sb.Append(",\"fps\":").Append(Math.Round(fps).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"sun\":").Append(sun.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"coin\":").Append(coin.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"crystal\":").Append(crystal.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"currentWave\":").Append(currentWave.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"totalWaves\":").Append(totalWaves.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"isSurvival\":").Append(isSurvival ? "true" : "false");
            sb.Append(",\"survivalRound\":").Append(survivalRound.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"waveHp\":").Append(Math.Round(waveHp).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"waveHpTotal\":").Append(Math.Round(waveHpTotal).ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"plants\":").Append(plantCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"zombies\":").Append(zombieCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"timeScale\":").Append(speed.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(",\"accelSpeed\":").Append(_customAccelSpeed.ToString("F2", CultureInfo.InvariantCulture));
            sb.Append(",\"inGameAccelOn\":").Append(inGameAccelOn ? "true" : "false");
            string renderingDriver = "";
            try { renderingDriver = RenderingServer.GetCurrentRenderingDriverName() ?? ""; } catch { }
            sb.Append(",\"renderingDriver\":").Append(JsonEscape(renderingDriver));
            string curShovel = "";
            try { curShovel = ShovelCommand._GetCurrentShovel() ?? ShovelCommand.currentShovel ?? ""; } catch { }
            sb.Append(",\"currentShovel\":").Append(JsonEscape(curShovel));
            sb.Append(",\"shovels\":");
            AppendStringArray(sb, GetAvailableShovelNames());
            sb.Append(",\"toggles\":{");
            AppendBool(sb, "sunMax", _freePlant, true);
            AppendBool(sb, "coinMax", cmValid && cm.debugCoinMax, false);
            AppendBool(sb, "noCooldown", cmValid && cm.debugPacketColdDown, false);
            AppendBool(sb, "packetOpenAll", _packetOpenAll, false);
            AppendBool(sb, "packetSelect", cmValid && cm.debugPacketSelect, false);
            AppendBool(sb, "unlimitedFire", _unlimitedFire, false);
            AppendBool(sb, "plantInvincible", _plantInvincible, false);
            AppendBool(sb, "oneHitKill", _oneHitKill, false);
            AppendBool(sb, "zombieInvincible", _zombieInvincible, false);
            AppendBool(sb, "oneHitKillPlant", _oneHitKillPlant, false);
            AppendBool(sb, "zombieSpeed", _zombieSpeed, false);
            AppendBool(sb, "noLose", cmValid && cm.debugNoLose, false);
            AppendBool(sb, "brainInvincible", _brainInvincible, false);
            AppendBool(sb, "autoCollectSun", _autoCollectSun, false);
            AppendBool(sb, "autoCollectCoin", _autoCollectCoin, false);
            AppendBool(sb, "wavePaused", cmValid && cm.debugWavePaused, false);
            AppendBool(sb, "noZombieSpawn", cmValid && cm.debugNoZombieSpawn, false);
            AppendBool(sb, "openAllLevel", cmValid && cm.debugOpenAllLevel, false);
            AppendBool(sb, "openAllCustom", _unlockAllAlmanac, false);
            AppendBool(sb, "openGlove", cmValid && cm.debugOpenGlove, false);
            AppendBool(sb, "debugPanel", cmValid && cm.debug, false);
            AppendBool(sb, "clearFog", _clearFog, false);
            AppendBool(sb, "vaseXray", _vaseXray, false);
            AppendBool(sb, "conveyorFast", _conveyorFast, false);
            AppendBool(sb, "slotFree", _slotFree, false);
            AppendBool(sb, "noSleep", _noSleep, false);
            AppendBool(sb, "freePlace", _freePlace, false);
            AppendBool(sb, "expandSlots", _expandSlots, false);
            AppendBool(sb, "gemFree", _gemFree, false);
            AppendBool(sb, "freezeZombies", _freezeZombies, false);
            AppendBool(sb, "dismemberEffect", _dismemberEffect, false);
            AppendBool(sb, "hammerFast", _hammerFast, false);
            AppendBool(sb, "shopFree", _shopFree, false);
            AppendBool(sb, "clickEditHp", _clickEditHp, false);
            AppendBool(sb, "fiveFoldPlant", _fiveFoldPlant, false);
            bool effectiveNoPause = _smartNoPause || IsInGameBackgrounderEnabled(GameSaveManager.Instance);
            AppendBool(sb, "smartNoPause", effectiveNoPause, false);
            sb.Append("}}");
            return sb.ToString();
        }

        private static void AppendStringArray(StringBuilder sb, List<string> items)
        {
            sb.Append('[');
            for (int i = 0; i < items.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(JsonEscape(items[i]));
            }
            sb.Append(']');
        }

        private static void AppendBool(StringBuilder sb, string key, bool val, bool first)
        {
            if (!first) sb.Append(',');
            sb.Append('"').Append(key).Append("\":").Append(val ? "true" : "false");
        }

        private static string JsonEscape(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 4);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
