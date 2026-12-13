using System;
using System.Collections.Generic;
using System.IO;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public sealed class ClassificationEngine
    {
        private readonly ClassificationRulesConfig _rules;
        private readonly HashSet<string> _protectedExtensions;
        private readonly HashSet<string> _temporaryExtensions;
        private readonly HashSet<string> _cacheExtensions;
        private readonly HashSet<string> _logExtensions;
        private readonly HashSet<string> _userDocExtensions;

        public ClassificationEngine(ClassificationRulesConfig rules)
        {
            _rules = rules ?? RulesConfigLoader.CreateDefault();
            _protectedExtensions = ToSet(_rules.ProtectedExtensions);
            _temporaryExtensions = ToSet(_rules.TemporaryExtensions);
            _cacheExtensions = ToSet(_rules.CacheExtensions);
            _logExtensions = ToSet(_rules.LogExtensions);
            _userDocExtensions = ToSet(_rules.UserDocumentExtensions);
        }

        public ClassificationRulesConfig Rules
        {
            get { return _rules; }
        }

        public void ClassifyFile(ScannedFileItem item)
        {
            if (item == null) return;

            string path = item.FullPath ?? string.Empty;
            string ext = (item.Extension ?? string.Empty).ToLowerInvariant();

            // 1. Protected system paths ALWAYS take precedence (even for .tmp/.log inside Windows).
            for (int i = 0; i < _rules.ProtectedPaths.Count; i++)
            {
                string protectedRoot = _rules.ProtectedPaths[i];
                if (PathHelper.IsSubPathOrEqual(path, protectedRoot))
                {
                    item.Category = FileCategory.System;
                    item.Safety = SafetyLevel.Protected;
                    item.ClassificationLabel = "System";
                    item.RuleReason = "Inside protected system path: " + protectedRoot;
                    return;
                }
            }

            // 2. Application installation directories are protected against accidental file deletion.
            for (int i = 0; i < _rules.ApplicationPathFragments.Count; i++)
            {
                string frag = _rules.ApplicationPathFragments[i];
                if (PathHelper.ContainsFragment(path, frag))
                {
                    item.Category = FileCategory.Application;
                    item.Safety = SafetyLevel.Protected;
                    item.ClassificationLabel = "Application";
                    item.RuleReason = "Inside application directory: " + frag;
                    return;
                }
            }

            // 3. Downloads folder (kept before protected extensions so downloaded installers stay ReviewRequired,
            //    while non-executable system binaries elsewhere remain Protected).
            bool inDownloads = MatchesAnyFragment(path, _rules.DownloadPathFragments);

            // 4. Known temporary locations.
            bool inTempPath = MatchesAnyFragment(path, _rules.TemporaryPathFragments);
            bool hasTempExt = _temporaryExtensions.Contains(ext);

            if (inTempPath)
            {
                if (_protectedExtensions.Contains(ext) && ext != ".exe" && ext != ".msi")
                {
                    item.Category = FileCategory.System;
                    item.Safety = SafetyLevel.Protected;
                    item.ClassificationLabel = "System";
                    item.RuleReason = "Protected binary extension in temp path: " + ext;
                    return;
                }

                item.Category = FileCategory.Temporary;
                item.Safety = (ext == ".exe" || ext == ".msi")
                    ? SafetyLevel.ReviewRequired
                    : SafetyLevel.SafeCandidate;
                item.ClassificationLabel = "Temporary";
                item.RuleReason = "Inside known temporary directory";
                return;
            }

            // 5. Known cache locations.
            bool inCachePath = MatchesAnyFragment(path, _rules.CachePathFragments);
            bool hasCacheExt = _cacheExtensions.Contains(ext);

            if (inCachePath)
            {
                if (_protectedExtensions.Contains(ext) && ext != ".exe" && ext != ".msi")
                {
                    item.Category = FileCategory.Application;
                    item.Safety = SafetyLevel.Protected;
                    item.ClassificationLabel = "Application";
                    item.RuleReason = "Protected library inside cache folder: " + ext;
                    return;
                }

                item.Category = FileCategory.Cache;
                item.Safety = SafetyLevel.SafeCandidate;
                item.ClassificationLabel = "Cache";
                item.RuleReason = "Inside known application/browser cache directory";
                return;
            }

            // 6. Known log / crash dump locations.
            bool inLogPath = MatchesAnyFragment(path, _rules.LogPathFragments);
            bool hasLogExt = _logExtensions.Contains(ext);

            if (inLogPath)
            {
                item.Category = FileCategory.Logs;
                item.Safety = _protectedExtensions.Contains(ext)
                    ? SafetyLevel.Protected
                    : SafetyLevel.SafeCandidate;
                item.ClassificationLabel = "Logs";
                item.RuleReason = "Inside known logs/crash dump directory";
                return;
            }

            // 7. Protected binary/driver extensions anywhere outside temp/cache/downloads.
            if (_protectedExtensions.Contains(ext) && !inDownloads)
            {
                item.Category = FileCategory.System;
                item.Safety = SafetyLevel.Protected;
                item.ClassificationLabel = "System";
                item.RuleReason = "Protected executable/system extension: " + ext;
                return;
            }

            // 8. Downloads (review required).
            if (inDownloads)
            {
                item.Category = FileCategory.Downloads;
                item.Safety = SafetyLevel.ReviewRequired;
                item.ClassificationLabel = "User data";
                item.RuleReason = "Located in Downloads folder";
                return;
            }

            // 9. Standalone temporary/cache/log extensions outside known folders ALWAYS require review.
            if (hasTempExt)
            {
                item.Category = FileCategory.Temporary;
                item.Safety = SafetyLevel.ReviewRequired;
                item.ClassificationLabel = "Temporary";
                item.RuleReason = "Temporary extension outside known temp folder (review required)";
                return;
            }

            if (hasCacheExt)
            {
                item.Category = FileCategory.Cache;
                item.Safety = SafetyLevel.ReviewRequired;
                item.ClassificationLabel = "Cache";
                item.RuleReason = "Cache extension outside known cache folder (review required)";
                return;
            }

            if (hasLogExt)
            {
                item.Category = FileCategory.Logs;
                item.Safety = SafetyLevel.ReviewRequired;
                item.ClassificationLabel = "Logs";
                item.RuleReason = "Log/diagnostic extension outside known log folder (review required)";
                return;
            }

            // 10. Recognized user documents/media.
            if (_userDocExtensions.Contains(ext))
            {
                item.Category = FileCategory.UserData;
                item.Safety = SafetyLevel.ReviewRequired;
                item.ClassificationLabel = "User data";
                item.RuleReason = "User document or media file";
                return;
            }

            // 11. Fallback unknown.
            item.Category = FileCategory.Unknown;
            item.Safety = SafetyLevel.ReviewRequired;
            item.ClassificationLabel = "Unknown";
            item.RuleReason = "Unclassified file";
        }

        public bool IsProtectedFolder(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath)) return true;

            for (int i = 0; i < _rules.ProtectedPaths.Count; i++)
            {
                if (PathHelper.IsSubPathOrEqual(folderPath, _rules.ProtectedPaths[i]))
                {
                    return true;
                }
            }

            for (int i = 0; i < _rules.ApplicationPathFragments.Count; i++)
            {
                if (PathHelper.ContainsFragment(folderPath, _rules.ApplicationPathFragments[i]))
                {
                    return true;
                }
            }

            // Also protect drive roots themselves (e.g., C:\, D:\) and top-level Users profile folder.
            string norm = PathHelper.NormalizePath(folderPath);
            if (norm.Length <= 3) return true;
            if (string.Equals(norm, @"C:\Users", StringComparison.OrdinalIgnoreCase)) return true;

            return false;
        }

        public SafetyLevel DetermineFolderSafety(FolderNode folder, bool hasProtectedDescendant)
        {
            if (folder == null) return SafetyLevel.Protected;
            if (IsProtectedFolder(folder.FullPath) || hasProtectedDescendant)
            {
                return SafetyLevel.Protected;
            }
            return SafetyLevel.ReviewRequired;
        }

        public static string GetCategoryDisplayName(FileCategory category)
        {
            switch (category)
            {
                case FileCategory.Temporary: return "Temporary Files";
                case FileCategory.Cache: return "Cache Files";
                case FileCategory.Logs: return "Logs & Crash Dumps";
                case FileCategory.Downloads: return "Downloads";
                case FileCategory.System: return "System Files";
                case FileCategory.Application: return "Application Files";
                case FileCategory.EmptyFolder: return "Empty Folders";
                case FileCategory.DuplicateCandidate: return "Duplicates";
                case FileCategory.UserData: return "User Data";
                default: return "Unknown Files";
            }
        }

        private static bool MatchesAnyFragment(string path, List<string> fragments)
        {
            if (fragments == null) return false;
            for (int i = 0; i < fragments.Count; i++)
            {
                if (PathHelper.ContainsFragment(path, fragments[i]))
                {
                    return true;
                }
            }
            return false;
        }

        private static HashSet<string> ToSet(List<string> items)
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (items == null) return set;
            for (int i = 0; i < items.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(items[i]))
                {
                    set.Add(items[i].Trim().ToLowerInvariant());
                }
            }
            return set;
        }
    }
}
