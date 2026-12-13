using System;
using System.ComponentModel;

namespace StorageCleaner.Core.Models
{
    public sealed class ScannedFileItem : INotifyPropertyChanged
    {
        private bool _isSelected;

        public string FullPath { get; set; }
        public string DirectoryPath { get; set; }
        public string Name { get; set; }
        public string Extension { get; set; }
        public long SizeBytes { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public DateTime LastAccessedUtc { get; set; }
        public FileCategory Category { get; set; }
        public string ClassificationLabel { get; set; }
        public SafetyLevel Safety { get; set; }
        public string RuleReason { get; set; }
        public bool IsFolder { get; set; }
        public int FileCount { get; set; }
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
