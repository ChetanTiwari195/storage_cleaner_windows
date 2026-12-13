using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

        private void ExplorerGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            DataGrid grid = sender as DataGrid;
            if (vm == null || grid == null) return;

            SelectableRowItem row = grid.SelectedItem as SelectableRowItem;
            if (row != null && row.IsFolder && vm.OpenExplorerFolderCommand.CanExecute(row))
            {
                vm.OpenExplorerFolderCommand.Execute(row);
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
