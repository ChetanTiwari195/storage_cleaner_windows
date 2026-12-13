using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace StorageCleaner.Core.Models
{
    public sealed class FolderNode : INotifyPropertyChanged
    {
        private bool _isSelected;
        private bool _isExpanded;

        public FolderNode()
        {
            SubFolders = new List<FolderNode>();
            Files = new List<ScannedFileItem>();
        }

        public string FullPath { get; set; }
        public string Name { get; set; }
        public FolderNode Parent { get; set; }
        public List<FolderNode> SubFolders { get; set; }
        public List<ScannedFileItem> Files { get; set; }

        public long DirectFileBytes { get; set; }
        public long RecursiveSizeBytes { get; set; }
        public int DirectFileCount { get; set; }
        public int TotalFileCount { get; set; }
        public int TotalFolderCount { get; set; }

        public bool IsEmpty { get; set; }
        public bool HasAccessError { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime DirectoryModifiedUtc { get; set; }
        public SafetyLevel Safety { get; set; }
        public FileCategory PrimaryCategory { get; set; }
        public bool AllowProtectedSelection { get; set; }

        public bool CanSelect
        {
            get { return AllowProtectedSelection || Safety != SafetyLevel.Protected; }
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
                    OnPropertyChanged("IsSelected");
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
                    OnPropertyChanged("IsExpanded");
                }
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
