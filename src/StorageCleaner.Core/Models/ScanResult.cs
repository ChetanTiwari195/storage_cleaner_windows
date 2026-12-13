using System;
using System.Collections.Generic;

namespace StorageCleaner.Core.Models
{
    public sealed class ScanProgress
    {
        public int FilesScanned { get; set; }
        public int FoldersScanned { get; set; }
        public long TotalBytesScanned { get; set; }
        public int ErrorCount { get; set; }
        public string CurrentPath { get; set; }
    }

    public sealed class CategoryStat
    {
        public FileCategory Category { get; set; }
        public string DisplayName { get; set; }
        public int ItemCount { get; set; }
        public long TotalBytes { get; set; }
        public double SharePercentage { get; set; }
        public SafetyLevel DefaultSafety { get; set; }
    }

    public sealed class ScanErrorEntry
    {
        public string Path { get; set; }
        public string Message { get; set; }
    }

    public sealed class ScanResult
    {
        public ScanResult()
        {
            AllFiles = new List<ScannedFileItem>();
            EmptyFolders = new List<ScannedFileItem>();
            LargeFiles = new List<ScannedFileItem>();
            LargeFolders = new List<FolderNode>();
            CategoryStats = new List<CategoryStat>();
            Errors = new List<ScanErrorEntry>();
        }

        public string RootPath { get; set; }
        public DateTime StartedUtc { get; set; }
        public DateTime CompletedUtc { get; set; }
        public TimeSpan Duration { get; set; }
        public bool WasCancelled { get; set; }

        public FolderNode RootFolder { get; set; }
        public List<ScannedFileItem> AllFiles { get; set; }
        public List<ScannedFileItem> EmptyFolders { get; set; }
        public List<ScannedFileItem> LargeFiles { get; set; }
        public List<FolderNode> LargeFolders { get; set; }
        public List<CategoryStat> CategoryStats { get; set; }
        public List<ScanErrorEntry> Errors { get; set; }

        public long TotalScannedBytes { get; set; }
        public long TotalRecoverableBytes { get; set; }
        public int TotalFilesCount { get; set; }
        public int TotalFoldersCount { get; set; }
    }
}
