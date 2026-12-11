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
        public int RendererIndex;
        public string GameExePath;
        public bool HotkeysEnabled;

        public TrainerSettings()
        {
            TopMost = false;
            SmartNoPause = false;
            AccelSpeed = 1.5;
            RendererIndex = 3; // OpenGL by default
            GameExePath = "";
            HotkeysEnabled = true;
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
                cfg.RendererIndex = ClampInt(ReadInt(dict, "rendererIndex", cfg.RendererIndex), 0, 4);
                cfg.GameExePath = ReadString(dict, "gameExePath", cfg.GameExePath);
                cfg.HotkeysEnabled = ReadBool(dict, "hotkeysEnabled", cfg.HotkeysEnabled);
            }
            catch
            {
            }
            return cfg;
        }

        public static void Save(TrainerSettings cfg)
        {
            if (cfg == null) return;
            try
            {
                Directory.CreateDirectory(DataDir);
                var sb = new StringBuilder(256);
                sb.Append("{\n");
                sb.Append("  \"topMost\": ").Append(cfg.TopMost ? "true" : "false").Append(",\n");
                sb.Append("  \"smartNoPause\": ").Append(cfg.SmartNoPause ? "true" : "false").Append(",\n");
                sb.Append("  \"accelSpeed\": ").Append(ClampDouble(cfg.AccelSpeed, 1.0, 8.0).ToString("0.0", CultureInfo.InvariantCulture)).Append(",\n");
                sb.Append("  \"rendererIndex\": ").Append(ClampInt(cfg.RendererIndex, 0, 4).ToString(CultureInfo.InvariantCulture)).Append(",\n");
                sb.Append("  \"gameExePath\": \"").Append(EscapeJson(cfg.GameExePath ?? "")).Append("\",\n");
                sb.Append("  \"hotkeysEnabled\": ").Append(cfg.HotkeysEnabled ? "true" : "false").Append("\n");
                sb.Append("}\n");

                string tmp = SettingsPath + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(SettingsPath)) File.Delete(SettingsPath);
                File.Move(tmp, SettingsPath);
            }
            catch
            {
            }
        }

        private static string EscapeJson(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "");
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
