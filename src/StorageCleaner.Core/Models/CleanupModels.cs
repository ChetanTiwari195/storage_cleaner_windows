using System;
using System.Collections.Generic;

namespace StorageCleaner.Core.Models
{
    public sealed class CleanupCandidateSnapshot
    {
        public string FullPath { get; set; }
        public bool IsFolder { get; set; }
        public long ExpectedSizeBytes { get; set; }
        public DateTime ExpectedModifiedUtc { get; set; }
        public SafetyLevel Safety { get; set; }
        public FileCategory Category { get; set; }
    }

    public sealed class CleanupItemResult
    {
        public string FullPath { get; set; }
        public bool IsFolder { get; set; }
        public long SizeBytes { get; set; }
        public bool Succeeded { get; set; }
        public string StatusMessage { get; set; }
        public FileCategory Category { get; set; }
    }

    public sealed class CleanupSummary
    {
        public CleanupSummary()
        {
            Results = new List<CleanupItemResult>();
        }

        public DateTime ExecutedUtc { get; set; }
        public int RequestedCount { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public int SkippedCount { get; set; }
        public long ReclaimedBytes { get; set; }
        public List<CleanupItemResult> Results { get; set; }
    }

    public sealed class CleanupHistoryEntry
    {
        public string Id { get; set; }
        public DateTime ExecutedUtc { get; set; }
        public string ScanRoot { get; set; }
        public int DeletedCount { get; set; }
        public int FailedCount { get; set; }
        public long ReclaimedBytes { get; set; }
        public List<string> DeletedPathsSample { get; set; }

        public CleanupHistoryEntry()
        {
            DeletedPathsSample = new List<string>();
        }
    }

    public sealed class AppSettings
    {
        public AppSettings()
        {
            LargeFileThresholdMB = 100;
            LargeFolderThresholdMB = 500;
            MaxWorkerThreads = 4;
            ConfirmBeforeRecycleBin = true;
            SafeModeEnabled = true;
            RulesFilePath = string.Empty;
        }

        public int LargeFileThresholdMB { get; set; }
        public int LargeFolderThresholdMB { get; set; }
        public int MaxWorkerThreads { get; set; }
        public bool ConfirmBeforeRecycleBin { get; set; }
        public bool SafeModeEnabled { get; set; }
        public string RulesFilePath { get; set; }
    }
}
