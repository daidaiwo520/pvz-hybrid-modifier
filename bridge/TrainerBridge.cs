using System;
using System.Collections.Generic;
using System.Globalization;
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
        public const string BridgeVersion = "1.5.0";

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
        private volatile int _trainerPid;
        private bool _hasOrigBackgrounder;
        private bool _origBackgrounder;
        private bool? _lastAppliedBackgrounder;
        private bool _physicsFrameHooked;

        // Custom in-game "加速" checkbox multiplier (vanilla default = 1.5x)
        private double _customAccelSpeed = 1.5;
        private TowerDefenseControl _cachedSpeedControl;
        private readonly HashSet<ulong> _hookedAccelBoxes = new HashSet<ulong>();

        private readonly Dictionary<ulong, double> _plantOriginalTimeScales = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, double> _zombieOriginalTimeScales = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, double> _conveyorOriginalIntervals = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, (int cost, double cooldown)> _slotOriginalSettings = new Dictionary<ulong, (int, double)>();
        private readonly Dictionary<ulong, TowerDefenseInGamePacketShow> _vasePacketShowCache = new Dictionary<ulong, TowerDefenseInGamePacketShow>();
        private readonly Dictionary<ulong, List<TowerDefenseEnum.PLANTGRIDTYPE>> _cellOriginalGridTypes = new Dictionary<ulong, List<TowerDefenseEnum.PLANTGRIDTYPE>>();
        private readonly Dictionary<ulong, (int fillCost, int refreshCost)> _gemOriginalCosts = new Dictionary<ulong, (int, int)>();
        private bool _hasOrigSeedBankMax;
        private int _origSeedBankMax;
        private bool _vaseProcessFrameHooked;

        // Backup of sun before manual modification in current battle
        private bool _hasSunBackup;
        private ulong _sunBackupBattleId;
        private long _sunBeforeEdit;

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
                    if (!_unlimitedFire && !_vaseXray && !_zombieSpeed && !_noSleep) return;
                    Callable.From(() =>
                    {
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
            SetSmartNoPauseEnabled(false);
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
            _hasOrigSeedBankMax = false;
        }

        private void OnBattleEntered()
        {
            EnsureAccelBoxHooked();
            if (_unlimitedFire) ApplyRapidFireToAllPlants();
            if (_zombieSpeed) ApplySpeedToAllZombies();
            if (_noSleep) WakeAllPlants();
            if (_freePlant) RefreshAllPacketCards();
            if (_clearFog) ApplyClearFog(true);
            if (_vaseXray) SetVaseXrayHook(true);
            if (_conveyorFast) ApplyConveyorFast(true);
            if (_slotFree) ApplySlotFree(true);
            if (_freePlace) ApplyFreePlace(true);
            if (_expandSlots) ApplyExpandSlots(true);
            if (_gemFree) ApplyGemFree(true);
        }

        private void OnBattleExited()
        {
            _hasSunBackup = false;
            _sunBackupBattleId = 0;
            _cachedSpeedControl = null;
            _hookedAccelBoxes.Clear();
            _plantOriginalTimeScales.Clear();
            _zombieOriginalTimeScales.Clear();
            _conveyorOriginalIntervals.Clear();
            _slotOriginalSettings.Clear();
            _vasePacketShowCache.Clear();
            _cellOriginalGridTypes.Clear();
            _gemOriginalCosts.Clear();
            _hasOrigSeedBankMax = false;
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

        private void ApplyRapidFireToPlant(TowerDefensePlant plant)
        {
            if (plant == null || !GodotObject.IsInstanceValid(plant)) return;
            ulong id = plant.GetInstanceId();
            double baseScale;
            if (!_plantOriginalTimeScales.TryGetValue(id, out baseScale))
            {
                baseScale = plant.timeScaleInit > 0.0 ? plant.timeScaleInit : (plant.timeScale > 0.0 ? plant.timeScale : 1.0);
                _plantOriginalTimeScales[id] = baseScale;
            }
            double boosted = baseScale * RapidFireMultiplier;
            plant.timeScaleInit = boosted;
            plant.timeScale = boosted;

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
            catch { }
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

        private TowerDefenseControl GetActiveLevelControl()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm != null && GodotObject.IsInstanceValid(tdm) &&
                tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl))
            {
                _cachedSpeedControl = tdm.currentControl;
                return tdm.currentControl;
            }

            if (_cachedSpeedControl != null && GodotObject.IsInstanceValid(_cachedSpeedControl))
            {
                return _cachedSpeedControl;
            }
            _cachedSpeedControl = null;

            var tree = Engine.GetMainLoop() as SceneTree;
            if (tree == null) return null;

            if (tree.CurrentScene != null && GodotObject.IsInstanceValid(tree.CurrentScene))
            {
                var found = FindControlRecursive(tree.CurrentScene, 5);
                if (found != null)
                {
                    _cachedSpeedControl = found;
                    return found;
                }
            }
            if (tree.Root != null)
            {
                var found = FindControlRecursive(tree.Root, 5);
                if (found != null)
                {
                    _cachedSpeedControl = found;
                    return found;
                }
            }
            return null;
        }

        private static TowerDefenseControl FindControlRecursive(Node node, int maxDepth)
        {
            if (node == null || maxDepth < 0 || !GodotObject.IsInstanceValid(node)) return null;
            if (node is TowerDefenseControl ctrl) return ctrl;
            if (maxDepth == 0) return null;
            int cnt = node.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                var hit = FindControlRecursive(node.GetChild(i), maxDepth - 1);
                if (hit != null) return hit;
            }
            return null;
        }

        private void EnsureAccelBoxHooked()
        {
            var lc = GetActiveLevelControl();
            if (lc == null || lc.checkBox2X == null || !GodotObject.IsInstanceValid(lc.checkBox2X)) return;

            ulong boxId = lc.checkBox2X.GetInstanceId();
            if (_hookedAccelBoxes.Add(boxId))
            {
                TowerDefenseControl captured = lc;
                lc.checkBox2X.Toggled += pressed =>
                {
                    if (pressed)
                    {
                        Callable.From(() => ApplyCustomAccelSpeed(captured)).CallDeferred();
                    }
                };
                if (lc.checkBox2X.ButtonPressed && Math.Abs(_customAccelSpeed - 1.5) > 0.01)
                {
                    Callable.From(() => ApplyCustomAccelSpeed(captured)).CallDeferred();
                }
            }
        }

        private void ApplyCustomAccelSpeed(TowerDefenseControl lc)
        {
            if (lc == null || !GodotObject.IsInstanceValid(lc)) return;
            if (lc.checkBox2X == null || !GodotObject.IsInstanceValid(lc.checkBox2X)) return;
            if (!lc.checkBox2X.ButtonPressed) return;

            double baseScale = 1.0;
            if (lc.levelConfig != null && GodotObject.IsInstanceValid(lc.levelConfig) && lc.levelConfig.baseTimeScale > 0.0)
            {
                baseScale = lc.levelConfig.baseTimeScale;
            }
            double targetScale = baseScale * _customAccelSpeed;

            // Update saveTimeScale on any currently open pause/option dialogs so closing them restores the NEW speed
            bool hasOpenDialog = false;
            try
            {
                var tree = Engine.GetMainLoop() as SceneTree;
                if (tree?.Root != null)
                {
                    hasOpenDialog = UpdateOpenDialogsSavedTimeScale(tree.Root, targetScale, 5);
                }
            }
            catch { }

            Global.TimeScale = targetScale;
            if (hasOpenDialog)
            {
                // Keep dialog UI animation at 1.0x while paused; CloseDialog will restore targetScale
                Engine.TimeScale = 1.0;
            }
        }

        private static bool UpdateOpenDialogsSavedTimeScale(Node node, double targetScale, int maxDepth)
        {
            if (node == null || maxDepth < 0 || !GodotObject.IsInstanceValid(node)) return false;
            bool found = false;
            if (node is DialogBoxBase dlg && dlg.Visible)
            {
                try
                {
                    dlg.saveTimeScale = targetScale;
                    found = true;
                }
                catch { }
            }
            if (maxDepth == 0) return found;
            int cnt = node.GetChildCount();
            for (int i = 0; i < cnt; i++)
            {
                if (UpdateOpenDialogsSavedTimeScale(node.GetChild(i), targetScale, maxDepth - 1))
                {
                    found = true;
                }
            }
            return found;
        }

        private ulong GetCurrentBattleId()
        {
            var tdm = TowerDefenseManager.Instance;
            if (tdm == null || !GodotObject.IsInstanceValid(tdm)) return 0;
            if (tdm.currentControl != null && GodotObject.IsInstanceValid(tdm.currentControl))
            {
                return tdm.currentControl.GetInstanceId();
            }
            return 0;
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

                if (fog.fogNode != null && GodotObject.IsInstanceValid(fog.fogNode))
                {
                    fog.fogNode.Visible = !enabled;
                }
                if (enabled)
                {
                    try { fog.BlowAllEffectEmit(); } catch { }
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

        private void ApplyConveyorFast(bool enabled)
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var conv = ctrl.GetFeature((StringName)"ConveyorBelt") as TowerDefenseBattleFeatureConveyorBelt;
                if (conv == null || !GodotObject.IsInstanceValid(conv) || conv.config == null) return;

                ulong id = conv.GetInstanceId();
                if (enabled)
                {
                    if (!_conveyorOriginalIntervals.ContainsKey(id))
                    {
                        _conveyorOriginalIntervals[id] = conv.config.interval > 0.0 ? conv.config.interval : 3.0;
                    }
                    conv.config.interval = 0.35;
                }
                else
                {
                    double orig;
                    if (_conveyorOriginalIntervals.TryGetValue(id, out orig))
                    {
                        conv.config.interval = orig > 0.0 ? orig : 3.0;
                        _conveyorOriginalIntervals.Remove(id);
                    }
                }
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

        private void ApplyGemFree(bool enabled)
        {
            try
            {
                var ctrl = TowerDefenseManager.Instance?.currentControl;
                if (ctrl == null || !GodotObject.IsInstanceValid(ctrl)) return;
                var gem = ctrl.GetFeature((StringName)"GemMatch") as TowerDefenseBattleFeatureGemMatch;
                if (gem == null || !GodotObject.IsInstanceValid(gem) || gem.config == null) return;

                ulong gid = gem.GetInstanceId();
                if (enabled)
                {
                    if (!_gemOriginalCosts.ContainsKey(gid))
                    {
                        _gemOriginalCosts[gid] = (gem.config.fillHoleCost, gem.config.refreshBoardCost);
                    }
                    gem.config.fillHoleCost = 0;
                    gem.config.refreshBoardCost = 0;
                }
                else
                {
                    (int fillCost, int refreshCost) orig;
                    if (_gemOriginalCosts.TryGetValue(gid, out orig))
                    {
                        gem.config.fillHoleCost = orig.fillCost;
                        gem.config.refreshBoardCost = orig.refreshCost;
                        _gemOriginalCosts.Remove(gid);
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

        private void SetSmartNoPauseEnabled(bool enabled)
        {
            var gsm = GameSaveManager.Instance;
            bool gsmValid = gsm != null && GodotObject.IsInstanceValid(gsm);
            var tree = Engine.GetMainLoop() as SceneTree;

            if (enabled)
            {
                if (!_smartNoPause && gsmValid && !_hasOrigBackgrounder)
                {
                    try
                    {
                        var v = gsm.GetConfigValue("Backgrounder");
                        _origBackgrounder = v.VariantType != Variant.Type.Nil && v.AsBool();
                        _hasOrigBackgrounder = true;
                    }
                    catch { }
                }
                _smartNoPause = true;
                _lastAppliedBackgrounder = null;
                if (tree != null && !_physicsFrameHooked)
                {
                    tree.PhysicsFrame += OnSmartNoPausePhysicsFrame;
                    _physicsFrameHooked = true;
                }
                OnSmartNoPausePhysicsFrame();
            }
            else
            {
                _smartNoPause = false;
                if (tree != null && _physicsFrameHooked)
                {
                    tree.PhysicsFrame -= OnSmartNoPausePhysicsFrame;
                    _physicsFrameHooked = false;
                }
                if (gsmValid && _hasOrigBackgrounder)
                {
                    try
                    {
                        gsm.SetConfigValue("Backgrounder", Variant.From(_origBackgrounder));
                    }
                    catch { }
                    _hasOrigBackgrounder = false;
                }
                _lastAppliedBackgrounder = null;
            }
        }

        private void OnSmartNoPausePhysicsFrame()
        {
            if (!_smartNoPause) return;
            var gsm = GameSaveManager.Instance;
            if (gsm == null || !GodotObject.IsInstanceValid(gsm)) return;

            bool trainerFocused = false;
            int targetPid = _trainerPid;
            if (targetPid > 0)
            {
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
            _pipeThread = new Thread(PipeLoop)
            {
                IsBackground = true,
                Name = "PvzTrainerBridgePipe"
            };
            _pipeThread.Start();
        }

        private void PipeLoop()
        {
            byte[] buf = new byte[4096];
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

                    int total = 0;
                    int nl = -1;
                    while (total < buf.Length)
                    {
                        byte[] chunk = new byte[Math.Min(1024, buf.Length - total)];
                        if (!ReadFile(hPipe, chunk, (uint)chunk.Length, out uint read, IntPtr.Zero) || read == 0)
                        {
                            break;
                        }
                        Buffer.BlockCopy(chunk, 0, buf, total, (int)read);
                        for (int i = total; i < total + (int)read; i++)
                        {
                            if (buf[i] == (byte)'\n')
                            {
                                nl = i;
                                break;
                            }
                        }
                        total += (int)read;
                        if (nl >= 0) break;
                    }

                    int len = nl >= 0 ? nl : total;
                    if (len > 0)
                    {
                        string req = Encoding.UTF8.GetString(buf, 0, len).Trim();
                        if (!string.IsNullOrEmpty(req))
                        {
                            string resp = DispatchOnMainThread(req) + "\n";
                            byte[] outBytes = Encoding.UTF8.GetBytes(resp);
                            WriteFile(hPipe, outBytes, (uint)outBytes.Length, out _, IntPtr.Zero);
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
            string result = "{\"ok\":false,\"error\":\"timeout\"}";
            using var done = new ManualResetEventSlim(false);
            try
            {
                Callable.From(() =>
                {
                    try
                    {
                        result = ProcessRequestOnMainThread(requestJson);
                    }
                    catch (Exception ex)
                    {
                        result = "{\"ok\":false,\"error\":" + JsonEscape(ex.Message) + "}";
                    }
                    finally
                    {
                        done.Set();
                    }
                }).CallDeferred();

                if (!done.Wait(2500, CancellationToken.None))
                {
                    return "{\"ok\":false,\"error\":\"main_thread_timeout\"}";
                }
            }
            catch (Exception ex)
            {
                return "{\"ok\":false,\"error\":" + JsonEscape(ex.Message) + "}";
            }
            return result;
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
                    var tdm = TowerDefenseManager.Instance;
                    if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.GetSun() >= 0)
                    {
                        ulong battleId = GetCurrentBattleId();
                        if (!_hasSunBackup || _sunBackupBattleId != battleId)
                        {
                            _sunBeforeEdit = tdm.GetSun();
                            _sunBackupBattleId = battleId;
                            _hasSunBackup = true;
                        }
                        tdm.SetSun(val);
                        return BuildStatusJson("已设置阳光为 " + val);
                    }
                    return BuildStatusJson("当前不在战斗关卡中，无法设置阳光");
                }

                case "set_coin":
                {
                    long val = root.TryGetProperty("value", out var vEl) ? vEl.GetInt64() : 0;
                    if (val < 0) val = 0;
                    var tdm = TowerDefenseManager.Instance;
                    if (tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.coinBank != null && GodotObject.IsInstanceValid(tdm.coinBank))
                    {
                        tdm.coinBank.SetNum(val);
                        var gsm = GameSaveManager.Instance;
                        if (gsm != null && GodotObject.IsInstanceValid(gsm))
                        {
                            gsm.Save();
                        }
                        return BuildStatusJson("已设置金币为 " + val);
                    }
                    return BuildStatusJson("金币银行尚未就绪");
                }

                case "set_crystal":
                {
                    int val = root.TryGetProperty("value", out var vEl) ? vEl.GetInt32() : 0;
                    if (val < 0) val = 0;
                    var gsm = GameSaveManager.Instance;
                    if (gsm != null && GodotObject.IsInstanceValid(gsm))
                    {
                        gsm.SetKeyValue("CrystalNum", Variant.From(val));
                        gsm.Save();
                        return BuildStatusJson("已设置钻石为 " + val);
                    }
                    return BuildStatusJson("存档管理器尚未就绪");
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
                    return val ? "已开启卡牌无冷却" : "已关闭卡牌无冷却";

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
                    return val ? "已开启宝石迷阵免费填坑与刷新" : "已恢复宝石迷阵原消耗";

                case "smartNoPause":
                    SetSmartNoPauseEnabled(val);
                    return val ? "已开启：操作修改器时不暂停，切其他窗口仍暂停" : "已关闭操作不暂停，恢复原版失焦行为";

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

                case "reset_all":
                {
                    string[] keys = {
                        "sunMax", "coinMax", "noCooldown", "packetOpenAll", "packetSelect",
                        "unlimitedFire", "plantInvincible", "oneHitKill", "zombieInvincible", "oneHitKillPlant", "zombieSpeed",
                        "noLose", "brainInvincible",
                        "autoCollectSun", "autoCollectCoin", "wavePaused", "noZombieSpawn",
                        "openAllLevel", "openAllCustom", "openGlove", "debugPanel",
                        "clearFog", "vaseXray", "conveyorFast", "slotFree", "noSleep", "freePlace", "expandSlots", "gemFree", "smartNoPause"
                    };
                    foreach (var k in keys) ApplyToggle(k, false);

                    _customAccelSpeed = 1.5;
                    var lc = GetActiveLevelControl();
                    if (lc != null && lc.checkBox2X != null && GodotObject.IsInstanceValid(lc.checkBox2X) && lc.checkBox2X.ButtonPressed)
                    {
                        ApplyCustomAccelSpeed(lc);
                    }
                    else
                    {
                        Global.TimeScale = 1.0;
                    }

                    Interlocked.Increment(ref _skipGeneration);

                    string sunRestoredMsg = "";
                    var tdm = TowerDefenseManager.Instance;
                    if (_hasSunBackup && tdm != null && GodotObject.IsInstanceValid(tdm) && tdm.GetSun() >= 0)
                    {
                        ulong curBattleId = GetCurrentBattleId();
                        if (curBattleId == _sunBackupBattleId)
                        {
                            tdm.SetSun(_sunBeforeEdit);
                            sunRestoredMsg = "，阳光已还原为 " + _sunBeforeEdit;
                        }
                        _hasSunBackup = false;
                    }
                    return "已重置全部修改项" + sunRestoredMsg;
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
                if (_vaseXray && vaseCount > 0) ApplyVaseXray(true);
                if (_conveyorFast) ApplyConveyorFast(true);
                if (_slotFree) ApplySlotFree(true);
                if (_noSleep) WakeAllPlants();
                if (_freePlace) ApplyFreePlace(true);
                if (_expandSlots) ApplyExpandSlots(true);
                if (_gemFree) ApplyGemFree(true);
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
            AppendBool(sb, "smartNoPause", _smartNoPause, false);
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
