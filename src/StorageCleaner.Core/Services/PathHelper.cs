using System;
using System.IO;

namespace StorageCleaner.Core.Services
{
    public static class PathHelper
    {
        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            string trimmed = path.Trim();
            if (trimmed.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = @"\\" + trimmed.Substring(8);
            }
            else if (trimmed.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed.Substring(4);
            }

            if (trimmed.Length == 2 && trimmed[1] == ':')
            {
                return trimmed + @"\";
            }

            if (trimmed.Length > 3)
            {
                trimmed = trimmed.TrimEnd('\\', '/');
            }

            return trimmed;
        }

        public static string ToExtendedPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return path;
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;

            string full = path;
            if (path.Length < 240)
            {
                try
                {
                    full = Path.GetFullPath(path);
                }
                catch
                {
                    full = path;
                }
            }

            if (full.StartsWith(@"\\", StringComparison.Ordinal))
            {
                return @"\\?\UNC\" + full.Substring(2);
            }

            if (full.Length >= 2 && full[1] == ':')
            {
                return @"\\?\" + full;
            }

            return full;
        }

        public static string Combine(string directory, string name)
        {
            if (string.IsNullOrEmpty(directory)) return name;
            if (directory.EndsWith(@"\", StringComparison.Ordinal))
            {
                return directory + name;
            }
            return directory + @"\" + name;
        }

        public static bool IsSubPathOrEqual(string candidatePath, string rootPath)
        {
            if (string.IsNullOrEmpty(candidatePath) || string.IsNullOrEmpty(rootPath))
            {
                return false;
            }

            string c = NormalizePath(candidatePath);
            string r = NormalizePath(rootPath);

            if (string.Equals(c, r, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string prefix = r.EndsWith(@"\", StringComparison.Ordinal) ? r : r + @"\";
            return c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool ContainsFragment(string candidatePath, string fragment)
        {
            if (string.IsNullOrEmpty(candidatePath) || string.IsNullOrEmpty(fragment))
            {
                return false;
            }

            string normalizedCandidate = NormalizePath(candidatePath) + @"\";
            return normalizedCandidate.IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
            double value = bytes;
            int unitIndex = 0;
            while (value >= 1024.0 && unitIndex < units.Length - 1)
            {
                value /= 1024.0;
                unitIndex++;
            }

            if (unitIndex == 0)
            {
                return string.Format("{0:N0} {1}", bytes, units[0]);
            }
            return string.Format("{0:0.##} {1}", value, units[unitIndex]);
        }
    }
}
