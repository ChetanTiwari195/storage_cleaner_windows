using System;
using System.IO;
using System.Web.Script.Serialization;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public static class RulesConfigLoader
    {
        public static ClassificationRulesConfig LoadOrDefault(string filePath)
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                try
                {
                    string json = File.ReadAllText(filePath);
                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    ClassificationRulesConfig loaded = serializer.Deserialize<ClassificationRulesConfig>(json);
                    if (loaded != null)
                    {
                        EnsureNonNullLists(loaded);
                        return loaded;
                    }
                }
                catch
                {
                    // Fall back to embedded safe defaults if local rules file is malformed.
                }
            }

            return CreateDefault();
        }

        public static string GetDefaultRulesFilePath()
        {
            string userRules = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StorageCleaner",
                "rules.json");
            if (File.Exists(userRules)) return userRules;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configPath = Path.Combine(baseDir, "Config", "rules.json");
            if (File.Exists(configPath)) return configPath;
            return Path.Combine(baseDir, "rules.json");
        }

        public static string GetUserRulesFilePath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StorageCleaner",
                "rules.json");
        }

        public static string Save(ClassificationRulesConfig config, string preferredPath)
        {
            if (config == null) throw new ArgumentNullException("config");
            EnsureNonNullLists(config);

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            string rawJson = serializer.Serialize(config);
            string pretty = FormatJsonPretty(rawJson);

            string target = string.IsNullOrWhiteSpace(preferredPath)
                ? GetUserRulesFilePath()
                : preferredPath;

            try
            {
                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(target, pretty, System.Text.Encoding.UTF8);
                return target;
            }
            catch
            {
                string fallback = GetUserRulesFilePath();
                string dir = Path.GetDirectoryName(fallback);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(fallback, pretty, System.Text.Encoding.UTF8);
                return fallback;
            }
        }

        private static string FormatJsonPretty(string json)
        {
            if (string.IsNullOrEmpty(json)) return json;
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            bool inQuotes = false;
            int indent = 0;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == '"' && (i == 0 || json[i - 1] != '\\'))
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                }
                else if (inQuotes)
                {
                    sb.Append(ch);
                }
                else if (ch == '{' || ch == '[')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    indent++;
                    sb.Append(' ', indent * 2);
                }
                else if (ch == '}' || ch == ']')
                {
                    sb.AppendLine();
                    indent = Math.Max(0, indent - 1);
                    sb.Append(' ', indent * 2);
                    sb.Append(ch);
                }
                else if (ch == ',')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    sb.Append(' ', indent * 2);
                }
                else if (ch == ':')
                {
                    sb.Append(": ");
                }
                else if (!char.IsWhiteSpace(ch))
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }

        public static ClassificationRulesConfig CreateDefault()
        {
            ClassificationRulesConfig cfg = new ClassificationRulesConfig();
            cfg.LargeFileThresholdMB = 100;
            cfg.LargeFolderThresholdMB = 500;
            cfg.MaxWorkerThreads = 4;

            cfg.ProtectedPaths.AddRange(new string[]
            {
                @"C:\Windows",
                @"C:\Program Files",
                @"C:\Program Files (x86)",
                @"C:\ProgramData\Microsoft",
                @"C:\Recovery",
                @"C:\$Recycle.Bin",
                @"C:\System Volume Information",
                @"C:\Boot",
                @"C:\EFI"
            });

            cfg.ProtectedExtensions.AddRange(new string[]
            {
                ".sys", ".dll", ".exe", ".msi", ".drv", ".ocx", ".cpl", ".efi", ".cat", ".mui"
            });

            cfg.ApplicationPathFragments.AddRange(new string[]
            {
                @"\Program Files\",
                @"\Program Files (x86)\",
                @"\AppData\Local\Programs\",
                @"\WindowsApps\"
            });

            cfg.TemporaryPathFragments.AddRange(new string[]
            {
                @"\AppData\Local\Temp",
                @"\Windows\Temp",
                @"\Local Settings\Temp",
                @"\Temp\"
            });

            cfg.TemporaryExtensions.AddRange(new string[]
            {
                ".tmp", ".temp", ".bak", ".old", ".part", ".crdownload", ".dmp"
            });

            cfg.CachePathFragments.AddRange(new string[]
            {
                @"\AppData\Local\Microsoft\Windows\INetCache",
                @"\AppData\Local\Microsoft\Windows\Explorer",
                @"\AppData\Local\Google\Chrome\User Data\Default\Cache",
                @"\AppData\Local\Google\Chrome\User Data\Default\Code Cache",
                @"\AppData\Local\Microsoft\Edge\User Data\Default\Cache",
                @"\AppData\Local\Microsoft\Edge\User Data\Default\Code Cache",
                @"\AppData\Local\Mozilla\Firefox\Profiles",
                @"\AppData\Local\npm-cache",
                @"\AppData\Local\pip\Cache",
                @"\AppData\Local\NuGet\v3-cache",
                @"\Cache\",
                @"\Caches\",
                @"\Code Cache\",
                @"\GPUCache\",
                @"\ShaderCache\"
            });

            cfg.CacheExtensions.AddRange(new string[]
            {
                ".cache", ".thumbcache"
            });

            cfg.LogPathFragments.AddRange(new string[]
            {
                @"\Logs\",
                @"\CrashDumps\",
                @"\Minidump\",
                @"\AppData\Local\CrashDumps"
            });

            cfg.LogExtensions.AddRange(new string[]
            {
                ".log", ".etl", ".mdmp", ".hdmp", ".wer"
            });

            cfg.DownloadPathFragments.AddRange(new string[]
            {
                @"\Downloads\"
            });

            cfg.UserDocumentExtensions.AddRange(new string[]
            {
                ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
                ".txt", ".md", ".csv", ".jpg", ".jpeg", ".png", ".gif",
                ".webp", ".mp4", ".mkv", ".mov", ".mp3", ".wav", ".zip", ".7z", ".rar"
            });

            return cfg;
        }

        private static void EnsureNonNullLists(ClassificationRulesConfig cfg)
        {
            if (cfg.ProtectedPaths == null) cfg.ProtectedPaths = new System.Collections.Generic.List<string>();
            if (cfg.ProtectedExtensions == null) cfg.ProtectedExtensions = new System.Collections.Generic.List<string>();
            if (cfg.ApplicationPathFragments == null) cfg.ApplicationPathFragments = new System.Collections.Generic.List<string>();
            if (cfg.TemporaryPathFragments == null) cfg.TemporaryPathFragments = new System.Collections.Generic.List<string>();
            if (cfg.TemporaryExtensions == null) cfg.TemporaryExtensions = new System.Collections.Generic.List<string>();
            if (cfg.CachePathFragments == null) cfg.CachePathFragments = new System.Collections.Generic.List<string>();
            if (cfg.CacheExtensions == null) cfg.CacheExtensions = new System.Collections.Generic.List<string>();
            if (cfg.LogPathFragments == null) cfg.LogPathFragments = new System.Collections.Generic.List<string>();
            if (cfg.LogExtensions == null) cfg.LogExtensions = new System.Collections.Generic.List<string>();
            if (cfg.DownloadPathFragments == null) cfg.DownloadPathFragments = new System.Collections.Generic.List<string>();
            if (cfg.UserDocumentExtensions == null) cfg.UserDocumentExtensions = new System.Collections.Generic.List<string>();
            if (cfg.LargeFileThresholdMB <= 0) cfg.LargeFileThresholdMB = 100;
            if (cfg.LargeFolderThresholdMB <= 0) cfg.LargeFolderThresholdMB = 500;
            if (cfg.MaxWorkerThreads <= 0) cfg.MaxWorkerThreads = 4;
        }
    }
}
