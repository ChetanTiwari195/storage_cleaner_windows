using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using StorageCleaner.Core.Models;

namespace StorageCleaner.App.ViewModels
{
    public sealed class SelectableRowItem : ObservableObject
    {
        private bool _isSelected;
        private readonly Action _onSelectionChanged;

        public SelectableRowItem(ScannedFileItem source, Action onSelectionChanged)
        {
            SourceFile = source;
            _onSelectionChanged = onSelectionChanged;
            FullPath = source.FullPath;
            Name = source.Name;
            DirectoryPath = source.DirectoryPath;
            SizeBytes = source.SizeBytes;
            Category = source.Category;
            ClassificationLabel = source.ClassificationLabel;
            Safety = source.Safety;
            RuleReason = source.RuleReason;
            IsFolder = source.IsFolder;
            FileCount = source.FileCount;
            ModifiedUtc = source.ModifiedUtc;
            _isSelected = source.IsSelected;
        }

        public SelectableRowItem(FolderNode folder, Action onSelectionChanged)
        {
            SourceFolder = folder;
            _onSelectionChanged = onSelectionChanged;
            FullPath = folder.FullPath;
            Name = folder.Name;
            DirectoryPath = folder.Parent != null ? folder.Parent.FullPath : string.Empty;
            SizeBytes = folder.RecursiveSizeBytes;
            Category = folder.IsEmpty ? FileCategory.EmptyFolder : folder.PrimaryCategory;
            ClassificationLabel = folder.Safety == SafetyLevel.Protected ? "Protected folder" : "Folder";
            Safety = folder.Safety;
            RuleReason = folder.HasAccessError
                ? ("Access error: " + folder.ErrorMessage)
                : string.Format("{0:N0} files across {1:N0} subfolders", folder.TotalFileCount, folder.TotalFolderCount);
            IsFolder = true;
            FileCount = folder.TotalFileCount;
            ModifiedUtc = DateTime.MinValue;
            _isSelected = folder.IsSelected;
        }

        public ScannedFileItem SourceFile { get; private set; }
        public FolderNode SourceFolder { get; private set; }

        public string FullPath { get; private set; }
        public string Name { get; private set; }
        public string DirectoryPath { get; private set; }
        public long SizeBytes { get; private set; }
        public FileCategory Category { get; private set; }
        public string ClassificationLabel { get; private set; }
        public SafetyLevel Safety { get; private set; }
        public string RuleReason { get; private set; }
        public bool IsFolder { get; private set; }
        public int FileCount { get; private set; }
        public DateTime ModifiedUtc { get; private set; }

        public bool CanSelect
        {
            get
            {
                if (SourceFile != null) return SourceFile.CanSelect;
                if (SourceFolder != null) return SourceFolder.CanSelect;
                return Safety != SafetyLevel.Protected;
            }
        }

        public void RefreshCanSelect()
        {
            OnPropertyChanged("CanSelect");
            if (!CanSelect && _isSelected)
            {
                _isSelected = false;
                OnPropertyChanged("IsSelected");
            }
        }

        public string CategoryDisplay
        {
            get { return StorageCleaner.Core.Services.ClassificationEngine.GetCategoryDisplayName(Category); }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                bool next = CanSelect && value;
                if (_isSelected != next)
                {
                    _isSelected = next;
                    if (SourceFile != null) SourceFile.IsSelected = next;
                    if (SourceFolder != null) SourceFolder.IsSelected = next;
                    OnPropertyChanged("IsSelected");
                    if (_onSelectionChanged != null)
                    {
                        _onSelectionChanged();
                    }
                }
            }
        }

