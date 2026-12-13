using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows;
using Microsoft.Win32;

namespace StorageCleaner.Setup
{
    public static class InstallerEngine
    {
        public const string AppName = "Storage Analyzer & Cleaner";
        public const string AppExeName = "StorageCleaner.exe";
        public const string SetupExeName = "Uninstall.exe";
        public const string AppVersion = "1.0.0";
        public const string PublisherName = "StorageCleaner";
        public const string UninstallRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\StorageCleaner";
        private const string PayloadResourceName = "StorageCleaner.Setup.payload.zip";

        public static string GetDefaultInstallDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "StorageCleaner");
        }

        public static bool HasEmbeddedPayload()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            return asm.GetManifestResourceInfo(PayloadResourceName) != null;
        }

        public static void Install(
            string targetDirectory,
            bool createDesktopShortcut,
            bool createStartMenuShortcut,
            bool preserveExistingRules,
            bool registerInWindowsApps,
            Action<string> onProgress)
        {
            if (string.IsNullOrWhiteSpace(targetDirectory))
            {
                throw new ArgumentException("Install directory cannot be empty.");
            }

            string installDir = Path.GetFullPath(targetDirectory.Trim());
            Directory.CreateDirectory(installDir);

            Report(onProgress, "Extracting application files...");
            ExtractPayload(installDir, preserveExistingRules);

            // Copy self as Uninstall.exe inside the install directory so Windows Apps & Features can uninstall cleanly.
            string currentExe = Assembly.GetExecutingAssembly().Location;
            string uninstallerPath = Path.Combine(installDir, SetupExeName);
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(uninstallerPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentExe, uninstallerPath, true);
            }

            string mainExePath = Path.Combine(installDir, AppExeName);

            if (createDesktopShortcut)
            {
                Report(onProgress, "Creating Desktop shortcut...");
                string desktopShortcut = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "Storage Cleaner.lnk");
                CreateShortcut(desktopShortcut, mainExePath, installDir, "Offline Windows Storage Analyzer & Cleaner", string.Empty);
            }

            if (createStartMenuShortcut)
            {
                Report(onProgress, "Creating Start Menu shortcuts...");
                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    "Programs",
                    "Storage Cleaner");
                Directory.CreateDirectory(startMenuDir);
                CreateShortcut(Path.Combine(startMenuDir, "Storage Cleaner.lnk"), mainExePath, installDir, "Offline Windows Storage Analyzer & Cleaner", string.Empty);
                CreateShortcut(Path.Combine(startMenuDir, "Uninstall Storage Cleaner.lnk"), uninstallerPath, installDir, "Uninstall Storage Cleaner", "--uninstall");
            }

            if (registerInWindowsApps)
            {
                Report(onProgress, "Registering in Windows Apps & Features...");
                RegisterUninstallEntry(installDir, mainExePath, uninstallerPath);
            }

            Report(onProgress, "Installation complete.");
        }

        public static void Uninstall(
            string installDirectory,
            bool removeShortcuts,
            bool removeRegistry,
            bool scheduleSelfFolderDelete,
            Action<string> onProgress)
        {
            Report(onProgress, "Removing shortcuts...");
            if (removeShortcuts)
            {
                TryDeleteFile(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "Storage Cleaner.lnk"));

                string startMenuDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    "Programs",
                    "Storage Cleaner");
                TryDeleteDirectory(startMenuDir);
            }

            if (removeRegistry)
            {
                Report(onProgress, "Removing Windows registry entry...");
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistryKey, false);
                }
                catch
                {
                }
            }

            if (!string.IsNullOrWhiteSpace(installDirectory) && Directory.Exists(installDirectory))
            {
                Report(onProgress, "Removing application files...");
                string currentExe = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
                string[] files = Directory.GetFiles(installDirectory, "*", SearchOption.AllDirectories);
                for (int i = 0; i < files.Length; i++)
                {
                    string f = Path.GetFullPath(files[i]);
                    if (string.Equals(f, currentExe, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    TryDeleteFile(f);
                }

                // Delete empty subdirectories such as Config\.
                string[] dirs = Directory.GetDirectories(installDirectory, "*", SearchOption.AllDirectories);
                Array.Sort(dirs, delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
                for (int i = 0; i < dirs.Length; i++)
                {
                    TryDeleteDirectoryIfEmpty(dirs[i]);
                }

                if (scheduleSelfFolderDelete)
                {
                    // If running from inside installDirectory, schedule cleanup after this process exits.
                    string parentDir = Path.GetFullPath(installDirectory);
                    if (currentExe.StartsWith(parentDir, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            string escapedDir = parentDir.Replace("'", "''");
                            string psScript = string.Format(
                                "for($i=0;$i -lt 15;$i++){{ Start-Sleep -Milliseconds 300; if(!(Test-Path -LiteralPath '{0}')){{ break }}; Remove-Item -LiteralPath '{0}' -Recurse -Force -ErrorAction SilentlyContinue }}",
                                escapedDir);
                            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo
                            {
                                FileName = "powershell.exe",
                                Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"" + psScript + "\"",
                                WorkingDirectory = Path.GetTempPath(),
                                CreateNoWindow = true,
                                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                                UseShellExecute = false
                            };
                            System.Diagnostics.Process.Start(psi);
                        }
                        catch
                        {
                        }
                    }
                    else
                    {
                        TryDeleteDirectory(parentDir);
                    }
                }
            }

            Report(onProgress, "Uninstall complete.");
        }

        private static void ExtractPayload(string installDir, bool preserveExistingRules)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(PayloadResourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("Embedded installer payload not found.");
                }

                using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string relative = entry.FullName.Replace('/', '\\');
                        if (string.IsNullOrEmpty(relative)) continue;

                        string destPath = Path.GetFullPath(Path.Combine(installDir, relative));
                        if (!destPath.StartsWith(installDir, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException("Invalid archive entry path: " + entry.FullName);
                        }

                        if (entry.FullName.EndsWith("/") || entry.FullName.EndsWith("\\"))
                        {
                            Directory.CreateDirectory(destPath);
                            continue;
                        }

                        string parent = Path.GetDirectoryName(destPath);
                        if (!string.IsNullOrEmpty(parent))
                        {
                            Directory.CreateDirectory(parent);
                        }

                        if (preserveExistingRules &&
                            relative.EndsWith("rules.json", StringComparison.OrdinalIgnoreCase) &&
                            File.Exists(destPath))
                        {
                            continue;
                        }

                        entry.ExtractToFile(destPath, true);
                    }
                }
            }
        }

        private static void RegisterUninstallEntry(string installDir, string mainExePath, string uninstallerPath)
        {
            long estimatedBytes = 0;
            string[] files = Directory.GetFiles(installDir, "*", SearchOption.AllDirectories);
            for (int i = 0; i < files.Length; i++)
            {
                try { estimatedBytes += new FileInfo(files[i]).Length; } catch { }
            }

            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegistryKey))
            {
                if (key == null) return;
                key.SetValue("DisplayName", AppName);
                key.SetValue("DisplayVersion", AppVersion);
                key.SetValue("Publisher", PublisherName);
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", mainExePath);
                key.SetValue("UninstallString", string.Format("\"{0}\" --uninstall", uninstallerPath));
                key.SetValue("QuietUninstallString", string.Format("\"{0}\" --uninstall --silent", uninstallerPath));
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", (int)Math.Max(1L, estimatedBytes / 1024L), RegistryValueKind.DWord);
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDir, string description, string arguments)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;

            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath });

            Type shortcutType = shortcut.GetType();
            shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
            shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
            shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { description });
            if (!string.IsNullOrEmpty(arguments))
            {
                shortcutType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
            }
            shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectoryIfEmpty(string path)
        {
            try
            {
                if (Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0)
                {
                    Directory.Delete(path, false);
                }
            }
            catch
            {
            }
        }

        private static void Report(Action<string> onProgress, string msg)
        {
            if (onProgress != null) onProgress(msg);
        }
    }
}
