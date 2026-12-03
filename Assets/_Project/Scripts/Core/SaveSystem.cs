using System;
using System.IO;
using AIArena.Data;
using UnityEngine;

namespace AIArena.Core
{
    /// <summary>
    /// Atomic JSON persistence layer with flexible storage locations:
    /// Documents/AIArenaIdle (default, safe across rebuilds), Custom Directory (e.g. E:\AIArenaData),
    /// or Portable SaveData/ beside the built executable. Supports safe migration and rolling 10-backup caps.
    /// </summary>
    public static class SaveSystem
    {
        public const string FolderName = "AIArenaIdle";
        public const int MaxRollingBackups = 10;
        private const string PointerFileName = "storage_pointer.json";

        [Serializable]
        private sealed class StoragePointerData
        {
            public SaveStorageLocation Location = SaveStorageLocation.DocumentsFolder;
            public string CustomPath = string.Empty;
        }

        private static bool _pointerLoaded;
        private static SaveStorageLocation _activeLocation = SaveStorageLocation.DocumentsFolder;
        private static string _activeCustomPath = string.Empty;
        private static string _testDirectoryOverride;

        public static SaveStorageLocation ActiveLocation
        {
            get { EnsurePointerLoaded(); return _activeLocation; }
        }

        public static string ActiveCustomPath
        {
            get { EnsurePointerLoaded(); return _activeCustomPath; }
        }

        public static string DefaultDocumentsDirectory
        {
            get
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string dir = !string.IsNullOrEmpty(docs)
                    ? Path.Combine(docs, FolderName)
                    : Path.Combine(Application.persistentDataPath, FolderName);
                EnsureDir(dir);
                return dir;
            }
        }

        public static string PortableBesideAppDirectory
        {
            get
            {
                string parent = Directory.GetParent(Application.dataPath)?.FullName;
                string root = !string.IsNullOrEmpty(parent) ? parent : Application.persistentDataPath;
                return Path.Combine(root, "SaveData");
            }
        }

        public static string SaveDirectory
        {
            get
            {
                if (!string.IsNullOrEmpty(_testDirectoryOverride))
                {
                    EnsureDir(_testDirectoryOverride);
                    return _testDirectoryOverride;
                }

                EnsurePointerLoaded();
                string resolved = ResolveTargetDirectory(_activeLocation, _activeCustomPath);
                EnsureDir(resolved);
                return resolved;
            }
        }

        public static string BackupDirectory
        {
            get
            {
                string dir = Path.Combine(SaveDirectory, "Backups");
                EnsureDir(dir);
                return dir;
            }
        }

        public static void SetTestDirectoryOverride(string pathOrNull)
        {
            _testDirectoryOverride = pathOrNull;
            if (string.IsNullOrEmpty(pathOrNull))
            {
                _pointerLoaded = false;
                _activeLocation = SaveStorageLocation.DocumentsFolder;
                _activeCustomPath = string.Empty;
            }
        }

        public static string ResolveTargetDirectory(SaveStorageLocation location, string customPath)
        {
            switch (location)
            {
                case SaveStorageLocation.PortableBesideApp:
                    return PortableBesideAppDirectory;
                case SaveStorageLocation.CustomDirectory:
                    if (!string.IsNullOrWhiteSpace(customPath))
                    {
                        try { return Path.GetFullPath(customPath.Trim()); }
                        catch { return DefaultDocumentsDirectory; }
                    }
                    return DefaultDocumentsDirectory;
                default:
                    return DefaultDocumentsDirectory;
            }
        }

        /// <summary>
        /// Safely copies all active save & chronicle files to the newly chosen directory
        /// and updates the tiny storage pointer so future launches open directly from the new location.
        /// </summary>
        public static bool MigrateStorageLocation(SaveStorageLocation newLocation, string customPath, out string message)
        {
            if (newLocation == SaveStorageLocation.CustomDirectory && string.IsNullOrWhiteSpace(customPath))
            {
                message = "Hãy nhập đường dẫn thư mục trước (vd: E:\\AIArenaData).";
                return false;
            }

            string oldDir = SaveDirectory;
            string newDir = ResolveTargetDirectory(newLocation, customPath);

            try
            {
                EnsureDir(newDir);
                if (!string.Equals(Path.GetFullPath(oldDir), Path.GetFullPath(newDir), StringComparison.OrdinalIgnoreCase))
                {
                    CopyDataFiles(oldDir, newDir);
                }

                _activeLocation = newLocation;
                _activeCustomPath = newLocation == SaveStorageLocation.CustomDirectory ? newDir : string.Empty;
                _pointerLoaded = true;

                if (string.IsNullOrEmpty(_testDirectoryOverride))
                {
                    SavePointerFile(_activeLocation, _activeCustomPath);
                }

                message = $"Đã lưu tại: {newDir}";
                return true;
            }
            catch (Exception ex)
            {
                message = $"Không thể chuyển thư mục: {ex.Message}";
                return false;
            }
        }

