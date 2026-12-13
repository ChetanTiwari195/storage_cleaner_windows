using System;

namespace StorageCleaner.Core.Models
{
    public sealed class DriveSummary
    {
        public string Name { get; set; }
        public string RootPath { get; set; }
        public string VolumeLabel { get; set; }
        public string DriveFormat { get; set; }
        public string DriveTypeName { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }

        public long UsedBytes
        {
            get { return Math.Max(0L, TotalBytes - FreeBytes); }
        }

        public double UsedPercentage
        {
            get
            {
                if (TotalBytes <= 0) return 0.0;
                return Math.Round((double)UsedBytes * 100.0 / (double)TotalBytes, 1);
            }
        }

        public string DisplayTitle
        {
            get
            {
                string label = string.IsNullOrEmpty(VolumeLabel) ? "Local Disk" : VolumeLabel;
                return string.Format("{0} ({1})", label, Name.TrimEnd('\\'));
            }
        }
    }
}
