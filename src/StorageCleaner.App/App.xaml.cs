using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using StorageCleaner.App.ViewModels;
using StorageCleaner.Core.Models;
using StorageCleaner.Core.Services;

namespace StorageCleaner.App
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;

            bool verifyUi = false;
            if (e != null && e.Args != null)
            {
                for (int i = 0; i < e.Args.Length; i++)
                {
                    if (string.Equals(e.Args[i], "--verify-ui", StringComparison.OrdinalIgnoreCase))
                    {
                        verifyUi = true;
                        break;
                    }
                }
            }

            MainWindow window = new MainWindow();
            if (verifyUi)
            {
                MainViewModel vm = window.DataContext as MainViewModel;
                if (vm == null || vm.Drives.Count == 0 || vm.NavItems.Count == 0)
                {
                    Shutdown(1);
                    return;
                }
                vm.NavigateTo("Dashboard");
                vm.NavigateTo("Explorer");
                vm.SelectedSafetyFilter = "Safe Candidate";
                vm.SelectedSafetyFilter = "All";
                vm.NavigateTo("Treemap");
                vm.NavigateTo("Duplicates");
                vm.NavigateTo("Temporary");
                vm.NavigateTo("History");
                vm.NavigateTo("Settings");
                vm.NavigateTo("Explorer");
                window.Show();
                VerifyDeepExplorerNavigation(vm);
                window.Close();
                Shutdown(0);
                return;
            }

            window.Show();
        }

        private void VerifyDeepExplorerNavigation(MainViewModel vm)
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "SC_UiVerify_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            try
            {
                string deep = Path.Combine(tempRoot, "L1", "L2", "L3", "L4", "L5");
                Directory.CreateDirectory(deep);
                File.WriteAllBytes(Path.Combine(deep, "leaf.tmp"), new byte[64]);

                StorageScanner scanner = new StorageScanner(new ClassificationEngine(RulesConfigLoader.CreateDefault()));
                ScanResult scan = scanner.ScanAsync(tempRoot, null, CancellationToken.None).GetAwaiter().GetResult();

                vm.LoadScanResult(scan);
                PumpDispatcher();

                for (int depth = 0; depth < 5; depth++)
                {
                    SelectableRowItem folderRow = null;
                    for (int i = 0; i < vm.ExplorerChildrenRows.Count; i++)
                    {
                        if (vm.ExplorerChildrenRows[i].IsFolder)
                        {
                            folderRow = vm.ExplorerChildrenRows[i];
                            break;
                        }
                    }
                    if (folderRow == null) break;
                    vm.OpenExplorerFolderCommand.Execute(folderRow);
                    PumpDispatcher();
                }

                if (vm.SelectedTreeNode == null || !string.Equals(vm.SelectedTreeNode.Name, "L5", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Deep Explorer navigation did not reach L5");
                }

                while (vm.ExplorerUpCommand.CanExecute(null))
                {
                    vm.ExplorerUpCommand.Execute(null);
                    PumpDispatcher();
                }
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private void PumpDispatcher()
        {
            DispatcherFrame frame = new DispatcherFrame();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new DispatcherOperationCallback(delegate(object arg)
            {
                ((DispatcherFrame)arg).Continue = false;
                return null;
            }), frame);
            Dispatcher.PushFrame(frame);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            try
            {
                string logDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "StorageCleaner");
                if (!Directory.Exists(logDir)) Directory.CreateDirectory(logDir);
                string logPath = Path.Combine(logDir, "crash.log");
                File.AppendAllText(logPath, string.Format("[{0:u}] {1}\r\n\r\n", DateTime.UtcNow, e.Exception));
            }
            catch
            {
            }

            MessageBox.Show(
                "An unexpected error occurred:\n\n" + e.Exception.Message,
                "Storage Cleaner Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
