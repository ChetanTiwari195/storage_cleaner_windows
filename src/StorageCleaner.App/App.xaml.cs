using System;
using System.Windows;
using StorageCleaner.App.ViewModels;

namespace StorageCleaner.App
{
    public partial class App : Application
    {
        private void Application_Startup(object sender, StartupEventArgs e)
        {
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
                vm.NavigateTo("Drives");
                window.Show();
                window.Close();
                Shutdown(0);
                return;
            }

            window.Show();
        }
    }
}
