using System.Windows;
using StorageCleaner.App.ViewModels;
using StorageCleaner.Core.Models;

namespace StorageCleaner.App
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel();
        }

        private void ExplorerTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null)
            {
                vm.SelectedTreeNode = e.NewValue as FolderTreeNodeViewModel;
            }
        }

        private void TreemapView_FolderActivated(FolderNode folder)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && folder != null)
            {
                vm.TreemapNode = folder;
            }
        }

        private void TreemapView_OpenFolderRequested(string path)
        {
            MainViewModel vm = DataContext as MainViewModel;
            if (vm != null && !string.IsNullOrEmpty(path))
            {
                vm.OpenInExplorerCommand.Execute(path);
            }
        }
    }
}
