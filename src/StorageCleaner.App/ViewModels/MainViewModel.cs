using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using StorageCleaner.Core.Models;
using StorageCleaner.Core.Services;

namespace StorageCleaner.App.ViewModels
{
    public sealed class NavItemViewModel : ObservableObject
    {
        private bool _isActive;
        private string _badgeText;

        public string Key { get; set; }
        public string Title { get; set; }
        public string IconGlyph { get; set; }

        public string BadgeText
        {
            get { return _badgeText; }
            set
            {
                if (_badgeText != value)
                {
                    _badgeText = value;
                    OnPropertyChanged("BadgeText");
                    OnPropertyChanged("HasBadge");
                }
            }
        }

        public bool HasBadge
        {
            get { return !string.IsNullOrEmpty(_badgeText); }
        }

        public bool IsActive
        {
            get { return _isActive; }
            set
            {
                if (_isActive != value)
                {
                    _isActive = value;
                    OnPropertyChanged("IsActive");
                }
            }
        }
    }

    public sealed class MainViewModel : ObservableObject
    {
        private const int MaxTableRows = 2000;

        private readonly DriveService _driveService;
        private readonly LocalHistoryStore _historyStore;
        private readonly DuplicateDetector _duplicateDetector;
        private ClassificationRulesConfig _rules;
        private ClassificationEngine _classifier;
        private StorageScanner _scanner;
        private CleanupEngine _cleanupEngine;
        private CancellationTokenSource _scanCts;

        private ScanResult _currentScan;
        private string _activePageKey;
        private string _targetScanPath;
        private bool _isScanning;
        private bool _isCleaning;
        private bool _isFindingDuplicates;
        private string _statusMessage;
        private string _progressPath;
        private int _progressFiles;
        private int _progressFolders;
        private long _progressBytes;
        private int _progressErrors;
        private string _searchQuery;
        private string _selectedSafetyFilter;
        private string _listSummaryText;
        private FolderTreeNodeViewModel _selectedTreeNode;
        private FolderNode _treemapNode;
        private CleanupSummary _lastCleanupSummary;
        private AppSettings _settings;
        private string _rulesFilePath;
        private int _duplicateMinSizeMB;
        private string _duplicateSummaryText;

        private int _selectedCount;
        private long _selectedTotalBytes;
        private double _cleanupProgressValue;
        private int _cleanupProcessedCount;
        private int _cleanupTotalCount;
        private long _cleanupReclaimedSoFar;
        private string _cleanupCurrentPath;

        public MainViewModel()
        {
            _driveService = new DriveService();
            _historyStore = new LocalHistoryStore();
            _duplicateDetector = new DuplicateDetector();
            _settings = _historyStore.LoadSettings();

            _rulesFilePath = !string.IsNullOrWhiteSpace(_settings.RulesFilePath) && File.Exists(_settings.RulesFilePath)
                ? _settings.RulesFilePath
                : RulesConfigLoader.GetDefaultRulesFilePath();

            InitializeRuleEditors();
            ReloadRulesInternal();

            Drives = new ObservableCollection<DriveSummary>();
            NavItems = new ObservableCollection<NavItemViewModel>();
            CategoryStats = new ObservableCollection<CategoryStat>();
            TopFiles = new ObservableCollection<ScannedFileItem>();
            TopFolders = new ObservableCollection<FolderNode>();
            ExplorerTreeRoots = new ObservableCollection<FolderTreeNodeViewModel>();
            ExplorerChildrenRows = new ObservableCollection<SelectableRowItem>();
            CurrentListRows = new ObservableCollection<SelectableRowItem>();
            DuplicateGroups = new ObservableCollection<DuplicateGroupViewModel>();
            CleanupHistory = new ObservableCollection<CleanupHistoryEntry>();
            ScanHistory = new ObservableCollection<ScanHistoryEntry>();
            LastCleanupResults = new ObservableCollection<CleanupItemResult>();
            ScanErrors = new ObservableCollection<ScanErrorEntry>();

            SafetyFilterOptions = new List<string> { "All", "Safe Candidate", "Review Required", "Protected" };
            _selectedSafetyFilter = "All";
            _duplicateMinSizeMB = 1;
            _duplicateSummaryText = "Run a scan, then click 'Find Duplicates' to hash candidate files.";

            BuildNavigation();
            InitializeCommands();
            RefreshDrives();
            RefreshHistory();

            if (Drives.Count > 0)
            {
                TargetScanPath = Drives[0].RootPath;
            }

            _statusMessage = "Select a drive or folder to scan.";
            NavigateTo("Drives");
        }

        public ObservableCollection<DriveSummary> Drives { get; private set; }
        public ObservableCollection<NavItemViewModel> NavItems { get; private set; }
        public ObservableCollection<CategoryStat> CategoryStats { get; private set; }
        public ObservableCollection<ScannedFileItem> TopFiles { get; private set; }
        public ObservableCollection<FolderNode> TopFolders { get; private set; }
        public ObservableCollection<FolderTreeNodeViewModel> ExplorerTreeRoots { get; private set; }
        public ObservableCollection<SelectableRowItem> ExplorerChildrenRows { get; private set; }
        public ObservableCollection<SelectableRowItem> CurrentListRows { get; private set; }
        public ObservableCollection<DuplicateGroupViewModel> DuplicateGroups { get; private set; }
        public ObservableCollection<CleanupHistoryEntry> CleanupHistory { get; private set; }
        public ObservableCollection<ScanHistoryEntry> ScanHistory { get; private set; }
        public ObservableCollection<CleanupItemResult> LastCleanupResults { get; private set; }
        public ObservableCollection<ScanErrorEntry> ScanErrors { get; private set; }
        public List<string> SafetyFilterOptions { get; private set; }

        public RelayCommand NavigateCommand { get; private set; }
        public RelayCommand RefreshDrivesCommand { get; private set; }
        public RelayCommand BrowseFolderCommand { get; private set; }
        public RelayCommand ScanDriveCommand { get; private set; }
        public RelayCommand StartScanCommand { get; private set; }
        public RelayCommand CancelScanCommand { get; private set; }
        public RelayCommand RescanChangedCommand { get; private set; }
        public RelayCommand RescanSelectedFolderCommand { get; private set; }
        public RelayCommand ExportScanCommand { get; private set; }
        public RelayCommand FindDuplicatesCommand { get; private set; }
        public RelayCommand SelectDuplicateExtrasCommand { get; private set; }
        public RelayCommand TreemapDrillUpCommand { get; private set; }
        public RelayCommand TreemapResetCommand { get; private set; }
        public RelayCommand RescanHistoryEntryCommand { get; private set; }
        public RelayCommand SelectSafeInViewCommand { get; private set; }
        public RelayCommand SelectAllInViewCommand { get; private set; }
        public RelayCommand ClearSelectionCommand { get; private set; }
        public RelayCommand CleanSelectedCommand { get; private set; }
        public RelayCommand OpenInExplorerCommand { get; private set; }
        public RelayCommand OpenExplorerFolderCommand { get; private set; }
        public RelayCommand ExplorerUpCommand { get; private set; }
        public RelayCommand SaveSettingsCommand { get; private set; }
        public RelayCommand ResetRulesToDefaultCommand { get; private set; }
        public RelayCommand OpenRulesFileCommand { get; private set; }
        public RelayCommand ReloadRulesCommand { get; private set; }

        public RuleGroupEditorViewModel ProtectedPathsEditor { get; private set; }
        public RuleGroupEditorViewModel ProtectedExtensionsEditor { get; private set; }
        public RuleGroupEditorViewModel ApplicationPathsEditor { get; private set; }
        public RuleGroupEditorViewModel TempPathsEditor { get; private set; }
        public RuleGroupEditorViewModel TempExtensionsEditor { get; private set; }
        public RuleGroupEditorViewModel CachePathsEditor { get; private set; }
        public RuleGroupEditorViewModel CacheExtensionsEditor { get; private set; }
        public RuleGroupEditorViewModel LogPathsEditor { get; private set; }
        public RuleGroupEditorViewModel LogExtensionsEditor { get; private set; }
        public RuleGroupEditorViewModel DownloadPathsEditor { get; private set; }
        public RuleGroupEditorViewModel UserDocExtensionsEditor { get; private set; }

        public string ActivePageKey
        {
            get { return _activePageKey; }
            set
            {
                if (_activePageKey != value)
                {
                    _activePageKey = value;
                    OnPropertyChanged("ActivePageKey");
                    OnPropertyChanged("IsListPage");
                    OnPropertyChanged("ActivePageTitle");
                }
            }
        }

