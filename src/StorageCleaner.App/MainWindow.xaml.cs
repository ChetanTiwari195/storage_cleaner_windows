using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using StorageCleaner.App.ViewModels;
using StorageCleaner.Core.Models;

namespace StorageCleaner.App
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            Win11WindowChrome.ApplyLightTheme(this);
            DataContext = new MainViewModel();
        }

        private void ExplorerTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            FolderTreeNodeViewModel next = e.NewValue as FolderTreeNodeViewModel;
            if (vm != null && next != null && !next.IsPlaceholder)
            {
                vm.SelectedTreeNode = next;
                TreeViewItem tvi = e.OriginalSource as TreeViewItem;
                if (tvi != null)
                {
                    tvi.BringIntoView();
                }
            }
        }

        private void ExplorerGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            MainViewModel vm = DataContext as MainViewModel;
            DataGrid grid = sender as DataGrid;
            if (vm == null || grid == null) return;

            DependencyObject dep = e.OriginalSource as DependencyObject;
            while (dep != null && !(dep is DataGridRow))
            {
                if (dep is System.Windows.Controls.Primitives.DataGridColumnHeader || dep is CheckBox)
                {
                    return;
                }
                dep = VisualTreeHelper.GetParent(dep);
            }

            DataGridRow rowContainer = dep as DataGridRow;
            if (rowContainer == null) return;

            SelectableRowItem row = rowContainer.Item as SelectableRowItem;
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
