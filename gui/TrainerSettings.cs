using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace PvzTrainerGui
{
    internal sealed class TrainerSettings
    {
        public bool TopMost;
        public bool SmartNoPause;
        public double AccelSpeed;
        public string RendererDriver;
        public int RendererIndex;
        public string GameExePath;
        public bool HotkeysEnabled;

        public const string DefaultRendererDriver = "vulkan";

        public TrainerSettings()
        {
            TopMost = false;
            SmartNoPause = false;
            AccelSpeed = 1.5;
            RendererDriver = DefaultRendererDriver; // Game native default (Godot 4.7 Forward+ on Windows = Vulkan)
            RendererIndex = 0;
            GameExePath = "";
            HotkeysEnabled = true;
        }

        public static string NormalizeRendererDriver(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim().ToLowerInvariant();
            if (s.Contains("vulkan")) return "vulkan";
            if (s.Contains("d3d12") || s.Contains("dx12") || s.Contains("direct3d")) return "d3d12";
            if (s.Contains("angle")) return "opengl3_angle";
            if (s.Contains("opengl") || s.Contains("gl_comp")) return "opengl3";
            return "";
        }

        public static int DriverToIndex(string driver)
        {
            switch (NormalizeRendererDriver(driver))
            {
                case "d3d12": return 1;
                case "opengl3": return 2;
                case "opengl3_angle": return 3;
                default: return 0; // vulkan
            }
        }

        public static string IndexToDriver(int index)
        {
            switch (index)
            {
                case 1: return "d3d12";
                case 2: return "opengl3";
                case 3: return "opengl3_angle";
                default: return "vulkan";
            }
        }

        public static string DriverToDisplayName(string driver)
        {
            switch (NormalizeRendererDriver(driver))
            {
                case "vulkan": return "Vulkan";
                case "d3d12": return "DX12";
                case "opengl3": return "OpenGL";
                case "opengl3_angle": return "Angle";
                default: return "";
            }
        }

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static string DataDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "PVZHE_Trainer");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataDir, "settings.json"); }
        }

        public static TrainerSettings Load()
        {
            var cfg = new TrainerSettings();
            if (!File.Exists(SettingsPath)) return cfg;

            try
            {
                string raw = File.ReadAllText(SettingsPath, Encoding.UTF8);
                var dict = Json.DeserializeObject(raw) as Dictionary<string, object>;
                if (dict == null) return cfg;

                cfg.TopMost = ReadBool(dict, "topMost", cfg.TopMost);
                cfg.SmartNoPause = ReadBool(dict, "smartNoPause", cfg.SmartNoPause);
                cfg.AccelSpeed = ClampDouble(ReadDouble(dict, "accelSpeed", cfg.AccelSpeed), 1.0, 8.0);
                string savedDriver = NormalizeRendererDriver(ReadString(dict, "rendererDriver", ""));
                if (!string.IsNullOrEmpty(savedDriver))
                {
                    cfg.RendererDriver = savedDriver;
                    cfg.RendererIndex = DriverToIndex(savedDriver);
                }
                else if (dict.ContainsKey("rendererIndex"))
                {
                    // Migrate legacy 5-item index: 0=默认, 1=Vulkan, 2=DX12, 3=OpenGL, 4=Angle
                    int legacy = ClampInt(ReadInt(dict, "rendererIndex", 0), 0, 4);
                    switch (legacy)
                    {
                        case 2: cfg.RendererDriver = "d3d12"; break;
                        case 3: cfg.RendererDriver = "opengl3"; break;
                        case 4: cfg.RendererDriver = "opengl3_angle"; break;
                        default: cfg.RendererDriver = DefaultRendererDriver; break;
                    }
                    cfg.RendererIndex = DriverToIndex(cfg.RendererDriver);
                }
                cfg.GameExePath = ReadString(dict, "gameExePath", cfg.GameExePath);
                cfg.HotkeysEnabled = ReadBool(dict, "hotkeysEnabled", cfg.HotkeysEnabled);
            }
            catch (Exception ex)
            {
                TrainerLog.Error("TrainerSettings.Load", ex);
            }
            return cfg;
        }

        public static void Save(TrainerSettings cfg)
        {
            if (cfg == null) return;
            try
            {
                Directory.CreateDirectory(DataDir);
                string driver = NormalizeRendererDriver(cfg.RendererDriver);
                if (string.IsNullOrEmpty(driver)) driver = IndexToDriver(cfg.RendererIndex);
                int idx = DriverToIndex(driver);

                var sb = new StringBuilder(256);
                sb.Append("{\n");
                sb.Append("  \"topMost\": ").Append(cfg.TopMost ? "true" : "false").Append(",\n");
                sb.Append("  \"smartNoPause\": ").Append(cfg.SmartNoPause ? "true" : "false").Append(",\n");
                sb.Append("  \"accelSpeed\": ").Append(ClampDouble(cfg.AccelSpeed, 1.0, 8.0).ToString("0.0", CultureInfo.InvariantCulture)).Append(",\n");
                sb.Append("  \"rendererDriver\": \"").Append(TrainerLog.EscapeJsonString(driver)).Append("\",\n");
                sb.Append("  \"rendererIndex\": ").Append(idx.ToString(CultureInfo.InvariantCulture)).Append(",\n");
                sb.Append("  \"gameExePath\": \"").Append(TrainerLog.EscapeJsonString(cfg.GameExePath ?? "")).Append("\",\n");
                sb.Append("  \"hotkeysEnabled\": ").Append(cfg.HotkeysEnabled ? "true" : "false").Append("\n");
                sb.Append("}\n");

                string tmp = SettingsPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                TrainerLog.SafeReplaceFile(tmp, SettingsPath);
            }
            catch (Exception ex)
            {
                TrainerLog.Error("TrainerSettings.Save", ex);
            }
        }

        private static bool ReadBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            bool parsed;
            return bool.TryParse(v.ToString(), out parsed) ? parsed : fallback;
        }

        private static int ReadInt(Dictionary<string, object> dict, string key, int fallback)
        {
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static double ReadDouble(Dictionary<string, object> dict, string key, double fallback)
        {
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return fallback;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        private static string ReadString(Dictionary<string, object> dict, string key, string fallback)
        {
            object v;
            if (!dict.TryGetValue(key, out v) || v == null) return fallback;
            return v.ToString();
        }

        private static int ClampInt(int val, int min, int max)
        {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private static double ClampDouble(double val, double min, double max)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return min;
            if (val < min) return min;
            if (val > max) return max;
            return Math.Round(val * 10.0) / 10.0;
        }
    }
}
