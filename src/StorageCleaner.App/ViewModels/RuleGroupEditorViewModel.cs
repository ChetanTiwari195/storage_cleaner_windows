using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Forms;

namespace StorageCleaner.App.ViewModels
{
    public sealed class RuleGroupEditorViewModel : ObservableObject
    {
        private string _newItemText;
        private string _selectedItem;
        private readonly bool _normalizeExtension;

        public RuleGroupEditorViewModel(
            string title,
            string description,
            string inputHint,
            bool supportsFolderBrowse,
            bool normalizeExtension)
        {
            Title = title;
            Description = description;
            InputHint = inputHint;
            SupportsFolderBrowse = supportsFolderBrowse;
            _normalizeExtension = normalizeExtension;

            Items = new ObservableCollection<string>();

            AddItemCommand = new RelayCommand(delegate(object p) { AddNewItem(); },
                delegate(object p) { return !string.IsNullOrWhiteSpace(NewItemText); });

            RemoveSelectedCommand = new RelayCommand(delegate(object p) { RemoveSelected(); },
                delegate(object p) { return !string.IsNullOrEmpty(SelectedItem); });

            BrowseFolderCommand = new RelayCommand(delegate(object p) { BrowseFolder(); },
                delegate(object p) { return SupportsFolderBrowse; });
        }

        public string Title { get; private set; }
        public string Description { get; private set; }
        public string InputHint { get; private set; }
        public bool SupportsFolderBrowse { get; private set; }
        public ObservableCollection<string> Items { get; private set; }

        public RelayCommand AddItemCommand { get; private set; }
        public RelayCommand RemoveSelectedCommand { get; private set; }
        public RelayCommand BrowseFolderCommand { get; private set; }

        public string NewItemText
        {
            get { return _newItemText; }
            set
            {
                if (_newItemText != value)
                {
                    _newItemText = value;
                    OnPropertyChanged("NewItemText");
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public string SelectedItem
        {
            get { return _selectedItem; }
            set
            {
                if (_selectedItem != value)
                {
                    _selectedItem = value;
                    OnPropertyChanged("SelectedItem");
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public void LoadFrom(IList<string> source)
        {
            Items.Clear();
            if (source == null) return;
            for (int i = 0; i < source.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(source[i]))
                {
                    Items.Add(source[i].Trim());
                }
            }
        }

        public List<string> ToList()
        {
            List<string> list = new List<string>(Items.Count);
            for (int i = 0; i < Items.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(Items[i]))
                {
                    list.Add(Items[i].Trim());
                }
            }
            return list;
        }

        private void AddNewItem()
        {
            if (string.IsNullOrWhiteSpace(NewItemText)) return;
            string entry = NewItemText.Trim();
            if (_normalizeExtension && !entry.StartsWith(".", StringComparison.Ordinal))
            {
                entry = "." + entry.ToLowerInvariant();
            }
            else if (_normalizeExtension)
            {
                entry = entry.ToLowerInvariant();
            }

            for (int i = 0; i < Items.Count; i++)
            {
                if (string.Equals(Items[i], entry, StringComparison.OrdinalIgnoreCase))
                {
                    SelectedItem = Items[i];
                    NewItemText = string.Empty;
                    return;
                }
            }

            Items.Add(entry);
            SelectedItem = entry;
            NewItemText = string.Empty;
        }

        private void RemoveSelected()
        {
            if (string.IsNullOrEmpty(SelectedItem)) return;
            int idx = Items.IndexOf(SelectedItem);
            if (idx >= 0)
            {
                Items.RemoveAt(idx);
                SelectedItem = Items.Count > 0 ? Items[Math.Min(idx, Items.Count - 1)] : null;
            }
        }

        private void BrowseFolder()
        {
            using (FolderBrowserDialog dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select folder path to add to " + Title;
                if (Directory.Exists(NewItemText))
                {
                    dlg.SelectedPath = NewItemText;
                }
                if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
                {
                    NewItemText = dlg.SelectedPath;
                    AddNewItem();
                }
            }
        }
    }
}
