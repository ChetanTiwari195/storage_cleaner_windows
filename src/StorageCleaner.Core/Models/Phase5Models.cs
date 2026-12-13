using System;
using System.Collections.Generic;
using StorageCleaner.Core.Services;

namespace StorageCleaner.Core.Models
{
    public sealed class DuplicateGroup
    {
        public DuplicateGroup()
        {
            Files = new List<ScannedFileItem>();
        }

        public string Hash { get; set; }
        public long FileSizeBytes { get; set; }
        public List<ScannedFileItem> Files { get; set; }

        public int FileCount
        {
            get { return Files.Count; }
        }

        public long WastedBytes
        {
            get
            {
                if (Files.Count <= 1) return 0L;
                return FileSizeBytes * (long)(Files.Count - 1);
            }
        }

        public string SampleName
        {
            get { return Files.Count > 0 ? Files[0].Name : string.Empty; }
        }

        public string DisplayHeader
        {
            get
            {
                return string.Format("{0}  —  {1:N0} copies · {2} each · {3} wasted",
                    SampleName,
                    FileCount,
                    PathHelper.FormatBytes(FileSizeBytes),
                    PathHelper.FormatBytes(WastedBytes));
            }
        }
    }

    public sealed class ScanHistoryEntry
    {
        public string Id { get; set; }
        public string ScanRoot { get; set; }
        public DateTime StartedUtc { get; set; }
        public DateTime CompletedUtc { get; set; }
        public double DurationSeconds { get; set; }
        public int TotalFilesCount { get; set; }
        public int TotalFoldersCount { get; set; }
        public long TotalScannedBytes { get; set; }
        public long TotalRecoverableBytes { get; set; }
        public int ErrorCount { get; set; }
        public bool WasCancelled { get; set; }
    }
}
