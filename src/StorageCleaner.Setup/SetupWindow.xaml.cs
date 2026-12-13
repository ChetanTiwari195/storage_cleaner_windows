using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;

namespace StorageCleaner.Setup
{
    public partial class SetupWindow : Window
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly bool _isUninstall;
        private readonly string _uninstallDirectory;
        private bool _isCompleted;
        private bool _isBusy;

        public SetupWindow(bool isUninstall, string customDir)
        {
            InitializeComponent();
            SourceInitialized += delegate
            {
                try
                {
                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (hwnd == IntPtr.Zero) return;
                    int dark = 0;
                    DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));
                    int corner = 2;
                    DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
                    int caption = 0x00F3F3F3;
                    DwmSetWindowAttribute(hwnd, 35, ref caption, sizeof(int));
                    int text = 0x001A1A1A;
                    DwmSetWindowAttribute(hwnd, 36, ref text, sizeof(int));
                }
                catch { }
            };
            _isUninstall = isUninstall;
            _uninstallDirectory = !string.IsNullOrWhiteSpace(customDir)
                ? customDir
                : Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

            if (_isUninstall)
            {
                Title = "Uninstall Storage Analyzer & Cleaner";
                HeaderTitleText.Text = "Uninstall Storage Analyzer & Cleaner";
                InstallPanel.Visibility = Visibility.Collapsed;
                UninstallPanel.Visibility = Visibility.Visible;
                UninstallDirText.Text = "Installed location: " + _uninstallDirectory;
                ActionButton.Content = "Uninstall";
            }
            else
            {
                InstallDirBox.Text = !string.IsNullOrWhiteSpace(customDir)
                    ? customDir
                    : InstallerEngine.GetDefaultInstallDirectory();
            }
        }

        private void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Choose installation folder";
                if (Directory.Exists(InstallDirBox.Text))
                {
                    dlg.SelectedPath = InstallDirBox.Text;
                }
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    InstallDirBox.Text = dlg.SelectedPath;
                }
            }
        }

        private async void ActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            if (_isCompleted)
            {
                if (!_isUninstall && LaunchAfterInstallCheck.IsChecked == true)
                {
                    string exePath = Path.Combine(InstallDirBox.Text.Trim(), InstallerEngine.AppExeName);
                    if (File.Exists(exePath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = exePath,
                            WorkingDirectory = Path.GetDirectoryName(exePath)
                        });
                    }
                }
                Close();
                return;
            }

            _isBusy = true;
            ActionButton.IsEnabled = false;
            CancelButton.IsEnabled = false;

            try
            {
                if (_isUninstall)
                {
                    UninstallProgress.Visibility = Visibility.Visible;
                    await Task.Run(delegate
                    {
                        InstallerEngine.Uninstall(_uninstallDirectory, true, true, true, delegate(string msg)
                        {
                            Dispatcher.Invoke(delegate { UninstallStatusText.Text = msg; });
                        });
                    });

                    UninstallPanel.Visibility = Visibility.Collapsed;
                    DonePanel.Visibility = Visibility.Visible;
                    DoneTitleText.Text = "Uninstall Complete";
                    DoneDetailsText.Text = "Storage Analyzer & Cleaner has been removed from your PC.";
                    LaunchAfterInstallCheck.Visibility = Visibility.Collapsed;
                }
                else
                {
                    string dir = InstallDirBox.Text.Trim();
                    bool desktop = DesktopShortcutCheck.IsChecked == true;
                    bool startMenu = StartMenuShortcutCheck.IsChecked == true;
                    bool preserveRules = PreserveRulesCheck.IsChecked == true;

                    InstallProgress.Visibility = Visibility.Visible;
                    await Task.Run(delegate
                    {
                        InstallerEngine.Install(dir, desktop, startMenu, preserveRules, true, delegate(string msg)
                        {
                            Dispatcher.Invoke(delegate { StatusText.Text = msg; });
                        });
                    });

                    InstallPanel.Visibility = Visibility.Collapsed;
                    DonePanel.Visibility = Visibility.Visible;
                    DoneTitleText.Text = "Installation Complete!";
                    DoneDetailsText.Text = "Installed to: " + Path.GetFullPath(dir) + "\nYou can launch it from the Start Menu, Desktop, or Windows Search.";
                }

                _isCompleted = true;
                ActionButton.Content = "Finish";
                ActionButton.IsEnabled = true;
                CancelButton.Visibility = Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.Message, "Setup Error", MessageBoxButton.OK, MessageBoxImage.Error);
                ActionButton.IsEnabled = true;
                CancelButton.IsEnabled = true;
            }
            finally
            {
                InstallProgress.Visibility = Visibility.Collapsed;
                UninstallProgress.Visibility = Visibility.Collapsed;
                _isBusy = false;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
