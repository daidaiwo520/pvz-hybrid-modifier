using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace PvzTrainerGui
{
    internal sealed class ModInstallState
    {
        public bool FileInstalled;
        public bool Enabled;
        public bool NeedsUpdate;
        public string ModsDir;
        public string PmodPath;
    }

    internal sealed class SaveBackupInfo
    {
        public string FolderPath;
        public string FolderName;
        public DateTime CreatedAt;
        public string ShortTime;
        public string FullTime;
    }

    internal static class ModInstaller
    {
        public const string ModId = "pvzhe.trainer.bridge";
        public const string PmodFileName = "pvzhe_trainer_bridge.pmod";
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static string _cachedEmbeddedHash;

        public static string AppDataRoot
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Godot\app_userdata\植物大战僵尸杂交版");
            }
        }

        public static string ModsDir
        {
            get { return Path.Combine(AppDataRoot, "Mods"); }
        }

        public static string SaveDir
        {
            get { return Path.Combine(AppDataRoot, "Csharp"); }
        }

        public static string PmodPath
        {
            get { return Path.Combine(ModsDir, PmodFileName); }
        }

        public static string EnabledStatePath
        {
            get { return Path.Combine(ModsDir, "enabled_mods.json"); }
        }

        public static ModInstallState GetState()
        {
            bool fileExists = File.Exists(PmodPath);
            List<string> enabledIds, preferred;
            ReadSelection(out enabledIds, out preferred);
            bool isEnabled = enabledIds.Exists(id => string.Equals(id, ModId, StringComparison.OrdinalIgnoreCase));
            bool needsUpdate = fileExists && IsInstalledPmodOutdated();

            return new ModInstallState
            {
                FileInstalled = fileExists,
                Enabled = isEnabled,
                NeedsUpdate = needsUpdate,
                ModsDir = ModsDir,
                PmodPath = PmodPath
            };
        }

        private static bool IsInstalledPmodOutdated()
        {
            try
            {
                string embeddedHash = GetEmbeddedPmodHash();
                if (string.IsNullOrEmpty(embeddedHash)) return false;
                if (!File.Exists(PmodPath)) return true;
                string installedHash = ComputeFileSha256(PmodPath);
                return !string.Equals(embeddedHash, installedHash, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                TrainerLog.Error("ModInstaller.IsInstalledPmodOutdated", ex);
                return false;
            }
        }

        private static string GetEmbeddedPmodHash()
        {
            if (_cachedEmbeddedHash != null) return _cachedEmbeddedHash;
            byte[] bytes = LoadEmbeddedPmod();
            if (bytes == null || bytes.Length == 0)
            {
                _cachedEmbeddedHash = "";
                return "";
            }
            using (var sha = SHA256.Create())
            {
                _cachedEmbeddedHash = BytesToHex(sha.ComputeHash(bytes));
                return _cachedEmbeddedHash;
            }
        }

        private static string ComputeFileSha256(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var sha = SHA256.Create())
            {
                return BytesToHex(sha.ComputeHash(fs));
            }
        }

        private static string BytesToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static string InstallAndEnable()
        {
            Directory.CreateDirectory(ModsDir);

            byte[] pmodBytes = LoadEmbeddedPmod();
            if (pmodBytes == null || pmodBytes.Length == 0)
            {
                throw new FileNotFoundException("未找到内置的桥接模组数据包。");
            }

            string tmp = PmodPath + ".tmp";
            File.WriteAllBytes(tmp, pmodBytes);
            TrainerLog.SafeReplaceFile(tmp, PmodPath);

            SetEnabled(true);
            return "桥接模组已安装并启用，启动或重启游戏后自动生效";
        }

        public static string SetEnabled(bool enable)
        {
            Directory.CreateDirectory(ModsDir);
            List<string> enabledIds, preferred;
            ReadSelection(out enabledIds, out preferred);

            if (enable)
            {
                if (!enabledIds.Exists(id => string.Equals(id, ModId, StringComparison.OrdinalIgnoreCase)))
                {
                    enabledIds.Add(ModId);
                }
                if (!preferred.Exists(id => string.Equals(id, ModId, StringComparison.OrdinalIgnoreCase)))
                {
                    preferred.Add(ModId);
                }
            }
            else
            {
                enabledIds.RemoveAll(id => string.Equals(id, ModId, StringComparison.OrdinalIgnoreCase));
                preferred.RemoveAll(id => string.Equals(id, ModId, StringComparison.OrdinalIgnoreCase));
            }

            WriteSelection(enabledIds, preferred);
            return enable ? "已在 enabled_mods.json 中启用桥接模组" : "已禁用桥接模组（重启游戏后生效）";
        }

        public static string Uninstall()
        {
            SetEnabled(false);
            if (File.Exists(PmodPath))
            {
                File.Delete(PmodPath);
            }
            return "已彻底卸载桥接模组，游戏本体保持原样";
        }

        private static byte[] LoadEmbeddedPmod()
        {
            var asm = Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream(PmodFileName))
            {
                if (stream != null)
                {
                    using (var ms = new MemoryStream())
                    {
                        stream.CopyTo(ms);
                        return ms.ToArray();
                    }
                }
            }

            // Fallback: sibling file beside exe
            string sibling = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, PmodFileName);
            if (File.Exists(sibling))
            {
                return File.ReadAllBytes(sibling);
            }
            return null;
        }

        private static void ReadSelection(out List<string> enabledIds, out List<string> preferredOrder)
        {
            enabledIds = new List<string>();
            preferredOrder = new List<string>();
            if (!File.Exists(EnabledStatePath)) return;

            try
            {
                string raw = File.ReadAllText(EnabledStatePath, Encoding.UTF8);
                object parsed = Json.DeserializeObject(raw);

                var arr = parsed as object[];
                if (arr != null)
                {
                    foreach (object item in arr)
                    {
                        string s = item != null ? item.ToString().Trim() : "";
                        if (!string.IsNullOrEmpty(s))
                        {
                            enabledIds.Add(s);
                            preferredOrder.Add(s);
                        }
                    }
                    return;
                }

                var dict = parsed as Dictionary<string, object>;
                if (dict != null)
                {
                    ReadStringList(dict, "enabledIds", enabledIds);
                    ReadStringList(dict, "preferredOrder", preferredOrder);
                }
            }
            catch (Exception ex)
            {
                TrainerLog.Error("ModInstaller.ReadSelection", ex);
            }
        }

        private static void ReadStringList(Dictionary<string, object> dict, string key, List<string> target)
        {
            object val;
            if (!dict.TryGetValue(key, out val)) return;
            var arr = val as object[];
            if (arr == null) return;
            foreach (object item in arr)
            {
                string s = item != null ? item.ToString().Trim() : "";
                if (!string.IsNullOrEmpty(s)) target.Add(s);
            }
        }

        private static void WriteSelection(List<string> enabledIds, List<string> preferredOrder)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"schemaVersion\": 2,\n");
            sb.Append("  \"enabledIds\": ").Append(FormatStringArray(enabledIds)).Append(",\n");
            sb.Append("  \"preferredOrder\": ").Append(FormatStringArray(preferredOrder)).Append("\n");
            sb.Append("}\n");

            string tmp = EnabledStatePath + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            TrainerLog.SafeReplaceFile(tmp, EnabledStatePath);
        }

        private static string FormatStringArray(List<string> list)
        {
            if (list.Count == 0) return "[]";
            var sb = new StringBuilder();
            sb.Append('[');
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append('"').Append(TrainerLog.EscapeJsonString(list[i])).Append('"');
            }
            sb.Append(']');
            return sb.ToString();
        }

        public static bool IsGameRunning(string configuredExePath)
        {
            string expectedName = "";
            if (!string.IsNullOrWhiteSpace(configuredExePath))
            {
                try { expectedName = Path.GetFileNameWithoutExtension(configuredExePath); } catch { }
            }

            try
            {
                int selfPid = Process.GetCurrentProcess().Id;
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        if (p.Id == selfPid) continue;
                        string name = p.ProcessName ?? "";
                        if (name.IndexOf("修改器", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (name.IndexOf("PVZHE_Trainer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if ((!string.IsNullOrEmpty(expectedName) && string.Equals(name, expectedName, StringComparison.OrdinalIgnoreCase))
                            || name.IndexOf("植物大战僵尸杂交版", StringComparison.OrdinalIgnoreCase) >= 0
                            || name.IndexOf("PVZHE", StringComparison.OrdinalIgnoreCase) >= 0
                            || name.IndexOf("植物大战僵尸", StringComparison.OrdinalIgnoreCase) >= 0
                            || name.IndexOf("PlantsVsZombies", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                TrainerLog.Error("ModInstaller.IsGameRunning", ex);
            }
            return false;
        }

        public static string DetectGameExe()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrEmpty(baseDir) || !Directory.Exists(baseDir)) return "";

            string[] keywords = { "植物大战僵尸杂交版", "PVZHE", "植物大战僵尸", "PlantsVsZombies" };
            string bestExe = "";
            int bestRank = int.MaxValue;
            DateTime bestTime = DateTime.MinValue;

            try
            {
                foreach (string exe in Directory.GetFiles(baseDir, "*.exe"))
                {
                    string name = Path.GetFileName(exe);
                    if (name.IndexOf("修改器", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (name.IndexOf("PVZHE_Trainer", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (name.IndexOf("unins", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    int rank = int.MaxValue;
                    for (int k = 0; k < keywords.Length; k++)
                    {
                        if (name.IndexOf(keywords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            rank = k;
                            break;
                        }
                    }
                    if (rank == int.MaxValue) continue;

                    DateTime mtime = DateTime.MinValue;
                    try { mtime = File.GetLastWriteTimeUtc(exe); } catch { }

                    if (rank < bestRank
                        || (rank == bestRank && mtime > bestTime)
                        || (rank == bestRank && mtime == bestTime && string.Compare(name, Path.GetFileName(bestExe), StringComparison.OrdinalIgnoreCase) > 0))
                    {
                        bestRank = rank;
                        bestTime = mtime;
                        bestExe = exe;
                    }
                }
            }
            catch (Exception ex)
            {
                TrainerLog.Error("ModInstaller.DetectGameExe", ex);
            }
            return bestExe;
        }

        public static string DetectLastGameRenderingDriver()
        {
            try
            {
                string logPath = Path.Combine(AppDataRoot, "logs", "godot.log");
                if (!File.Exists(logPath)) return "";
                using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    for (int i = 0; i < 12; i++)
                    {
                        string line = sr.ReadLine();
                        if (line == null) break;
                        string norm = TrainerSettings.NormalizeRendererDriver(line);
                        if (!string.IsNullOrEmpty(norm)) return norm;
                    }
                }
            }
            catch { }
            return "";
        }

        public static void LaunchGame(string exePath, string renderingDriver)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                throw new FileNotFoundException("找不到游戏可执行文件：" + exePath);
            }

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath),
                UseShellExecute = true
            };
            if (!string.IsNullOrWhiteSpace(renderingDriver))
            {
                psi.Arguments = "--rendering-driver " + renderingDriver;
            }
            Process.Start(psi);
        }

        public static void OpenFolder(string path)
        {
            if (!Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = "\"" + path + "\"",
                UseShellExecute = true
            });
        }

        public static string SaveBackupsDir
        {
            get { return Path.Combine(TrainerSettings.DataDir, "SaveBackups"); }
        }

        public static SaveBackupInfo GetLatestSaveBackup()
        {
            if (!Directory.Exists(SaveBackupsDir)) return null;
            string[] dirs;
            try { dirs = Directory.GetDirectories(SaveBackupsDir, "backup_*"); }
            catch { return null; }
            if (dirs == null || dirs.Length == 0) return null;

            SaveBackupInfo best = null;
            for (int i = 0; i < dirs.Length; i++)
            {
                string dir = dirs[i];
                string name = Path.GetFileName(dir);
                DateTime dt;
                if (!TryParseBackupTimestamp(name, out dt))
                {
                    try { dt = Directory.GetLastWriteTime(dir); }
                    catch { dt = DateTime.MinValue; }
                }
                if (best == null || dt > best.CreatedAt || (dt == best.CreatedAt && string.CompareOrdinal(name, best.FolderName) > 0))
                {
                    best = new SaveBackupInfo
                    {
                        FolderPath = dir,
                        FolderName = name,
                        CreatedAt = dt,
                        ShortTime = dt.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture),
                        FullTime = dt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                    };
                }
            }
            return best;
        }

        private static bool IsExcludedSaveSubdir(string dirName)
        {
            if (string.IsNullOrEmpty(dirName)) return false;
            return string.Equals(dirName, "CharacterBinaryCache", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dirName, "OnlineLevel", StringComparison.OrdinalIgnoreCase)
                || string.Equals(dirName, "DailyLevel", StringComparison.OrdinalIgnoreCase)
                || dirName.IndexOf("Cache", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string CreateSaveBackup()
        {
            bool hasCsharp = Directory.Exists(SaveDir);
            string saveRes = Path.Combine(AppDataRoot, "save.res");
            string configRes = Path.Combine(AppDataRoot, "config.res");
            bool hasSaveRes = File.Exists(saveRes);
            bool hasConfigRes = File.Exists(configRes);

            if (!hasCsharp && !hasSaveRes && !hasConfigRes)
            {
                throw new DirectoryNotFoundException("未找到游戏存档文件，请先运行一次游戏");
            }

            Directory.CreateDirectory(SaveBackupsDir);
            DateTime now = DateTime.Now;
            string baseName = "backup_" + now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string targetDir = Path.Combine(SaveBackupsDir, baseName);
            int seq = 1;
            while (Directory.Exists(targetDir))
            {
                targetDir = Path.Combine(SaveBackupsDir, baseName + "_" + seq.ToString(CultureInfo.InvariantCulture));
                seq++;
            }
            Directory.CreateDirectory(targetDir);

            try
            {
                int copied = 0;
                if (hasCsharp)
                {
                    copied += CopySaveDirFiltered(SaveDir, Path.Combine(targetDir, "Csharp"), true);
                }
                if (hasSaveRes)
                {
                    File.Copy(saveRes, Path.Combine(targetDir, "save.res"), true);
                    copied++;
                }
                if (hasConfigRes)
                {
                    File.Copy(configRes, Path.Combine(targetDir, "config.res"), true);
                    copied++;
                }

                if (copied == 0)
                {
                    throw new FileNotFoundException("未找到可备份的存档文件");
                }

                return "已备份存档（共 " + copied + " 个文件）· " + now.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            }
            catch
            {
                try { if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true); } catch { }
                throw;
            }
        }

        public static string RestoreLatestSaveBackup(string configuredExePath = "")
        {
            var latest = GetLatestSaveBackup();
            if (latest == null)
            {
                throw new FileNotFoundException("尚无存档备份，请先点击「一键备份存档」");
            }

            if (IsGameRunning(configuredExePath))
            {
                throw new InvalidOperationException("检测到游戏正在运行，请先关闭游戏后再恢复存档以防损坏");
            }

            Directory.CreateDirectory(AppDataRoot);
            string rollbackDir = Path.Combine(SaveBackupsDir, "_rollback_" + DateTime.Now.ToString("yyyyMMdd_HHmmssfff", CultureInfo.InvariantCulture));
            bool hasRollback = false;

            try
            {
                // Stage rollback copy of current save before mutating anything
                Directory.CreateDirectory(rollbackDir);
                if (Directory.Exists(SaveDir))
                {
                    CopySaveDirFiltered(SaveDir, Path.Combine(rollbackDir, "Csharp"), true);
                }
                string curSaveRes = Path.Combine(AppDataRoot, "save.res");
                if (File.Exists(curSaveRes)) File.Copy(curSaveRes, Path.Combine(rollbackDir, "save.res"), true);
                string curConfigRes = Path.Combine(AppDataRoot, "config.res");
                if (File.Exists(curConfigRes)) File.Copy(curConfigRes, Path.Combine(rollbackDir, "config.res"), true);
                hasRollback = true;

                string srcCsharp = Path.Combine(latest.FolderPath, "Csharp");
                if (Directory.Exists(srcCsharp))
                {
                    if (Directory.Exists(SaveDir))
                    {
                        CleanSaveDirFiltered(SaveDir);
                    }
                    CopySaveDirFiltered(srcCsharp, SaveDir, false);
                }

                string srcSaveRes = Path.Combine(latest.FolderPath, "save.res");
                if (File.Exists(srcSaveRes))
                {
                    File.Copy(srcSaveRes, curSaveRes, true);
                }
                string srcConfigRes = Path.Combine(latest.FolderPath, "config.res");
                if (File.Exists(srcConfigRes))
                {
                    File.Copy(srcConfigRes, curConfigRes, true);
                }

                try { Directory.Delete(rollbackDir, true); } catch { }
                return "已恢复至 " + latest.FullTime + " 的存档备份，重启游戏后生效";
            }
            catch (Exception ex)
            {
                TrainerLog.Error("ModInstaller.RestoreLatestSaveBackup", ex);
                if (hasRollback && Directory.Exists(rollbackDir))
                {
                    try
                    {
                        string rbCsharp = Path.Combine(rollbackDir, "Csharp");
                        if (Directory.Exists(rbCsharp))
                        {
                            if (Directory.Exists(SaveDir)) CleanSaveDirFiltered(SaveDir);
                            CopySaveDirFiltered(rbCsharp, SaveDir, false);
                        }
                        string rbSave = Path.Combine(rollbackDir, "save.res");
                        if (File.Exists(rbSave)) File.Copy(rbSave, Path.Combine(AppDataRoot, "save.res"), true);
                        string rbConfig = Path.Combine(rollbackDir, "config.res");
                        if (File.Exists(rbConfig)) File.Copy(rbConfig, Path.Combine(AppDataRoot, "config.res"), true);
                        Directory.Delete(rollbackDir, true);
                    }
                    catch (Exception rbEx)
                    {
                        TrainerLog.Error("ModInstaller.RestoreRollback", rbEx);
                    }
                }
                throw;
            }
        }

        private static bool TryParseBackupTimestamp(string folderName, out DateTime dt)
        {
            dt = DateTime.MinValue;
            if (string.IsNullOrEmpty(folderName) || !folderName.StartsWith("backup_", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string rest = folderName.Substring(7);
            if (rest.Length >= 15) rest = rest.Substring(0, 15);
            return DateTime.TryParseExact(rest, "yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt);
        }

        private static int CopySaveDirFiltered(string srcDir, string dstDir, bool filterTopLevel)
        {
            Directory.CreateDirectory(dstDir);
            int count = 0;
            foreach (string file in Directory.GetFiles(srcDir))
            {
                string destFile = Path.Combine(dstDir, Path.GetFileName(file));
                File.Copy(file, destFile, true);
                count++;
            }
            foreach (string sub in Directory.GetDirectories(srcDir))
            {
                string subName = Path.GetFileName(sub);
                if (filterTopLevel && IsExcludedSaveSubdir(subName)) continue;
                count += CopySaveDirFiltered(sub, Path.Combine(dstDir, subName), false);
            }
            return count;
        }

        private static void CleanSaveDirFiltered(string dir)
        {
            foreach (string file in Directory.GetFiles(dir))
            {
                File.Delete(file);
            }
            foreach (string sub in Directory.GetDirectories(dir))
            {
                string subName = Path.GetFileName(sub);
                if (IsExcludedSaveSubdir(subName)) continue;
                Directory.Delete(sub, true);
            }
        }
    }
}
