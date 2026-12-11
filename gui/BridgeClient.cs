using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Web.Script.Serialization;

namespace PvzTrainerGui
{
    internal sealed class GameStatus
    {
        public bool Connected;
        public string Message = "";
        public string Version = "";
        public string BridgeVersion = "";
        public bool InBattle;
        public string SceneKey = "";
        public string LevelTitle = "";
        public string LevelSource = "";
        public string ProcessType = "";
        public List<string> Traits = new List<string>();
        public List<string> TraitLabels = new List<string>();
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
        public Dictionary<string, bool> Toggles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    }

    internal static class BridgeClient
    {
        public const string PipeName = "PVZHE_Trainer_Bridge_v1";
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly int SelfPid = System.Diagnostics.Process.GetCurrentProcess().Id;

        public static GameStatus QueryStatus()
        {
            return SendCommand("{\"cmd\":\"status\",\"pid\":" + SelfPid.ToString(CultureInfo.InvariantCulture) + "}");
        }

        public static GameStatus SetToggle(string key, bool value)
        {
            string payload = "{\"cmd\":\"toggle\",\"key\":\"" + Escape(key) + "\",\"value\":" + (value ? "true" : "false") + ",\"pid\":" + SelfPid.ToString(CultureInfo.InvariantCulture) + "}";
            return SendCommand(payload);
        }

        public static GameStatus SetSun(long value)
        {
            return SendCommand("{\"cmd\":\"set_sun\",\"value\":" + value.ToString(CultureInfo.InvariantCulture) + "}");
        }

        public static GameStatus SetCoin(long value)
        {
            return SendCommand("{\"cmd\":\"set_coin\",\"value\":" + value.ToString(CultureInfo.InvariantCulture) + "}");
        }

        public static GameStatus SetCrystal(int value)
        {
            return SendCommand("{\"cmd\":\"set_crystal\",\"value\":" + value.ToString(CultureInfo.InvariantCulture) + "}");
        }

        public static GameStatus SetAccelSpeed(double value)
        {
            return SendCommand("{\"cmd\":\"set_accel_speed\",\"value\":" + value.ToString("F2", CultureInfo.InvariantCulture) + "}");
        }

        public static GameStatus RunAction(string name, int value = 0)
        {
            return SendCommand("{\"cmd\":\"action\",\"name\":\"" + Escape(name) + "\",\"value\":" + value.ToString(CultureInfo.InvariantCulture) + "}");
        }

        private static GameStatus SendCommand(string jsonLine)
        {
            try
            {
                using (var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
                {
                    pipe.Connect(180);
                    byte[] req = Encoding.UTF8.GetBytes(jsonLine + "\n");
                    pipe.Write(req, 0, req.Length);
                    pipe.Flush();

                    using (var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true))
                    {
                        string resp = reader.ReadLine();
                        if (string.IsNullOrWhiteSpace(resp))
                        {
                            return new GameStatus { Connected = false };
                        }
                        return ParseStatus(resp);
                    }
                }
            }
            catch
            {
                return new GameStatus { Connected = false };
            }
        }

        private static GameStatus ParseStatus(string json)
        {
            var st = new GameStatus();
            var dict = Json.DeserializeObject(json) as Dictionary<string, object>;
            if (dict == null || !GetBool(dict, "ok"))
            {
                st.Connected = false;
                st.Message = dict != null ? GetString(dict, "error") : "解析响应失败";
                return st;
            }

            st.Connected = true;
            st.Message = GetString(dict, "message");
            st.Version = GetString(dict, "version");
            st.BridgeVersion = GetString(dict, "bridgeVersion");
            st.InBattle = GetBool(dict, "inBattle");
            st.SceneKey = GetString(dict, "sceneKey");
            st.LevelTitle = GetString(dict, "levelTitle");
            st.LevelSource = GetString(dict, "levelSource");
            st.ProcessType = GetString(dict, "processType");
            st.Traits = GetStringList(dict, "traits");
            st.TraitLabels = GetStringList(dict, "traitLabels");
            st.Fps = (int)GetLong(dict, "fps", 0);
            st.Sun = GetLong(dict, "sun", -1);
            st.Coin = GetLong(dict, "coin", -1);
            st.Crystal = (int)GetLong(dict, "crystal", -1);
            st.CurrentWave = (int)GetLong(dict, "currentWave", 0);
            st.TotalWaves = (int)GetLong(dict, "totalWaves", 0);
            st.IsSurvival = GetBool(dict, "isSurvival");
            st.SurvivalRound = (int)GetLong(dict, "survivalRound", 0);
            st.WaveHp = GetLong(dict, "waveHp", 0);
            st.WaveHpTotal = GetLong(dict, "waveHpTotal", 0);
            st.Plants = (int)GetLong(dict, "plants", 0);
            st.Zombies = (int)GetLong(dict, "zombies", 0);
            st.TimeScale = GetDouble(dict, "timeScale", 1.0);
            st.AccelSpeed = GetDouble(dict, "accelSpeed", 1.5);
            st.InGameAccelOn = GetBool(dict, "inGameAccelOn");

            object togglesObj;
            if (dict.TryGetValue("toggles", out togglesObj))
            {
                var td = togglesObj as Dictionary<string, object>;
                if (td != null)
                {
                    foreach (var kv in td)
                    {
                        if (kv.Value is bool) st.Toggles[kv.Key] = (bool)kv.Value;
                    }
                }
            }
            return st;
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            object v;
            return (d.TryGetValue(key, out v) && v != null) ? v.ToString() : "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v) && v is bool) return (bool)v;
            return false;
        }

        private static long GetLong(Dictionary<string, object> d, string key, long def)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch { return def; }
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double def)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return def; }
        }

        private static List<string> GetStringList(Dictionary<string, object> d, string key)
        {
            var res = new List<string>();
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return res;
            var arr = v as object[];
            if (arr != null)
            {
                for (int i = 0; i < arr.Length; i++)
                {
                    if (arr[i] != null) res.Add(arr[i].ToString());
                }
                return res;
            }
            var list = v as System.Collections.ArrayList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null) res.Add(list[i].ToString());
                }
            }
            return res;
        }

        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
