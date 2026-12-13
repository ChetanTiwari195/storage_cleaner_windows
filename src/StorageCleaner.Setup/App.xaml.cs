using System;
using System.IO;
using System.Reflection;
using System.Windows;

namespace StorageCleaner.Setup
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            string currentExeName = Path.GetFileName(Assembly.GetExecutingAssembly().Location);
            bool isUninstall = string.Equals(currentExeName, InstallerEngine.SetupExeName, StringComparison.OrdinalIgnoreCase);
            bool isSilent = false;
            bool noShortcuts = false;
            bool noRegistry = false;
            string customDir = null;

            string[] args = e != null && e.Args != null ? e.Args : new string[0];
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    isUninstall = true;
                }
                else if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase))
                {
                    isSilent = true;
                }
                else if (string.Equals(a, "--no-shortcuts", StringComparison.OrdinalIgnoreCase))
                {
                    noShortcuts = true;
                }
                else if (string.Equals(a, "--no-registry", StringComparison.OrdinalIgnoreCase))
                {
                    noRegistry = true;
                }
                else if (string.Equals(a, "--dir", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    customDir = args[++i];
                    if (!string.IsNullOrEmpty(customDir))
                    {
                        customDir = customDir.Trim('"', ' ');
                    }
                }
            }

            if (isSilent)
            {
                try
                {
                    if (isUninstall)
                    {
                        string target = !string.IsNullOrWhiteSpace(customDir)
                            ? customDir
                            : Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                        InstallerEngine.Uninstall(target, !noShortcuts, !noRegistry, true, null);
                    }
                    else
                    {
                        string target = !string.IsNullOrWhiteSpace(customDir)
                            ? customDir
                            : InstallerEngine.GetDefaultInstallDirectory();
                        InstallerEngine.Install(target, !noShortcuts, !noShortcuts, true, !noRegistry, null);
                    }
                    Shutdown(0);
                }
                catch
                {
                    Shutdown(1);
                }
                return;
            }

            SetupWindow win = new SetupWindow(isUninstall, customDir);
            win.Show();
        }
    }
}