        public bool IsListPage
        {
            get
            {
                return _activePageKey == "LargeFiles"
                    || _activePageKey == "LargeFolders"
                    || _activePageKey == "Temporary"
                    || _activePageKey == "Cache"
                    || _activePageKey == "Logs"
                    || _activePageKey == "EmptyFolders"
                    || _activePageKey == "Protected";
            }
        }

        public string ActivePageTitle
        {
            get
            {
                for (int i = 0; i < NavItems.Count; i++)
                {
                    if (NavItems[i].Key == _activePageKey) return NavItems[i].Title;
                }
                return "Storage Cleaner";
            }
        }

        public string TargetScanPath
        {
            get { return _targetScanPath; }
            set
            {
                if (_targetScanPath != value)
                {
                    _targetScanPath = value;
                    OnPropertyChanged("TargetScanPath");
                }
            }
        }

        public bool IsScanning
        {
            get { return _isScanning; }
            set
            {
                if (_isScanning != value)
                {
                    _isScanning = value;
                    OnPropertyChanged("IsScanning");
                    OnPropertyChanged("CanStartScan");
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public bool IsCleaning
        {
            get { return _isCleaning; }
            set
            {
                if (_isCleaning != value)
                {
                    _isCleaning = value;
                    OnPropertyChanged("IsCleaning");
                    OnPropertyChanged("CanStartScan");
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public bool CanStartScan
        {
            get { return !_isScanning && !_isCleaning && !_isFindingDuplicates; }
        }

        public bool IsFindingDuplicates
        {
            get { return _isFindingDuplicates; }
            set
            {
                if (_isFindingDuplicates != value)
                {
                    _isFindingDuplicates = value;
                    OnPropertyChanged("IsFindingDuplicates");
                    OnPropertyChanged("CanStartScan");
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public FolderNode TreemapNode
        {
            get { return _treemapNode; }
            set
            {
                if (_treemapNode != value)
                {
                    _treemapNode = value;
                    OnPropertyChanged("TreemapNode");
                    OnPropertyChanged("TreemapPath");
                    OnPropertyChanged("CanTreemapDrillUp");
                }
            }
        }

        public string TreemapPath
        {
            get { return _treemapNode == null ? "Run a scan to view the storage treemap." : string.Format("{0}  ({1})", _treemapNode.FullPath, PathHelper.FormatBytes(_treemapNode.RecursiveSizeBytes)); }
        }

        public bool CanTreemapDrillUp
        {
            get { return _treemapNode != null && _treemapNode.Parent != null; }
        }

        public int DuplicateMinSizeMB
        {
            get { return _duplicateMinSizeMB; }
            set
            {
                _duplicateMinSizeMB = Math.Max(0, value);
                OnPropertyChanged("DuplicateMinSizeMB");
            }
        }

        public string DuplicateSummaryText
        {
            get { return _duplicateSummaryText; }
            set
            {
                _duplicateSummaryText = value;
                OnPropertyChanged("DuplicateSummaryText");
            }
        }

        public bool HasScanResult
        {
            get { return _currentScan != null; }
        }

        public string StatusMessage
        {
            get { return _statusMessage; }
            set
            {
                if (_statusMessage != value)
                {
                    _statusMessage = value;
                    OnPropertyChanged("StatusMessage");
                }
            }
        }

        public string ProgressPath
        {
            get { return _progressPath; }
            set
            {
                if (_progressPath != value)
                {
                    _progressPath = value;
                    OnPropertyChanged("ProgressPath");
                }
            }
        }

        public int ProgressFiles
        {
            get { return _progressFiles; }
            set { _progressFiles = value; OnPropertyChanged("ProgressFiles"); }
        }

        public int ProgressFolders
        {
            get { return _progressFolders; }
            set { _progressFolders = value; OnPropertyChanged("ProgressFolders"); }
        }

        public long ProgressBytes
        {
            get { return _progressBytes; }
            set { _progressBytes = value; OnPropertyChanged("ProgressBytes"); }
        }

        public int ProgressErrors
        {
            get { return _progressErrors; }
            set { _progressErrors = value; OnPropertyChanged("ProgressErrors"); }
        }

        public long TotalScannedBytes
        {
            get { return _currentScan == null ? 0L : _currentScan.TotalScannedBytes; }
        }

        public long TotalRecoverableBytes
        {
            get { return _currentScan == null ? 0L : _currentScan.TotalRecoverableBytes; }
        }

        public int TotalFilesCount
        {
            get { return _currentScan == null ? 0 : _currentScan.TotalFilesCount; }
        }

        public int TotalFoldersCount
        {
            get { return _currentScan == null ? 0 : _currentScan.TotalFoldersCount; }
        }

        public string ScanDurationText
        {
            get
            {
                if (_currentScan == null) return "-";
                return string.Format("{0:0.0}s", _currentScan.Duration.TotalSeconds);
            }
        }

        public string SearchQuery
        {
            get { return _searchQuery; }
            set
            {
                if (_searchQuery != value)
                {
                    _searchQuery = value;
                    OnPropertyChanged("SearchQuery");
                    RefreshActiveListView();
                }
            }
        }

        public string SelectedSafetyFilter
        {
            get { return _selectedSafetyFilter; }
            set
            {
                if (_selectedSafetyFilter != value)
                {
                    _selectedSafetyFilter = value;
                    OnPropertyChanged("SelectedSafetyFilter");
                    RefreshActiveListView();
                    PopulateExplorerChildren(_selectedTreeNode);
                }
            }
        }

        public string ListSummaryText
        {
            get { return _listSummaryText; }
            set
            {
                if (_listSummaryText != value)
                {
                    _listSummaryText = value;
                    OnPropertyChanged("ListSummaryText");
                }
            }
        }

        public FolderTreeNodeViewModel SelectedTreeNode
        {
            get { return _selectedTreeNode; }
            set
            {
                if (_selectedTreeNode != value)
                {
                    _selectedTreeNode = value;
                    OnPropertyChanged("SelectedTreeNode");
                    PopulateExplorerChildren(_selectedTreeNode);
                    RelayCommand.RaiseCanExecuteChanged();
                }
            }
        }

        public int SelectedCount
        {
            get { return _selectedCount; }
            set { _selectedCount = value; OnPropertyChanged("SelectedCount"); OnPropertyChanged("HasSelection"); }
        }

        public long SelectedTotalBytes
        {
            get { return _selectedTotalBytes; }
            set { _selectedTotalBytes = value; OnPropertyChanged("SelectedTotalBytes"); }
        }

        public double CleanupProgressValue
        {
            get { return _cleanupProgressValue; }
            set { _cleanupProgressValue = value; OnPropertyChanged("CleanupProgressValue"); }
        }

        public int CleanupProcessedCount
        {
            get { return _cleanupProcessedCount; }
            set { _cleanupProcessedCount = value; OnPropertyChanged("CleanupProcessedCount"); }
        }

        public int CleanupTotalCount
        {
            get { return _cleanupTotalCount; }
            set { _cleanupTotalCount = value; OnPropertyChanged("CleanupTotalCount"); }
        }

        public long CleanupReclaimedSoFar
        {
            get { return _cleanupReclaimedSoFar; }
            set { _cleanupReclaimedSoFar = value; OnPropertyChanged("CleanupReclaimedSoFar"); }
        }

        public string CleanupCurrentPath
        {
            get { return _cleanupCurrentPath; }
            set { _cleanupCurrentPath = value; OnPropertyChanged("CleanupCurrentPath"); }
        }

        public bool HasSelection
        {
            get { return _selectedCount > 0; }
        }

        public CleanupSummary LastCleanupSummary
        {
            get { return _lastCleanupSummary; }
            set
            {
                _lastCleanupSummary = value;
                OnPropertyChanged("LastCleanupSummary");
                OnPropertyChanged("HasCleanupSummary");
            }
        }

        public bool HasCleanupSummary
        {
            get { return _lastCleanupSummary != null; }
        }

        public int LargeFileThresholdMB
        {
            get { return _settings.LargeFileThresholdMB; }
            set { _settings.LargeFileThresholdMB = Math.Max(1, value); OnPropertyChanged("LargeFileThresholdMB"); }
        }

        public int LargeFolderThresholdMB
        {
            get { return _settings.LargeFolderThresholdMB; }
            set { _settings.LargeFolderThresholdMB = Math.Max(1, value); OnPropertyChanged("LargeFolderThresholdMB"); }
        }

        public int MaxWorkerThreads
        {
            get { return _settings.MaxWorkerThreads; }
            set { _settings.MaxWorkerThreads = Math.Max(1, Math.Min(8, value)); OnPropertyChanged("MaxWorkerThreads"); }
        }

        public bool ConfirmBeforeRecycleBin
        {
            get { return _settings.ConfirmBeforeRecycleBin; }
            set { _settings.ConfirmBeforeRecycleBin = value; OnPropertyChanged("ConfirmBeforeRecycleBin"); }
        }

        public bool SafeModeEnabled
        {
            get { return _settings.SafeModeEnabled; }
            set
            {
                if (_settings.SafeModeEnabled == value) return;

                if (!value)
                {
                    MessageBoxResult confirm = System.Windows.MessageBox.Show(
                        "WARNING: Turning OFF Safe Mode disables core deletion safeguards:\n\n" +
                        "• Protected system and application files/folders can be selected and deleted.\n" +
                        "• Deletions will PERMANENTLY delete files instead of sending them to the Windows Recycle Bin (cannot be undone).\n\n" +
                        "Are you sure you want to turn Safe Mode OFF?",
                        "Disable Safe Mode?",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (confirm != MessageBoxResult.Yes)
                    {
                        OnPropertyChanged("SafeModeEnabled");
                        return;
                    }
                }

                _settings.SafeModeEnabled = value;
                _historyStore.SaveSettings(_settings);
                ApplySafeModeToCurrentScan();
                OnPropertyChanged("SafeModeEnabled");
                OnPropertyChanged("CleanActionButtonText");
                OnPropertyChanged("SafeModeStatusTitle");
                OnPropertyChanged("SafeModeStatusDescription");

                StatusMessage = value
                    ? "Safe Mode enabled: deletions use Windows Recycle Bin and protected paths are locked."
                    : "WARNING: Safe Mode is OFF — deletions are permanent and protected paths are unlocked.";
            }
        }

        public string CleanActionButtonText
        {
            get { return SafeModeEnabled ? "Move to Recycle Bin" : "Delete Permanently"; }
        }

        public string SafeModeStatusTitle
        {
            get { return SafeModeEnabled ? "Safe Mode Active" : "Safe Mode OFF (Unsafe)"; }
        }

        public string SafeModeStatusDescription
        {
            get
            {
                return SafeModeEnabled
                    ? "Deletions use Windows Recycle Bin only. Protected system paths are locked."
                    : "Permanent deletion enabled. Protected system/app paths can be selected!";
            }
        }

        public string RulesFilePath
        {
            get { return _rulesFilePath; }
            set { _rulesFilePath = value; OnPropertyChanged("RulesFilePath"); }
        }

        private void BuildNavigation()
        {
            NavItems.Add(new NavItemViewModel { Key = "Dashboard", Title = "Dashboard", IconGlyph = "\uE80F" });
            NavItems.Add(new NavItemViewModel { Key = "Drives", Title = "Drives & Target", IconGlyph = "\uEDA2" });
            NavItems.Add(new NavItemViewModel { Key = "Explorer", Title = "Storage Explorer", IconGlyph = "\uE8B7" });
            NavItems.Add(new NavItemViewModel { Key = "Treemap", Title = "Treemap", IconGlyph = "\uE8A9" });
            NavItems.Add(new NavItemViewModel { Key = "LargeFiles", Title = "Large Files", IconGlyph = "\uE8A5" });
            NavItems.Add(new NavItemViewModel { Key = "LargeFolders", Title = "Large Folders", IconGlyph = "\uE8D5" });
            NavItems.Add(new NavItemViewModel { Key = "Temporary", Title = "Temporary Files", IconGlyph = "\uE74D" });
            NavItems.Add(new NavItemViewModel { Key = "Cache", Title = "Cache Files", IconGlyph = "\uE916" });
            NavItems.Add(new NavItemViewModel { Key = "Logs", Title = "Logs & Dumps", IconGlyph = "\uE9F9" });
            NavItems.Add(new NavItemViewModel { Key = "EmptyFolders", Title = "Empty Folders", IconGlyph = "\uE8B7" });
            NavItems.Add(new NavItemViewModel { Key = "Duplicates", Title = "Duplicates", IconGlyph = "\uE8C8" });
            NavItems.Add(new NavItemViewModel { Key = "Protected", Title = "Protected Files", IconGlyph = "\uE72E" });
            NavItems.Add(new NavItemViewModel { Key = "CleanupSummary", Title = "Cleanup Summary", IconGlyph = "\uE930" });
            NavItems.Add(new NavItemViewModel { Key = "History", Title = "History", IconGlyph = "\uE81C" });
            NavItems.Add(new NavItemViewModel { Key = "Settings", Title = "Settings & Rules", IconGlyph = "\uE713" });
        }

        private void InitializeCommands()
        {
            NavigateCommand = new RelayCommand(delegate(object param)
            {
                string key = param as string;
                if (!string.IsNullOrEmpty(key)) NavigateTo(key);
            });

            RefreshDrivesCommand = new RelayCommand(delegate(object p) { RefreshDrives(); });
            BrowseFolderCommand = new RelayCommand(delegate(object p) { BrowseForFolder(); }, delegate(object p) { return CanStartScan; });
            ScanDriveCommand = new RelayCommand(delegate(object param)
            {
                DriveSummary drv = param as DriveSummary;
                if (drv != null)
                {
                    TargetScanPath = drv.RootPath;
                    StartScanAsync();
                }
            }, delegate(object p) { return CanStartScan; });

            StartScanCommand = new RelayCommand(delegate(object p) { StartScanAsync(); },
                delegate(object p) { return CanStartScan && !string.IsNullOrWhiteSpace(TargetScanPath); });

            CancelScanCommand = new RelayCommand(delegate(object p)
            {
                if (_scanCts != null) _scanCts.Cancel();
            }, delegate(object p) { return IsScanning; });

            RescanChangedCommand = new RelayCommand(delegate(object p) { RescanChangedAsync(); },
                delegate(object p) { return CanStartScan && HasScanResult; });

            RescanSelectedFolderCommand = new RelayCommand(delegate(object p) { RescanSelectedFolderAsync(); },
                delegate(object p) { return CanStartScan && SelectedTreeNode != null && SelectedTreeNode.Node != null; });

            ExportScanCommand = new RelayCommand(delegate(object p) { ExportCurrentScan(); },
                delegate(object p) { return !IsScanning && HasScanResult; });

            FindDuplicatesCommand = new RelayCommand(delegate(object p) { FindDuplicatesAsync(); },
                delegate(object p) { return CanStartScan && HasScanResult; });

            SelectDuplicateExtrasCommand = new RelayCommand(delegate(object p) { SelectDuplicateExtras(); },
                delegate(object p) { return DuplicateGroups.Count > 0; });

            TreemapDrillUpCommand = new RelayCommand(delegate(object p)
            {
                if (TreemapNode != null && TreemapNode.Parent != null)
                {
                    TreemapNode = TreemapNode.Parent;
                }
            }, delegate(object p) { return CanTreemapDrillUp; });

            TreemapResetCommand = new RelayCommand(delegate(object p)
            {
                if (_currentScan != null) TreemapNode = _currentScan.RootFolder;
            }, delegate(object p) { return _currentScan != null && TreemapNode != _currentScan.RootFolder; });

            RescanHistoryEntryCommand = new RelayCommand(delegate(object param)
            {
                ScanHistoryEntry entry = param as ScanHistoryEntry;
                if (entry != null && !string.IsNullOrWhiteSpace(entry.ScanRoot))
                {
                    TargetScanPath = entry.ScanRoot;
                    StartScanAsync();
                }
            }, delegate(object p) { return CanStartScan; });

            SelectSafeInViewCommand = new RelayCommand(delegate(object p) { SelectInActiveView(true); });
            SelectAllInViewCommand = new RelayCommand(delegate(object p) { SelectInActiveView(false); });
            ClearSelectionCommand = new RelayCommand(delegate(object p) { ClearAllSelections(); });

            CleanSelectedCommand = new RelayCommand(delegate(object p) { ExecuteCleanupAsync(); },
                delegate(object p) { return !IsScanning && !IsCleaning && SelectedCount > 0; });

            OpenInExplorerCommand = new RelayCommand(delegate(object param)
            {
                string path = param as string;
                if (string.IsNullOrEmpty(path))
                {
                    SelectableRowItem row = param as SelectableRowItem;
                    if (row != null) path = row.FullPath;
                }
                if (string.IsNullOrEmpty(path))
                {
                    ScannedFileItem file = param as ScannedFileItem;
                    if (file != null) path = file.FullPath;
                }
                if (string.IsNullOrEmpty(path))
                {
                    FolderNode folder = param as FolderNode;
                    if (folder != null) path = folder.FullPath;
                }
                OpenPathInExplorer(path);
            });

            OpenExplorerFolderCommand = new RelayCommand(delegate(object param)
            {
                SelectableRowItem row = param as SelectableRowItem;
                if (row != null && row.IsFolder && row.SourceFolder != null)
                {
                    FolderNode folder = row.SourceFolder;
                    // Defer clearing DataGrid ItemsSource until after the button/row input event completes.
                    if (System.Windows.Application.Current != null && System.Windows.Application.Current.Dispatcher != null)
                    {
                        System.Windows.Application.Current.Dispatcher.BeginInvoke(new Action(delegate
                        {
                            OpenFolderInsideExplorer(folder);
                        }));
                    }
                    else
                    {
                        OpenFolderInsideExplorer(folder);
                    }
                }
            });

            ExplorerUpCommand = new RelayCommand(delegate(object p)
            {
                if (SelectedTreeNode != null && SelectedTreeNode.ParentVm != null)
                {
                    FolderTreeNodeViewModel parent = SelectedTreeNode.ParentVm;
                    SelectedTreeNode.IsTreeSelected = false;
                    parent.IsTreeSelected = true;
                    SelectedTreeNode = parent;
                }
            }, delegate(object p) { return SelectedTreeNode != null && SelectedTreeNode.ParentVm != null; });

            SaveSettingsCommand = new RelayCommand(delegate(object p) { SaveSettings(); });
            ResetRulesToDefaultCommand = new RelayCommand(delegate(object p) { ResetRulesToDefault(); });
            OpenRulesFileCommand = new RelayCommand(delegate(object p) { OpenRulesFile(); });
            ReloadRulesCommand = new RelayCommand(delegate(object p)
            {
                ReloadRulesInternal();
                StatusMessage = "Reloaded classification rules from " + RulesFilePath;
            });
        }

        private void InitializeRuleEditors()
        {
            ProtectedPathsEditor = new RuleGroupEditorViewModel(
                "Protected System Paths",
                "Folders that are always protected in Safe Mode (e.g. C:\\Windows).",
                @"e.g. C:\Windows",
                true,
                false);
            ProtectedExtensionsEditor = new RuleGroupEditorViewModel(
                "Protected System Extensions",
                "Executable/driver/library extensions treated as protected system files.",
                "e.g. .sys",
                false,
                true);
            ApplicationPathsEditor = new RuleGroupEditorViewModel(
                "Application Path Fragments",
                "Path fragments identifying installed applications.",
                @"e.g. \Program Files\",
                false,
                false);
            TempPathsEditor = new RuleGroupEditorViewModel(
                "Temporary Path Fragments",
                "Known temp folder fragments whose files are safe cleanup candidates.",
                @"e.g. \AppData\Local\Temp",
                false,
                false);
            TempExtensionsEditor = new RuleGroupEditorViewModel(
                "Temporary Extensions",
                "Temporary file extensions (safe inside temp folders, review required elsewhere).",
                "e.g. .tmp",
                false,
                true);
            CachePathsEditor = new RuleGroupEditorViewModel(
                "Cache Path Fragments",
                "Known browser and application cache directory fragments.",
                @"e.g. \GPUCache\",
                false,
                false);
            CacheExtensionsEditor = new RuleGroupEditorViewModel(
                "Cache Extensions",
                "Cache file extensions.",
                "e.g. .cache",
                false,
                true);
            LogPathsEditor = new RuleGroupEditorViewModel(
                "Log & Crash Dump Paths",
                "Known diagnostic log and crash dump folder fragments.",
                @"e.g. \CrashDumps\",
                false,
                false);
            LogExtensionsEditor = new RuleGroupEditorViewModel(
                "Log & Crash Dump Extensions",
                "Diagnostic log and dump file extensions.",
                "e.g. .log",
                false,
                true);
            DownloadPathsEditor = new RuleGroupEditorViewModel(
                "Download Path Fragments",
                "User downloads folder fragments (always marked Review Required).",
                @"e.g. \Downloads\",
                false,
                false);
            UserDocExtensionsEditor = new RuleGroupEditorViewModel(
                "User Document & Media Extensions",
                "Recognized personal files (always marked Review Required).",
                "e.g. .pdf",
                false,
                true);
        }

        private void PopulateRuleEditorsFromConfig(ClassificationRulesConfig cfg)
        {
            if (cfg == null) return;
            ProtectedPathsEditor.LoadFrom(cfg.ProtectedPaths);
            ProtectedExtensionsEditor.LoadFrom(cfg.ProtectedExtensions);
            ApplicationPathsEditor.LoadFrom(cfg.ApplicationPathFragments);
            TempPathsEditor.LoadFrom(cfg.TemporaryPathFragments);
            TempExtensionsEditor.LoadFrom(cfg.TemporaryExtensions);
            CachePathsEditor.LoadFrom(cfg.CachePathFragments);
            CacheExtensionsEditor.LoadFrom(cfg.CacheExtensions);
            LogPathsEditor.LoadFrom(cfg.LogPathFragments);
            LogExtensionsEditor.LoadFrom(cfg.LogExtensions);
            DownloadPathsEditor.LoadFrom(cfg.DownloadPathFragments);
            UserDocExtensionsEditor.LoadFrom(cfg.UserDocumentExtensions);
        }

        private void ReloadRulesInternal()
        {
            _rules = RulesConfigLoader.LoadOrDefault(_rulesFilePath);
            _rules.LargeFileThresholdMB = _settings.LargeFileThresholdMB;
            _rules.LargeFolderThresholdMB = _settings.LargeFolderThresholdMB;
            _rules.MaxWorkerThreads = _settings.MaxWorkerThreads;

            PopulateRuleEditorsFromConfig(_rules);

            _classifier = new ClassificationEngine(_rules);
            _scanner = new StorageScanner(_classifier);
            _cleanupEngine = new CleanupEngine(_classifier);
        }

        public void NavigateTo(string key)
        {
            ActivePageKey = key;
            for (int i = 0; i < NavItems.Count; i++)
            {
                NavItems[i].IsActive = string.Equals(NavItems[i].Key, key, StringComparison.OrdinalIgnoreCase);
            }

            if (IsListPage)
            {
                RefreshActiveListView();
            }
            else if (key == "History")
            {
                RefreshHistory();
            }
        }

        private void RefreshDrives()
        {
            Drives.Clear();
            List<DriveSummary> found = _driveService.GetAvailableDrives();
            for (int i = 0; i < found.Count; i++)
            {
                Drives.Add(found[i]);
            }
        }

        private void RefreshHistory()
        {
            CleanupHistory.Clear();
            List<CleanupHistoryEntry> entries = _historyStore.LoadHistory();
            for (int i = 0; i < entries.Count; i++)
            {
                CleanupHistory.Add(entries[i]);
            }

            ScanHistory.Clear();
            List<ScanHistoryEntry> scans = _historyStore.LoadScanHistory();
            for (int i = 0; i < scans.Count; i++)
            {
                ScanHistory.Add(scans[i]);
            }
        }

        private void BrowseForFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Select a drive or folder to analyze";
                if (!string.IsNullOrWhiteSpace(TargetScanPath) && Directory.Exists(TargetScanPath))
                {
                    dialog.SelectedPath = TargetScanPath;
                }
                if (dialog.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
                {
                    TargetScanPath = dialog.SelectedPath;
                    StartScanAsync();
                }
            }
        }

        private async void StartScanAsync()
        {
            await RunScanCoreAsync(TargetScanPath, true, null);
        }

        private async Task RunScanCoreAsync(string rootPath, bool navigateFromDrives, string statusPrefix)
        {
            if (IsScanning || IsCleaning || string.IsNullOrWhiteSpace(rootPath)) return;

            ReloadRulesInternal();
            IsScanning = true;
            ProgressFiles = 0;
            ProgressFolders = 0;
            ProgressBytes = 0;
            ProgressErrors = 0;
            ProgressPath = rootPath;
            StatusMessage = string.IsNullOrEmpty(statusPrefix)
                ? ("Scanning " + rootPath + "...")
                : (statusPrefix + " Running fresh rescan of " + rootPath + "...");

            _scanCts = new CancellationTokenSource();
            IProgress<ScanProgress> progress = new Progress<ScanProgress>(delegate(ScanProgress p)
            {
                ProgressFiles = p.FilesScanned;
                ProgressFolders = p.FoldersScanned;
                ProgressBytes = p.TotalBytesScanned;
                ProgressErrors = p.ErrorCount;
                ProgressPath = p.CurrentPath;
            });

            try
            {
                ScanResult result = await _scanner.ScanAsync(rootPath, progress, _scanCts.Token);
                ApplyScanResult(result);
                RecordScanHistory(result);
                string scanSummary = result.WasCancelled
                    ? string.Format("Scan cancelled after {0:N0} files ({1}).", result.TotalFilesCount, PathHelper.FormatBytes(result.TotalScannedBytes))
                    : string.Format("Scan complete in {0:0.0}s: {1:N0} files, {2:N0} folders ({3}).",
                        result.Duration.TotalSeconds,
                        result.TotalFilesCount,
                        result.TotalFoldersCount,
                        PathHelper.FormatBytes(result.TotalScannedBytes));

                StatusMessage = string.IsNullOrEmpty(statusPrefix)
                    ? scanSummary
                    : (statusPrefix + " " + scanSummary);

                if (navigateFromDrives && ActivePageKey == "Drives")
                {
                    NavigateTo("Dashboard");
                }
                else if (IsListPage)
                {
                    RefreshActiveListView();
                }
            }
            catch (Exception ex)
            {
                StatusMessage = "Scan failed: " + ex.Message;
                System.Windows.MessageBox.Show(ex.Message, "Scan Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (_scanCts != null)
                {
                    _scanCts.Dispose();
                    _scanCts = null;
                }
                IsScanning = false;
            }
        }

        public void LoadScanResult(ScanResult result)
        {
            if (result != null)
            {
                ApplyScanResult(result);
            }
        }

        private void ApplyScanResult(ScanResult result)
        {
            _currentScan = result;
            ApplySafeModeFlagsToTree(result.RootFolder, !SafeModeEnabled);
            for (int i = 0; i < result.AllFiles.Count; i++)
            {
                result.AllFiles[i].AllowProtectedSelection = !SafeModeEnabled;
            }
            for (int i = 0; i < result.EmptyFolders.Count; i++)
            {
                result.EmptyFolders[i].AllowProtectedSelection = !SafeModeEnabled;
            }

            CategoryStats.Clear();
            for (int i = 0; i < result.CategoryStats.Count; i++)
            {
                CategoryStats.Add(result.CategoryStats[i]);
            }

            TopFiles.Clear();
            for (int i = 0; i < Math.Min(10, result.AllFiles.Count); i++)
            {
                TopFiles.Add(result.AllFiles[i]);
            }

            TopFolders.Clear();
            for (int i = 0; i < Math.Min(10, result.LargeFolders.Count); i++)
            {
                TopFolders.Add(result.LargeFolders[i]);
            }

            ExplorerTreeRoots.Clear();
            if (result.RootFolder != null)
            {
                FolderTreeNodeViewModel rootVm = new FolderTreeNodeViewModel(result.RootFolder, RecalculateSelectionMetrics);
                rootVm.IsExpanded = true;
                rootVm.IsTreeSelected = true;
                ExplorerTreeRoots.Add(rootVm);
                SelectedTreeNode = rootVm;
                TreemapNode = result.RootFolder;
            }

            DuplicateGroups.Clear();
            DuplicateSummaryText = "Click 'Find Duplicates' to hash candidate files from the current scan.";

            ScanErrors.Clear();
            for (int i = 0; i < Math.Min(200, result.Errors.Count); i++)
            {
                ScanErrors.Add(result.Errors[i]);
            }

            UpdateNavBadges();
            OnPropertyChanged("HasScanResult");
            OnPropertyChanged("TotalScannedBytes");
            OnPropertyChanged("TotalRecoverableBytes");
            OnPropertyChanged("TotalFilesCount");
            OnPropertyChanged("TotalFoldersCount");
            OnPropertyChanged("ScanDurationText");
            RecalculateSelectionMetrics();
        }

        private void UpdateNavBadges()
        {
            if (_currentScan == null) return;

            SetBadge("LargeFiles", _currentScan.LargeFiles.Count);
            SetBadge("LargeFolders", _currentScan.LargeFolders.Count);
            SetBadge("Temporary", _currentScan.AllFiles.Count(delegate(ScannedFileItem f) { return f.Category == FileCategory.Temporary; }));
            SetBadge("Cache", _currentScan.AllFiles.Count(delegate(ScannedFileItem f) { return f.Category == FileCategory.Cache; }));
            SetBadge("Logs", _currentScan.AllFiles.Count(delegate(ScannedFileItem f) { return f.Category == FileCategory.Logs; }));
            SetBadge("EmptyFolders", _currentScan.EmptyFolders.Count);
            SetBadge("Duplicates", DuplicateGroups.Count);
            SetBadge("Protected", _currentScan.AllFiles.Count(delegate(ScannedFileItem f) { return f.Safety == SafetyLevel.Protected; }));
        }

        private void SetBadge(string key, int count)
        {
            for (int i = 0; i < NavItems.Count; i++)
            {
                if (NavItems[i].Key == key)
                {
                    NavItems[i].BadgeText = count > 0 ? count.ToString("N0") : string.Empty;
                    return;
                }
            }
        }

        private void PopulateExplorerChildren(FolderTreeNodeViewModel treeNode)
        {
            ExplorerChildrenRows.Clear();
            if (treeNode == null || treeNode.IsPlaceholder || treeNode.Node == null) return;

            const int MaxExplorerRows = 5000;
            int added = 0;

            for (int i = 0; i < treeNode.Node.SubFolders.Count && added < MaxExplorerRows; i++)
            {
                FolderNode sub = treeNode.Node.SubFolders[i];
                if (MatchesSafetyFilter(sub.Safety))
                {
                    ExplorerChildrenRows.Add(new SelectableRowItem(sub, RecalculateSelectionMetrics));
                    added++;
                }
            }
            for (int i = 0; i < treeNode.Node.Files.Count && added < MaxExplorerRows; i++)
            {
                ScannedFileItem file = treeNode.Node.Files[i];
                if (MatchesSafetyFilter(file.Safety))
                {
                    ExplorerChildrenRows.Add(new SelectableRowItem(file, RecalculateSelectionMetrics));
                    added++;
                }
            }
        }

        private bool MatchesSafetyFilter(SafetyLevel safety)
        {
            if (_selectedSafetyFilter == "Safe Candidate" && safety != SafetyLevel.SafeCandidate) return false;
            if (_selectedSafetyFilter == "Review Required" && safety != SafetyLevel.ReviewRequired) return false;
            if (_selectedSafetyFilter == "Protected" && safety != SafetyLevel.Protected) return false;
            return true;
        }

        private void RefreshActiveListView()
        {
            CurrentListRows.Clear();
            if (_currentScan == null)
            {
                ListSummaryText = "Run a scan first to inspect items.";
                return;
            }

            List<SelectableRowItem> matched = new List<SelectableRowItem>();

            if (_activePageKey == "LargeFolders")
            {
                for (int i = 0; i < _currentScan.LargeFolders.Count; i++)
                {
                    FolderNode folder = _currentScan.LargeFolders[i];
                    if (MatchesFilter(folder.Name, folder.FullPath, folder.Safety))
                    {
                        matched.Add(new SelectableRowItem(folder, RecalculateSelectionMetrics));
                    }
                }
            }
            else if (_activePageKey == "EmptyFolders")
            {
                for (int i = 0; i < _currentScan.EmptyFolders.Count; i++)
                {
                    ScannedFileItem ef = _currentScan.EmptyFolders[i];
                    if (MatchesFilter(ef.Name, ef.FullPath, ef.Safety))
                    {
                        matched.Add(new SelectableRowItem(ef, RecalculateSelectionMetrics));
                    }
                }
            }
            else
            {
                List<ScannedFileItem> sourceList = (_activePageKey == "LargeFiles")
                    ? _currentScan.LargeFiles
                    : _currentScan.AllFiles;

                for (int i = 0; i < sourceList.Count; i++)
                {
                    ScannedFileItem f = sourceList[i];
                    if (!MatchesCategoryPage(f)) continue;
                    if (!MatchesFilter(f.Name, f.FullPath, f.Safety)) continue;
                    matched.Add(new SelectableRowItem(f, RecalculateSelectionMetrics));
                }
            }

            int totalMatched = matched.Count;
            int showCount = Math.Min(MaxTableRows, totalMatched);
            long totalSize = 0L;
            for (int i = 0; i < totalMatched; i++)
            {
                totalSize += matched[i].SizeBytes;
                if (i < showCount)
                {
                    CurrentListRows.Add(matched[i]);
                }
            }

            ListSummaryText = totalMatched > MaxTableRows
                ? string.Format("Showing top {0:N0} of {1:N0} items ({2})", showCount, totalMatched, PathHelper.FormatBytes(totalSize))
                : string.Format("{0:N0} items ({1})", totalMatched, PathHelper.FormatBytes(totalSize));
        }

        private bool MatchesCategoryPage(ScannedFileItem f)
        {
            if (_activePageKey == "LargeFiles") return true;
            if (_activePageKey == "Temporary") return f.Category == FileCategory.Temporary;
            if (_activePageKey == "Cache") return f.Category == FileCategory.Cache;
            if (_activePageKey == "Logs") return f.Category == FileCategory.Logs;
            if (_activePageKey == "Protected") return f.Safety == SafetyLevel.Protected;
            return true;
        }

        private bool MatchesFilter(string name, string fullPath, SafetyLevel safety)
        {
            if (!MatchesSafetyFilter(safety)) return false;

            if (!string.IsNullOrWhiteSpace(_searchQuery))
            {
                string q = _searchQuery.Trim();
                bool nameHit = !string.IsNullOrEmpty(name) && name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                bool pathHit = !string.IsNullOrEmpty(fullPath) && fullPath.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!nameHit && !pathHit) return false;
            }

            return true;
        }

        private void SelectInActiveView(bool safeOnly)
        {
            ObservableCollection<SelectableRowItem> rows = (_activePageKey == "Explorer")
                ? ExplorerChildrenRows
                : CurrentListRows;

            for (int i = 0; i < rows.Count; i++)
            {
                SelectableRowItem row = rows[i];
                if (!row.CanSelect) continue;
                if (!safeOnly || row.Safety == SafetyLevel.SafeCandidate)
                {
                    row.SetSelectedSilent(true);
                }
            }
            RecalculateSelectionMetrics();
        }

        private void ClearAllSelections()
        {
            if (_currentScan != null)
            {
                for (int i = 0; i < _currentScan.AllFiles.Count; i++)
                {
                    _currentScan.AllFiles[i].IsSelected = false;
                }
                for (int i = 0; i < _currentScan.EmptyFolders.Count; i++)
                {
                    _currentScan.EmptyFolders[i].IsSelected = false;
                }
                ClearFolderSelections(_currentScan.RootFolder);
            }

            for (int i = 0; i < CurrentListRows.Count; i++)
            {
                CurrentListRows[i].SetSelectedSilent(false);
            }
            for (int i = 0; i < ExplorerChildrenRows.Count; i++)
            {
                ExplorerChildrenRows[i].SetSelectedSilent(false);
            }
            RecalculateSelectionMetrics();
        }

        private void ClearFolderSelections(FolderNode folder)
        {
            if (folder == null) return;
            folder.IsSelected = false;
            for (int i = 0; i < folder.SubFolders.Count; i++)
            {
                ClearFolderSelections(folder.SubFolders[i]);
            }
        }

        private List<CleanupCandidateSnapshot> CollectSelectedCandidates()
        {
            Dictionary<string, CleanupCandidateSnapshot> map = new Dictionary<string, CleanupCandidateSnapshot>(StringComparer.OrdinalIgnoreCase);
            if (_currentScan == null) return new List<CleanupCandidateSnapshot>();

            CollectSelectedFolders(_currentScan.RootFolder, map);

            for (int i = 0; i < _currentScan.EmptyFolders.Count; i++)
            {
                ScannedFileItem ef = _currentScan.EmptyFolders[i];
                if (ef.IsSelected && ef.CanSelect && !map.ContainsKey(ef.FullPath))
                {
                    map[ef.FullPath] = new CleanupCandidateSnapshot
                    {
                        FullPath = ef.FullPath,
                        IsFolder = true,
                        ExpectedSizeBytes = 0L,
                        ExpectedModifiedUtc = DateTime.MinValue,
                        Safety = ef.Safety,
                        Category = ef.Category
                    };
                }
            }

            for (int i = 0; i < _currentScan.AllFiles.Count; i++)
            {
                ScannedFileItem f = _currentScan.AllFiles[i];
                if (f.IsSelected && f.CanSelect && !map.ContainsKey(f.FullPath))
                {
                    map[f.FullPath] = new CleanupCandidateSnapshot
                    {
                        FullPath = f.FullPath,
                        IsFolder = false,
                        ExpectedSizeBytes = f.SizeBytes,
                        ExpectedModifiedUtc = f.ModifiedUtc,
                        Safety = f.Safety,
                        Category = f.Category
                    };
                }
            }

            return map.Values.ToList();
        }

        private void CollectSelectedFolders(FolderNode node, Dictionary<string, CleanupCandidateSnapshot> map)
        {
            if (node == null) return;
            if (node.Parent != null && node.IsSelected && node.CanSelect)
            {
                map[node.FullPath] = new CleanupCandidateSnapshot
                {
                    FullPath = node.FullPath,
                    IsFolder = true,
                    ExpectedSizeBytes = node.RecursiveSizeBytes,
                    ExpectedModifiedUtc = DateTime.MinValue,
                    Safety = node.Safety,
                    Category = FileCategory.Unknown
                };
                return;
            }
            for (int i = 0; i < node.SubFolders.Count; i++)
            {
                CollectSelectedFolders(node.SubFolders[i], map);
            }
        }

        private void RecalculateSelectionMetrics()
        {
            List<CleanupCandidateSnapshot> selected = CollectSelectedCandidates();
            long bytes = 0L;
            for (int i = 0; i < selected.Count; i++)
            {
                bytes += selected[i].ExpectedSizeBytes;
            }
            SelectedCount = selected.Count;
            SelectedTotalBytes = bytes;
            RelayCommand.RaiseCanExecuteChanged();
        }

        private async void ExecuteCleanupAsync()
        {
            if (IsScanning || IsCleaning) return;

            List<CleanupCandidateSnapshot> candidates = CollectSelectedCandidates();
            if (candidates.Count == 0) return;

            long totalSelectedBytes = 0L;
            for (int i = 0; i < candidates.Count; i++)
            {
                totalSelectedBytes += candidates[i].ExpectedSizeBytes;
            }

            if (ConfirmBeforeRecycleBin || !SafeModeEnabled)
            {
                string prompt = SafeModeEnabled
                    ? string.Format(
                        "Move {0:N0} selected item(s) ({1}) to the Windows Recycle Bin?\n\nProtected system and application items remain blocked automatically.",
                        candidates.Count,
                        PathHelper.FormatBytes(totalSelectedBytes))
                    : string.Format(
                        "WARNING: Safe Mode is OFF!\n\nPERMANENTLY DELETE {0:N0} selected item(s) ({1})?\nThis bypasses the Windows Recycle Bin and CANNOT be undone.",
                        candidates.Count,
                        PathHelper.FormatBytes(totalSelectedBytes));

                MessageBoxResult answer = System.Windows.MessageBox.Show(
                    prompt,
                    SafeModeEnabled ? "Confirm Safe Cleanup" : "Confirm Permanent Deletion",
                    MessageBoxButton.YesNo,
                    SafeModeEnabled ? MessageBoxImage.Question : MessageBoxImage.Warning);

                if (answer != MessageBoxResult.Yes)
                {
                    return;
                }
            }

            IsCleaning = true;
            CleanupTotalCount = candidates.Count;
            CleanupProcessedCount = 0;
            CleanupProgressValue = 0.0;
            CleanupReclaimedSoFar = 0L;
            CleanupCurrentPath = candidates[0].FullPath;
            StatusMessage = SafeModeEnabled
                ? "Moving selected items to Recycle Bin..."
                : "Permanently deleting selected items...";

            IProgress<CleanupProgress> cleanupProgress = new Progress<CleanupProgress>(delegate(CleanupProgress p)
            {
                CleanupProcessedCount = p.ProcessedCount;
                CleanupTotalCount = p.TotalCount;
                CleanupProgressValue = p.PercentComplete;
                CleanupReclaimedSoFar = p.ReclaimedBytes;
                CleanupCurrentPath = p.CurrentPath;
            });

            string scanRootToRescan = _currentScan != null ? _currentScan.RootPath : TargetScanPath;
            string cleanupStatusSummary = null;
            bool shouldRescan = false;

            try
            {
                bool safeMode = SafeModeEnabled;
                CleanupSummary summary = await Task.Run(delegate
                {
                    return _cleanupEngine.DeleteItems(candidates, cleanupProgress, safeMode);
                });

                LastCleanupSummary = summary;
                LastCleanupResults.Clear();
                for (int i = 0; i < summary.Results.Count; i++)
                {
                    LastCleanupResults.Add(summary.Results[i]);
                }

                CleanupHistoryEntry historyEntry = new CleanupHistoryEntry
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ExecutedUtc = summary.ExecutedUtc,
                    ScanRoot = scanRootToRescan,
                    DeletedCount = summary.SucceededCount,
                    FailedCount = summary.FailedCount,
                    ReclaimedBytes = summary.ReclaimedBytes
                };
                for (int i = 0; i < summary.Results.Count && historyEntry.DeletedPathsSample.Count < 10; i++)
                {
                    if (summary.Results[i].Succeeded)
                    {
                        historyEntry.DeletedPathsSample.Add(summary.Results[i].FullPath);
                    }
                }
                _historyStore.AppendHistory(historyEntry);
                RefreshHistory();
                RefreshDrives();

                cleanupStatusSummary = string.Format(
                    "Cleanup finished: {0:N0} moved to Recycle Bin ({1} reclaimed), {2:N0} failed/blocked.",
                    summary.SucceededCount,
                    PathHelper.FormatBytes(summary.ReclaimedBytes),
                    summary.FailedCount);
                StatusMessage = cleanupStatusSummary;

                RemoveSucceededItemsFromScan(summary);
                ClearAllSelections();
                NavigateTo("CleanupSummary");

                shouldRescan = summary.SucceededCount > 0 && !string.IsNullOrWhiteSpace(scanRootToRescan);
            }
            catch (Exception ex)
            {
                StatusMessage = "Cleanup failed: " + ex.Message;
                System.Windows.MessageBox.Show(ex.Message, "Cleanup Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                IsCleaning = false;
            }

            if (shouldRescan)
            {
                await RunScanCoreAsync(scanRootToRescan, false, cleanupStatusSummary);
            }
        }

        private void RemoveSucceededItemsFromScan(CleanupSummary summary)
        {
            if (_currentScan == null || summary == null) return;

            HashSet<string> deletedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> deletedFolders = new List<string>();

            for (int i = 0; i < summary.Results.Count; i++)
            {
                CleanupItemResult r = summary.Results[i];
                if (!r.Succeeded) continue;
                if (r.IsFolder) deletedFolders.Add(r.FullPath);
                else deletedFiles.Add(r.FullPath);
            }

            if (deletedFiles.Count == 0 && deletedFolders.Count == 0) return;

            Func<string, bool> isRemoved = delegate(string path)
            {
                if (deletedFiles.Contains(path)) return true;
                for (int d = 0; d < deletedFolders.Count; d++)
                {
                    if (PathHelper.IsSubPathOrEqual(path, deletedFolders[d])) return true;
                }
                return false;
            };

            _currentScan.AllFiles.RemoveAll(delegate(ScannedFileItem f) { return isRemoved(f.FullPath); });
            _currentScan.LargeFiles.RemoveAll(delegate(ScannedFileItem f) { return isRemoved(f.FullPath); });
            _currentScan.EmptyFolders.RemoveAll(delegate(ScannedFileItem f) { return isRemoved(f.FullPath); });
            _currentScan.LargeFolders.RemoveAll(delegate(FolderNode f) { return isRemoved(f.FullPath); });

            long recoverable = 0L;
            for (int i = 0; i < _currentScan.AllFiles.Count; i++)
            {
                if (_currentScan.AllFiles[i].Safety == SafetyLevel.SafeCandidate)
                {
                    recoverable += _currentScan.AllFiles[i].SizeBytes;
                }
            }
            _currentScan.TotalRecoverableBytes = recoverable;
            UpdateNavBadges();
            OnPropertyChanged("TotalRecoverableBytes");
        }

        private void OpenFolderInsideExplorer(FolderNode targetFolder)
        {
            if (targetFolder == null) return;

            FolderTreeNodeViewModel parentVm = SelectedTreeNode;
            if (parentVm == null || parentVm.IsPlaceholder)
            {
                parentVm = ExplorerTreeRoots.Count > 0 ? ExplorerTreeRoots[0] : null;
            }
            if (parentVm == null) return;

            parentVm.LoadChildren();
            parentVm.IsExpanded = true;

            for (int i = 0; i < parentVm.Children.Count; i++)
            {
                FolderTreeNodeViewModel childVm = parentVm.Children[i];
                if (childVm != null && !childVm.IsPlaceholder && childVm.Node == targetFolder)
                {
                    parentVm.IsTreeSelected = false;
                    childVm.IsExpanded = true;
                    childVm.IsTreeSelected = true;
                    SelectedTreeNode = childVm;
                    return;
                }
            }
        }

        private void OpenPathInExplorer(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                if (File.Exists(path))
                {
                    Process.Start("explorer.exe", string.Format("/select,\"{0}\"", path));
                }
                else if (Directory.Exists(path))
                {
                    Process.Start("explorer.exe", string.Format("\"{0}\"", path));
                }
                else
                {
                    string parent = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(parent) && Directory.Exists(parent))
                    {
                        Process.Start("explorer.exe", string.Format("\"{0}\"", parent));
                    }
                }
            }
            catch (Exception ex)
            {
                StatusMessage = "Unable to open Explorer: " + ex.Message;
            }
        }

        private void SaveSettings()
        {
            ClassificationRulesConfig updatedRules = new ClassificationRulesConfig
            {
                Version = _rules != null ? _rules.Version : "1.0",
                LargeFileThresholdMB = _settings.LargeFileThresholdMB,
                LargeFolderThresholdMB = _settings.LargeFolderThresholdMB,
                MaxWorkerThreads = _settings.MaxWorkerThreads,
                ProtectedPaths = ProtectedPathsEditor.ToList(),
                ProtectedExtensions = ProtectedExtensionsEditor.ToList(),
                ApplicationPathFragments = ApplicationPathsEditor.ToList(),
                TemporaryPathFragments = TempPathsEditor.ToList(),
                TemporaryExtensions = TempExtensionsEditor.ToList(),
                CachePathFragments = CachePathsEditor.ToList(),
                CacheExtensions = CacheExtensionsEditor.ToList(),
                LogPathFragments = LogPathsEditor.ToList(),
                LogExtensions = LogExtensionsEditor.ToList(),
                DownloadPathFragments = DownloadPathsEditor.ToList(),
                UserDocumentExtensions = UserDocExtensionsEditor.ToList()
            };

            string savedPath = RulesConfigLoader.Save(updatedRules, _rulesFilePath);
            RulesFilePath = savedPath;
            _settings.RulesFilePath = savedPath;
            _historyStore.SaveSettings(_settings);
            ReloadRulesInternal();
            StatusMessage = "Settings & classification rules saved.";
        }

        private void ResetRulesToDefault()
        {
            MessageBoxResult confirm = System.Windows.MessageBox.Show(
                "Reset all classification rules to their built-in defaults?",
                "Reset Rules",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            ClassificationRulesConfig defaults = RulesConfigLoader.CreateDefault();
            PopulateRuleEditorsFromConfig(defaults);
            StatusMessage = "Rule editors reset to defaults. Click 'Save Settings & Rules' to apply.";
        }

        private void ApplySafeModeToCurrentScan()
        {
            bool allowProtected = !SafeModeEnabled;
            if (_currentScan != null)
            {
                ApplySafeModeFlagsToTree(_currentScan.RootFolder, allowProtected);
                for (int i = 0; i < _currentScan.AllFiles.Count; i++)
                {
                    ScannedFileItem f = _currentScan.AllFiles[i];
                    f.AllowProtectedSelection = allowProtected;
                    if (!allowProtected && f.Safety == SafetyLevel.Protected)
                    {
                        f.IsSelected = false;
                    }
                }
                for (int i = 0; i < _currentScan.EmptyFolders.Count; i++)
                {
                    ScannedFileItem ef = _currentScan.EmptyFolders[i];
                    ef.AllowProtectedSelection = allowProtected;
                    if (!allowProtected && ef.Safety == SafetyLevel.Protected)
                    {
                        ef.IsSelected = false;
                    }
                }
            }

            for (int i = 0; i < CurrentListRows.Count; i++)
            {
                CurrentListRows[i].RefreshCanSelect();
            }
            for (int i = 0; i < ExplorerChildrenRows.Count; i++)
            {
                ExplorerChildrenRows[i].RefreshCanSelect();
            }
            RefreshTreeCanSelect(ExplorerTreeRoots);
            RecalculateSelectionMetrics();
        }

        private static void ApplySafeModeFlagsToTree(FolderNode node, bool allowProtected)
        {
            if (node == null) return;
            node.AllowProtectedSelection = allowProtected;
            if (!allowProtected && node.Safety == SafetyLevel.Protected)
            {
                node.IsSelected = false;
            }
            for (int i = 0; i < node.SubFolders.Count; i++)
            {
                ApplySafeModeFlagsToTree(node.SubFolders[i], allowProtected);
            }
        }

        private static void RefreshTreeCanSelect(ObservableCollection<FolderTreeNodeViewModel> nodes)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                FolderTreeNodeViewModel n = nodes[i];
                if (n == null || n.IsPlaceholder) continue;
                n.RefreshCanSelect();
                if (n.IsChildrenLoaded)
                {
                    RefreshTreeCanSelect(n.Children);
                }
            }
        }

        private void OpenRulesFile()
        {
            try
            {
                if (File.Exists(_rulesFilePath))
                {
                    Process.Start("notepad.exe", string.Format("\"{0}\"", _rulesFilePath));
                }
                else
                {
                    System.Windows.MessageBox.Show("Rules file not found at: " + _rulesFilePath, "Rules File", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                StatusMessage = "Could not open rules file: " + ex.Message;
            }
        }

        private void RecordScanHistory(ScanResult result)
        {
            if (result == null) return;
            _historyStore.AppendScanHistory(new ScanHistoryEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                ScanRoot = result.RootPath,
                StartedUtc = result.StartedUtc,
                CompletedUtc = result.CompletedUtc,
                DurationSeconds = Math.Round(result.Duration.TotalSeconds, 2),
                TotalFilesCount = result.TotalFilesCount,
                TotalFoldersCount = result.TotalFoldersCount,
                TotalScannedBytes = result.TotalScannedBytes,
                TotalRecoverableBytes = result.TotalRecoverableBytes,
                ErrorCount = result.Errors.Count,
                WasCancelled = result.WasCancelled
            });
            RefreshHistory();
        }

        private async void RescanChangedAsync()
        {
            if (IsScanning || IsCleaning || _currentScan == null) return;

            ReloadRulesInternal();
            IsScanning = true;
            StatusMessage = "Checking for modified directories...";
            _scanCts = new CancellationTokenSource();

            IProgress<ScanProgress> progress = new Progress<ScanProgress>(delegate(ScanProgress p)
            {
                ProgressFiles = p.FilesScanned;
                ProgressFolders = p.FoldersScanned;
                ProgressBytes = p.TotalBytesScanned;
                ProgressErrors = p.ErrorCount;
                ProgressPath = p.CurrentPath;
            });

            try
            {
                RescanReport report = await _scanner.RescanChangedDirectoriesAsync(_currentScan, progress, _scanCts.Token);
                if (report.ChangedDirectoriesRescanned > 0)
                {
                    ApplyScanResult(report.Result);
                    if (IsListPage) RefreshActiveListView();
                    StatusMessage = string.Format("Rescanned {0:N0} changed directory tree(s) in {1:0.0}s.",
                        report.ChangedDirectoriesRescanned, report.Result.Duration.TotalSeconds);
                }
                else
                {
                    StatusMessage = "No directory changes detected since the last scan.";
                }
            }
            catch (Exception ex)
            {
                StatusMessage = "Incremental rescan failed: " + ex.Message;
            }
            finally
            {
                if (_scanCts != null) { _scanCts.Dispose(); _scanCts = null; }
                IsScanning = false;
            }
        }

        private async void RescanSelectedFolderAsync()
        {
            if (IsScanning || IsCleaning || _currentScan == null || SelectedTreeNode == null || SelectedTreeNode.Node == null) return;

            FolderNode target = SelectedTreeNode.Node;
            ReloadRulesInternal();
            IsScanning = true;
            StatusMessage = "Rescanning folder " + target.FullPath + "...";
            _scanCts = new CancellationTokenSource();

            IProgress<ScanProgress> progress = new Progress<ScanProgress>(delegate(ScanProgress p)
            {
                ProgressFiles = p.FilesScanned;
                ProgressFolders = p.FoldersScanned;
                ProgressBytes = p.TotalBytesScanned;
                ProgressPath = p.CurrentPath;
            });

            try
            {
                ScanResult updated = await _scanner.RescanFolderAsync(_currentScan, target, progress, _scanCts.Token);
                ApplyScanResult(updated);
                StatusMessage = string.Format("Rescanned folder {0} in {1:0.0}s.", target.FullPath, updated.Duration.TotalSeconds);
            }
            catch (Exception ex)
            {
                StatusMessage = "Folder rescan failed: " + ex.Message;
            }
            finally
            {
                if (_scanCts != null) { _scanCts.Dispose(); _scanCts = null; }
                IsScanning = false;
            }
        }

        private void ExportCurrentScan()
        {
            if (_currentScan == null) return;

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "Export Scan Results";
                dlg.Filter = "CSV File (*.csv)|*.csv|JSON File (*.json)|*.json";
                dlg.FileName = "storage-scan-" + DateTime.Now.ToString("yyyyMMdd-HHmm");

                if (dlg.ShowDialog() == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.FileName))
                {
                    try
                    {
                        if (dlg.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                        {
                            ScanExporter.ExportToJson(_currentScan, dlg.FileName);
                        }
                        else
                        {
                            ScanExporter.ExportToCsv(_currentScan, dlg.FileName);
                        }
                        StatusMessage = "Exported scan results to " + dlg.FileName;
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show("Export failed: " + ex.Message, "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        private async void FindDuplicatesAsync()
        {
            if (_currentScan == null || IsScanning || IsCleaning || IsFindingDuplicates) return;

            IsFindingDuplicates = true;
            DuplicateSummaryText = "Hashing size-matched candidates with SHA-256...";
            StatusMessage = "Scanning for duplicate files...";

            long minBytes = (long)_duplicateMinSizeMB * 1024L * 1024L;
            if (minBytes <= 0) minBytes = 1L;

            try
            {
                List<DuplicateGroup> found = await _duplicateDetector.FindDuplicatesAsync(_currentScan.AllFiles, minBytes, CancellationToken.None);
                DuplicateGroups.Clear();
                long totalWasted = 0L;
                for (int i = 0; i < found.Count; i++)
                {
                    totalWasted += found[i].WastedBytes;
                    DuplicateGroups.Add(new DuplicateGroupViewModel(found[i], RecalculateSelectionMetrics));
                }

                DuplicateSummaryText = found.Count == 0
                    ? "No duplicate files found above the minimum size threshold."
                    : string.Format("{0:N0} duplicate group(s) found · {1} potential space savings.", found.Count, PathHelper.FormatBytes(totalWasted));

                SetBadge("Duplicates", found.Count);
                StatusMessage = DuplicateSummaryText;
                RelayCommand.RaiseCanExecuteChanged();
            }
            catch (Exception ex)
            {
                DuplicateSummaryText = "Duplicate detection failed: " + ex.Message;
            }
            finally
            {
                IsFindingDuplicates = false;
            }
        }

        private void SelectDuplicateExtras()
        {
            for (int g = 0; g < DuplicateGroups.Count; g++)
            {
                DuplicateGroupViewModel group = DuplicateGroups[g];
                // Keep index 0 (oldest copy) unselected; select copies 1..N-1 for cleanup review.
                for (int i = 0; i < group.Files.Count; i++)
                {
                    group.Files[i].SetSelectedSilent(i > 0);
                }
            }
            RecalculateSelectionMetrics();
        }
    }
}
