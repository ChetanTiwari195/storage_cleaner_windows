using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public sealed class LocalHistoryStore
    {
        private readonly string _dataDirectory;
        private readonly string _historyFilePath;
        private readonly string _scanHistoryFilePath;
        private readonly string _settingsFilePath;

        public LocalHistoryStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StorageCleaner"))
        {
        }

        public LocalHistoryStore(string dataDirectory)
        {
            _dataDirectory = dataDirectory;
            _historyFilePath = Path.Combine(_dataDirectory, "cleanup-history.json");
            _scanHistoryFilePath = Path.Combine(_dataDirectory, "scan-history.json");
            _settingsFilePath = Path.Combine(_dataDirectory, "settings.json");
        }

        public List<CleanupHistoryEntry> LoadHistory()
        {
            try
            {
                if (!File.Exists(_historyFilePath))
                {
                    return new List<CleanupHistoryEntry>();
                }
                string json = File.ReadAllText(_historyFilePath);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                List<CleanupHistoryEntry> entries = serializer.Deserialize<List<CleanupHistoryEntry>>(json);
                return entries ?? new List<CleanupHistoryEntry>();
            }
            catch
            {
                return new List<CleanupHistoryEntry>();
            }
        }

        public void AppendHistory(CleanupHistoryEntry entry)
        {
            if (entry == null) return;
            EnsureDirectory();
            List<CleanupHistoryEntry> history = LoadHistory();
            history.Insert(0, entry);
            if (history.Count > 200)
            {
                history.RemoveRange(200, history.Count - 200);
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(_historyFilePath, serializer.Serialize(history));
        }

        public List<ScanHistoryEntry> LoadScanHistory()
        {
            try
            {
                if (!File.Exists(_scanHistoryFilePath))
                {
                    return new List<ScanHistoryEntry>();
                }
                string json = File.ReadAllText(_scanHistoryFilePath);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                List<ScanHistoryEntry> entries = serializer.Deserialize<List<ScanHistoryEntry>>(json);
                return entries ?? new List<ScanHistoryEntry>();
            }
            catch
            {
                return new List<ScanHistoryEntry>();
            }
        }

        public void AppendScanHistory(ScanHistoryEntry entry)
        {
            if (entry == null) return;
            EnsureDirectory();
            List<ScanHistoryEntry> history = LoadScanHistory();
            history.Insert(0, entry);
            if (history.Count > 200)
            {
                history.RemoveRange(200, history.Count - 200);
            }
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(_scanHistoryFilePath, serializer.Serialize(history));
        }

        public AppSettings LoadSettings()
        {
            try
            {
                if (!File.Exists(_settingsFilePath))
                {
                    return new AppSettings();
                }
                string json = File.ReadAllText(_settingsFilePath);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                AppSettings settings = serializer.Deserialize<AppSettings>(json);
                return settings ?? new AppSettings();
            }
            catch
            {
                return new AppSettings();
            }
        }

        public void SaveSettings(AppSettings settings)
        {
            if (settings == null) return;
            EnsureDirectory();
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            File.WriteAllText(_settingsFilePath, serializer.Serialize(settings));
        }

        private void EnsureDirectory()
        {
            if (!Directory.Exists(_dataDirectory))
            {
                Directory.CreateDirectory(_dataDirectory);
            }
        }
    }
}