        public void SetSelectedSilent(bool value)
        {
            bool next = CanSelect && value;
            if (_isSelected != next)
            {
                _isSelected = next;
                if (SourceFile != null) SourceFile.IsSelected = next;
                if (SourceFolder != null) SourceFolder.IsSelected = next;
                OnPropertyChanged("IsSelected");
            }
        }
    }

    public sealed class FolderTreeNodeViewModel : ObservableObject
    {
        private bool _isExpanded;
        private bool _isSelected;
        private bool _isTreeSelected;
        private bool _childrenLoaded;
        private readonly Action _onSelectionChanged;

        private FolderTreeNodeViewModel()
        {
            IsPlaceholder = true;
            Node = new FolderNode { Name = "Loading...", FullPath = string.Empty };
            Children = new ObservableCollection<FolderTreeNodeViewModel>();
        }

        public FolderTreeNodeViewModel(FolderNode node, Action onSelectionChanged)
            : this(node, null, onSelectionChanged)
        {
        }

        public FolderTreeNodeViewModel(FolderNode node, FolderTreeNodeViewModel parentVm, Action onSelectionChanged)
        {
            Node = node ?? new FolderNode { Name = string.Empty, FullPath = string.Empty };
            ParentVm = parentVm;
            _onSelectionChanged = onSelectionChanged;
            Children = new ObservableCollection<FolderTreeNodeViewModel>();
            if (Node.SubFolders != null && Node.SubFolders.Count > 0)
            {
                // Non-null sentinel for lazy tree expansion so WPF TreeViewItem never binds to a null DataContext.
                Children.Add(new FolderTreeNodeViewModel());
            }
        }

        public bool IsPlaceholder { get; private set; }
        public bool IsChildrenLoaded { get { return _childrenLoaded; } }
        public FolderNode Node { get; private set; }
        public FolderTreeNodeViewModel ParentVm { get; private set; }
        public ObservableCollection<FolderTreeNodeViewModel> Children { get; private set; }

        public string Name
        {
            get { return Node.Name; }
        }

        public string FullPath
        {
            get { return Node.FullPath; }
        }

        public long RecursiveSizeBytes
        {
            get { return Node.RecursiveSizeBytes; }
        }

        public int TotalFileCount
        {
            get { return Node.TotalFileCount; }
        }

        public SafetyLevel Safety
        {
            get { return Node.Safety; }
        }

        public bool CanSelect
        {
            get { return Node.CanSelect; }
        }

        public void RefreshCanSelect()
        {
            OnPropertyChanged("CanSelect");
            if (!CanSelect && _isSelected)
            {
                _isSelected = false;
                OnPropertyChanged("IsSelected");
            }
        }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                bool next = CanSelect && value;
                if (_isSelected != next)
                {
                    _isSelected = next;
                    Node.IsSelected = next;
                    OnPropertyChanged("IsSelected");
                    if (_onSelectionChanged != null)
                    {
                        _onSelectionChanged();
                    }
                }
            }
        }

        public bool IsExpanded
        {
            get { return _isExpanded; }
            set
            {
                if (_isExpanded != value)
                {
                    _isExpanded = value;
                    if (_isExpanded && !_childrenLoaded)
                    {
                        LoadChildren();
                    }
                    OnPropertyChanged("IsExpanded");
                }
            }
        }

        public bool IsTreeSelected
        {
            get { return _isTreeSelected; }
            set
            {
                if (_isTreeSelected != value)
                {
                    _isTreeSelected = value;
                    OnPropertyChanged("IsTreeSelected");
                }
            }
        }

        public void LoadChildren()
        {
            if (_childrenLoaded || IsPlaceholder || Node == null || Node.SubFolders == null) return;
            _childrenLoaded = true;
            Children.Clear();

            for (int i = 0; i < Node.SubFolders.Count; i++)
            {
                Children.Add(new FolderTreeNodeViewModel(Node.SubFolders[i], this, _onSelectionChanged));
            }
        }
    }

    public sealed class DuplicateGroupViewModel : ObservableObject
    {
        public DuplicateGroupViewModel(DuplicateGroup group, Action onSelectionChanged)
        {
            Group = group;
            Files = new ObservableCollection<SelectableRowItem>();
            for (int i = 0; i < group.Files.Count; i++)
            {
                Files.Add(new SelectableRowItem(group.Files[i], onSelectionChanged));
            }
        }

        public DuplicateGroup Group { get; private set; }
        public ObservableCollection<SelectableRowItem> Files { get; private set; }

        public string DisplayHeader
        {
            get { return Group.DisplayHeader; }
        }

        public string HashShort
        {
            get
            {
                if (string.IsNullOrEmpty(Group.Hash)) return string.Empty;
                return Group.Hash.Length > 12 ? Group.Hash.Substring(0, 12) + "..." : Group.Hash;
            }
        }

        public long WastedBytes
        {
            get { return Group.WastedBytes; }
        }
    }
}
