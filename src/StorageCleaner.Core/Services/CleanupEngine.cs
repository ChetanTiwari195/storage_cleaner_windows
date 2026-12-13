using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.VisualBasic.FileIO;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public sealed class CleanupProgress
    {
        public int ProcessedCount { get; set; }
        public int TotalCount { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public int SkippedCount { get; set; }
        public long ReclaimedBytes { get; set; }
        public string CurrentPath { get; set; }

        public double PercentComplete
        {
            get
            {
                if (TotalCount <= 0) return 0.0;
                return Math.Round((double)ProcessedCount * 100.0 / (double)TotalCount, 1);
            }
        }
    }

    public interface IRecycleBinDeleter
    {
        void MoveFileToRecycleBin(string fullPath);
        void MoveDirectoryToRecycleBin(string fullPath);
    }

    public interface IPermanentDeleter
    {
        void DeleteFilePermanently(string fullPath);
        void DeleteDirectoryPermanently(string fullPath);
    }

    public sealed class WindowsRecycleBinDeleter : IRecycleBinDeleter, IPermanentDeleter
    {
        public void MoveFileToRecycleBin(string fullPath)
        {
            FileSystem.DeleteFile(
                fullPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin,
                UICancelOption.ThrowException);
        }

        public void MoveDirectoryToRecycleBin(string fullPath)
        {
            FileSystem.DeleteDirectory(
                fullPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin,
                UICancelOption.ThrowException);
        }

        public void DeleteFilePermanently(string fullPath)
        {
            FileSystem.DeleteFile(
                fullPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.DeletePermanently,
                UICancelOption.ThrowException);
        }

        public void DeleteDirectoryPermanently(string fullPath)
        {
            FileSystem.DeleteDirectory(
                fullPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.DeletePermanently,
                UICancelOption.ThrowException);
        }
    }

    public sealed class CleanupEngine
    {
        private readonly ClassificationEngine _classifier;
        private readonly IRecycleBinDeleter _deleter;
        private readonly IPermanentDeleter _permanentDeleter;

        public CleanupEngine(ClassificationEngine classifier)
            : this(classifier, new WindowsRecycleBinDeleter())
        {
        }

        public CleanupEngine(ClassificationEngine classifier, IRecycleBinDeleter deleter)
        {
            _classifier = classifier ?? new ClassificationEngine(RulesConfigLoader.CreateDefault());
            _deleter = deleter ?? new WindowsRecycleBinDeleter();
            _permanentDeleter = _deleter as IPermanentDeleter;
        }

        public CleanupSummary MoveToRecycleBin(IList<CleanupCandidateSnapshot> candidates)
        {
            return DeleteItems(candidates, null, true);
        }

        public CleanupSummary MoveToRecycleBin(IList<CleanupCandidateSnapshot> candidates, IProgress<CleanupProgress> progress)
        {
            return DeleteItems(candidates, progress, true);
        }

        public CleanupSummary DeleteItems(IList<CleanupCandidateSnapshot> candidates, IProgress<CleanupProgress> progress, bool safeModeEnabled)
        {
            CleanupSummary summary = new CleanupSummary
            {
                ExecutedUtc = DateTime.UtcNow,
                RequestedCount = candidates == null ? 0 : candidates.Count
            };

            if (candidates == null || candidates.Count == 0)
            {
                return summary;
            }

            // Sort folders before files so we can avoid double-counting or double-deleting children of a selected folder.
            List<CleanupCandidateSnapshot> ordered = new List<CleanupCandidateSnapshot>(candidates);
            ordered.Sort(delegate(CleanupCandidateSnapshot a, CleanupCandidateSnapshot b)
            {
                int folderCmp = b.IsFolder.CompareTo(a.IsFolder);
                if (folderCmp != 0) return folderCmp;
                return string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
            });

            List<string> deletedFolders = new List<string>();
            int totalCount = ordered.Count;

            for (int i = 0; i < ordered.Count; i++)
            {
                CleanupCandidateSnapshot item = ordered[i];
                string itemPath = item != null ? item.FullPath : string.Empty;

                if (item == null || string.IsNullOrWhiteSpace(item.FullPath))
                {
                    summary.SkippedCount++;
                    ReportProgress(progress, i + 1, totalCount, summary, itemPath);
                    continue;
                }

                // Skip children if a parent folder was already moved to Recycle Bin in this batch.
                bool coveredByDeletedParent = false;
                for (int p = 0; p < deletedFolders.Count; p++)
                {
                    if (PathHelper.IsSubPathOrEqual(item.FullPath, deletedFolders[p]))
                    {
                        coveredByDeletedParent = true;
                        break;
                    }
                }
                if (coveredByDeletedParent)
                {
                    summary.SkippedCount++;
                    ReportProgress(progress, i + 1, totalCount, summary, item.FullPath);
                    continue;
                }

                ReportProgress(progress, i, totalCount, summary, item.FullPath);

                CleanupItemResult itemResult = ProcessSingleItem(item, safeModeEnabled);
                summary.Results.Add(itemResult);

                if (itemResult.Succeeded)
                {
                    summary.SucceededCount++;
                    summary.ReclaimedBytes += itemResult.SizeBytes;
                    if (item.IsFolder)
                    {
                        deletedFolders.Add(item.FullPath);
                    }
                }
                else
                {
                    summary.FailedCount++;
                }

                ReportProgress(progress, i + 1, totalCount, summary, item.FullPath);
            }

            return summary;
        }

        private static void ReportProgress(
            IProgress<CleanupProgress> progress,
            int processedCount,
            int totalCount,
            CleanupSummary summary,
            string currentPath)
        {
            if (progress == null) return;
            progress.Report(new CleanupProgress
            {
                ProcessedCount = processedCount,
                TotalCount = totalCount,
                SucceededCount = summary.SucceededCount,
                FailedCount = summary.FailedCount,
                SkippedCount = summary.SkippedCount,
                ReclaimedBytes = summary.ReclaimedBytes,
                CurrentPath = currentPath ?? string.Empty
            });
        }

        private CleanupItemResult ProcessSingleItem(CleanupCandidateSnapshot item, bool safeModeEnabled)
        {
            CleanupItemResult res = new CleanupItemResult
            {
                FullPath = item.FullPath,
                IsFolder = item.IsFolder,
                SizeBytes = item.ExpectedSizeBytes,
                Category = item.Category,
                Succeeded = false
            };

            // Never allow deleting an entire drive root (e.g. C:\) even with Safe Mode off.
            string normalized = PathHelper.NormalizePath(item.FullPath);
            if (normalized.Length <= 3)
            {
                res.StatusMessage = "Blocked: cannot delete a drive root.";
                return res;
            }

            // 1. Safety guard (enforced when Safe Mode is ON).
            if (safeModeEnabled)
            {
                if (item.Safety == SafetyLevel.Protected)
                {
                    res.StatusMessage = "Blocked: item is marked Protected.";
                    return res;
                }

                if (_classifier.IsProtectedFolder(item.FullPath))
                {
                    res.StatusMessage = "Blocked: path is inside a protected system or application folder.";
                    return res;
                }

                // Re-run file classification check to prevent stale tampering or bypass.
                if (!item.IsFolder)
                {
                    ScannedFileItem recheck = new ScannedFileItem
                    {
                        FullPath = item.FullPath,
                        Name = Path.GetFileName(item.FullPath),
                        Extension = Path.GetExtension(item.FullPath) ?? string.Empty
                    };
                    _classifier.ClassifyFile(recheck);
                    if (recheck.Safety == SafetyLevel.Protected)
                    {
                        res.StatusMessage = "Blocked: rule check identified file as Protected.";
                        return res;
                    }
                }
                else
                {
                    if (ContainsProtectedDescendant(item.FullPath))
                    {
                        res.StatusMessage = "Blocked: folder contains protected system or application files.";
                        return res;
                    }
                }
            }

            // 2. Verify item still exists.
            bool actualIsDir;
            if (!Win32Enumerator.EntryExists(item.FullPath, out actualIsDir))
            {
                res.StatusMessage = "Skipped: item no longer exists.";
                return res;
            }

            if (actualIsDir != item.IsFolder)
            {
                res.StatusMessage = "Skipped: item type changed since scan.";
                return res;
            }

            // 3. For files, verify size & timestamp haven't changed since scan, and check lock state.
            if (!item.IsFolder)
            {
                long actualSize;
                DateTime actualModified;
                if (!Win32Enumerator.TryGetFileMetadata(item.FullPath, out actualSize, out actualModified))
                {
                    res.StatusMessage = "Failed: unable to read current file metadata.";
                    return res;
                }

                if (actualSize != item.ExpectedSizeBytes ||
                    (item.ExpectedModifiedUtc != DateTime.MinValue &&
                     Math.Abs((actualModified - item.ExpectedModifiedUtc).TotalSeconds) > 2.0))
                {
                    res.StatusMessage = "Skipped: file was modified after the scan. Rescan before deleting.";
                    return res;
                }

                string lockError;
                if (IsFileLocked(item.FullPath, out lockError))
                {
                    res.StatusMessage = lockError;
                    return res;
                }

                res.SizeBytes = actualSize;
            }

            // 4. Delete via Windows Recycle Bin (Safe Mode ON) or permanently (Safe Mode OFF).
            try
            {
                if (!safeModeEnabled && _permanentDeleter != null)
                {
                    if (item.IsFolder)
                    {
                        _permanentDeleter.DeleteDirectoryPermanently(item.FullPath);
                    }
                    else
                    {
                        _permanentDeleter.DeleteFilePermanently(item.FullPath);
                    }

                    res.Succeeded = true;
                    res.StatusMessage = "Permanently deleted";
                    return res;
                }

                if (item.IsFolder)
                {
                    _deleter.MoveDirectoryToRecycleBin(item.FullPath);
                }
                else
                {
                    _deleter.MoveFileToRecycleBin(item.FullPath);
                }

                res.Succeeded = true;
                res.StatusMessage = "Moved to Recycle Bin";
                return res;
            }
            catch (OperationCanceledException)
            {
                res.StatusMessage = "Cancelled by user.";
                return res;
            }
            catch (UnauthorizedAccessException)
            {
                res.StatusMessage = "Permission denied.";
                return res;
            }
            catch (IOException ioEx)
            {
                res.StatusMessage = "I/O error: " + ioEx.Message;
                return res;
            }
            catch (Exception ex)
            {
                res.StatusMessage = "Failed: " + ex.Message;
                return res;
            }
        }

        private bool ContainsProtectedDescendant(string folderPath)
        {
            Queue<string> pending = new Queue<string>();
            pending.Enqueue(folderPath);

            while (pending.Count > 0)
            {
                string current = pending.Dequeue();
                if (_classifier.IsProtectedFolder(current))
                {
                    return true;
                }

                string err;
                List<Win32Entry> entries = Win32Enumerator.EnumerateDirectory(current, out err);
                if (!string.IsNullOrEmpty(err))
                {
                    // If we cannot inspect a subfolder safely, block recursive folder deletion.
                    return true;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    Win32Entry e = entries[i];
                    if (e.IsReparsePoint)
                    {
                        // Do not blindly recurse or delete folders containing junctions/symlinks.
                        return true;
                    }

                    if (e.IsDirectory)
                    {
                        pending.Enqueue(e.FullPath);
                    }
                    else
                    {
                        ScannedFileItem probe = new ScannedFileItem
                        {
                            FullPath = e.FullPath,
                            Name = e.Name,
                            Extension = Path.GetExtension(e.Name) ?? string.Empty
                        };
                        _classifier.ClassifyFile(probe);
                        if (probe.Safety == SafetyLevel.Protected)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static bool IsFileLocked(string fullPath, out string message)
        {
            message = null;
            try
            {
                using (FileStream fs = new FileStream(fullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    return false;
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Could be read-only attribute or insufficient permissions.
                try
                {
                    FileAttributes attrs = File.GetAttributes(fullPath);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                    {
                        message = "Blocked: file is marked read-only.";
                        return true;
                    }
                }
                catch
                {
                }
                message = "Permission denied while checking file access.";
                return true;
            }
            catch (PathTooLongException)
            {
                // Let Shell Recycle Bin API attempt if path exceeds .NET FileStream limit.
                return false;
            }
            catch (IOException ex)
            {
                int hr = Marshal.GetHRForException(ex) & 0xFFFF;
                // 32 = ERROR_SHARING_VIOLATION, 33 = ERROR_LOCK_VIOLATION
                if (hr == 32 || hr == 33)
                {
                    message = "File is currently locked or in use by another process.";
                    return true;
                }
                message = "File access error: " + ex.Message;
                return true;
            }
        }
    }
}
