using System;
using System.Collections.Generic;

namespace StorageCleaner.Core.Models
{
    public sealed class ClassificationRulesConfig
    {
        public ClassificationRulesConfig()
        {
            Version = "1.0";
            LargeFileThresholdMB = 100;
            LargeFolderThresholdMB = 500;
            MaxWorkerThreads = 4;
            ProtectedPaths = new List<string>();
            ProtectedExtensions = new List<string>();
            ApplicationPathFragments = new List<string>();
            TemporaryPathFragments = new List<string>();
            TemporaryExtensions = new List<string>();
            CachePathFragments = new List<string>();
            CacheExtensions = new List<string>();
            LogPathFragments = new List<string>();
            LogExtensions = new List<string>();
            DownloadPathFragments = new List<string>();
            UserDocumentExtensions = new List<string>();
        }

        public string Version { get; set; }
        public int LargeFileThresholdMB { get; set; }
        public int LargeFolderThresholdMB { get; set; }
        public int MaxWorkerThreads { get; set; }

        public List<string> ProtectedPaths { get; set; }
        public List<string> ProtectedExtensions { get; set; }
        public List<string> ApplicationPathFragments { get; set; }
        public List<string> TemporaryPathFragments { get; set; }
        public List<string> TemporaryExtensions { get; set; }
        public List<string> CachePathFragments { get; set; }
        public List<string> CacheExtensions { get; set; }
        public List<string> LogPathFragments { get; set; }
        public List<string> LogExtensions { get; set; }
        public List<string> DownloadPathFragments { get; set; }
        public List<string> UserDocumentExtensions { get; set; }
    }
}
