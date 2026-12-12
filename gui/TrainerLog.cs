using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace PvzTrainerGui
{
    internal static class TrainerLog
    {
        private static readonly object SyncLock = new object();
        private const long MaxLogBytes = 256 * 1024;

        public static string LogPath
        {
            get { return Path.Combine(TrainerSettings.DataDir, "trainer.log"); }
        }

        public static void Info(string area, string message)
        {
            Write("INFO", area, message);
        }

        public static void Warn(string area, string message)
        {
            Write("WARN", area, message);
        }

        public static void Error(string area, Exception ex)
        {
            if (ex == null) return;
            Write("ERROR", area, ex.GetType().Name + ": " + ex.Message);
        }

        public static void Error(string area, string message)
        {
            Write("ERROR", area, message);
        }

        private static void Write(string level, string area, string message)
        {
            try
            {
                lock (SyncLock)
                {
                    Directory.CreateDirectory(TrainerSettings.DataDir);
                    string path = LogPath;
                    if (File.Exists(path))
                    {
                        var fi = new FileInfo(path);
                        if (fi.Length > MaxLogBytes)
                        {
                            string oldPath = path + ".old";
                            if (File.Exists(oldPath)) File.Delete(oldPath);
                            File.Move(path, oldPath);
                        }
                    }

                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)
                        + " [" + level + "] [" + (area ?? "App") + "] " + (message ?? "") + Environment.NewLine;
                    File.AppendAllText(path, line, new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }

        public static void SafeReplaceFile(string tempPath, string destPath)
        {
            if (File.Exists(destPath))
            {
                string backupPath = destPath + ".bak";
                try
                {
                    if (File.Exists(backupPath)) File.Delete(backupPath);
                    File.Replace(tempPath, destPath, backupPath, true);
                    try { if (File.Exists(backupPath)) File.Delete(backupPath); } catch { }
                    return;
                }
                catch
                {
                    // Fallback when File.Replace is unavailable (e.g. cross-volume or AV lock)
                    File.Copy(tempPath, destPath, true);
                    try { File.Delete(tempPath); } catch { }
                    return;
                }
            }
            File.Move(tempPath, destPath);
        }

        public static string EscapeJsonString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length + 8);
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
            return sb.ToString();
        }
    }
}