        public static string GetFullPath(string fileName) => Path.Combine(SaveDirectory, fileName);
        public static bool Exists(string fileName) => File.Exists(GetFullPath(fileName));

        public static bool Save<T>(string fileName, T data)
        {
            try
            {
                string path = GetFullPath(fileName);
                string tempPath = path + ".tmp";
                string json = JsonUtility.ToJson(data, true);
                File.WriteAllText(tempPath, json, System.Text.Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tempPath, path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Failed to save {fileName}: {ex.Message}");
                return false;
            }
        }

        public static T LoadOrCreate<T>(string fileName) where T : new()
        {
            try
            {
                string path = GetFullPath(fileName);
                if (!File.Exists(path)) return new T();

                string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return new T();

                var loaded = JsonUtility.FromJson<T>(json);
                return loaded != null ? loaded : new T();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Failed to load {fileName}, using defaults: {ex.Message}");
                return new T();
            }
        }

        public static void Delete(string fileName)
        {
            try
            {
                string path = GetFullPath(fileName);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Failed to delete {fileName}: {ex.Message}");
            }
        }

        public static string CreateBackupSnapshot(string fileName, string tag)
        {
            try
            {
                string src = GetFullPath(fileName);
                if (!File.Exists(src)) return null;

                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string safeTag = string.IsNullOrEmpty(tag) ? "snapshot" : tag;
                string dst = Path.Combine(BackupDirectory, $"{safeTag}_{stamp}_{fileName}");
                File.Copy(src, dst, overwrite: true);
                PruneOldBackups(MaxRollingBackups);
                return dst;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Backup failed for {fileName}: {ex.Message}");
                return null;
            }
        }

        public static void OpenSaveFolder()
        {
            try
            {
                Application.OpenURL("file:///" + SaveDirectory.Replace("\\", "/"));
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Cannot open save folder: {ex.Message}");
            }
        }

        private static void EnsurePointerLoaded()
        {
            if (_pointerLoaded) return;
            _pointerLoaded = true;
            try
            {
                string ptrPath = Path.Combine(DefaultDocumentsDirectory, PointerFileName);
                if (!File.Exists(ptrPath)) return;
                string json = File.ReadAllText(ptrPath, System.Text.Encoding.UTF8);
                var ptr = JsonUtility.FromJson<StoragePointerData>(json);
                if (ptr != null)
                {
                    _activeLocation = ptr.Location;
                    _activeCustomPath = ptr.CustomPath ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Storage pointer read fallback: {ex.Message}");
            }
        }

        private static void SavePointerFile(SaveStorageLocation loc, string customPath)
        {
            string ptrPath = Path.Combine(DefaultDocumentsDirectory, PointerFileName);
            var ptr = new StoragePointerData { Location = loc, CustomPath = customPath ?? string.Empty };
            File.WriteAllText(ptrPath, JsonUtility.ToJson(ptr, true), System.Text.Encoding.UTF8);
        }

        private static void CopyDataFiles(string srcDir, string dstDir)
        {
            if (!Directory.Exists(srcDir)) return;
            EnsureDir(dstDir);

            foreach (string file in Directory.GetFiles(srcDir))
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, PointerFileName, StringComparison.OrdinalIgnoreCase)) continue;
                if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(file, Path.Combine(dstDir, name), overwrite: true);
                }
            }

            string srcBackup = Path.Combine(srcDir, "Backups");
            if (Directory.Exists(srcBackup))
            {
                string dstBackup = Path.Combine(dstDir, "Backups");
                EnsureDir(dstBackup);
                foreach (string file in Directory.GetFiles(srcBackup, "*.json"))
                {
                    File.Copy(file, Path.Combine(dstBackup, Path.GetFileName(file)), overwrite: true);
                }
            }
        }

        private static void PruneOldBackups(int maxCount)
        {
            try
            {
                var files = Directory.GetFiles(BackupDirectory, "*.json");
                if (files.Length <= maxCount) return;

                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                for (int i = maxCount; i < files.Length; i++)
                {
                    File.Delete(files[i]);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveSystem] Backup prune skipped: {ex.Message}");
            }
        }

        private static void EnsureDir(string dir)
        {
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }
}
