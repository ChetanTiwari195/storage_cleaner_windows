using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public sealed class RescanReport
    {
        public int ChangedDirectoriesRescanned { get; set; }
        public ScanResult Result { get; set; }
    }

    public sealed class StorageScanner
    {
        private readonly ClassificationEngine _classifier;
        private readonly IDirectoryEnumerator _enumerator;

        public StorageScanner(ClassificationEngine classifier)
            : this(classifier, new Win32DirectoryEnumerator())
        {
        }

        public StorageScanner(ClassificationEngine classifier, IDirectoryEnumerator enumerator)
        {
            _classifier = classifier ?? new ClassificationEngine(RulesConfigLoader.CreateDefault());
            _enumerator = enumerator ?? new Win32DirectoryEnumerator();
        }

        public Task<ScanResult> ScanAsync(
            string rootPath,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            return Task.Run(delegate
            {
                return ScanInternal(rootPath, progress, cancellationToken);
            });
        }

        public Task<ScanResult> RescanFolderAsync(
            ScanResult existingResult,
            FolderNode targetNode,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            return Task.Run(delegate
            {
                if (existingResult == null || targetNode == null)
                {
                    throw new ArgumentNullException("existingResult");
                }

                DateTime started = DateTime.UtcNow;
                RescanSubtreeInPlace(targetNode, existingResult.Errors, progress, cancellationToken);
                existingResult.CompletedUtc = DateTime.UtcNow;
                existingResult.Duration = existingResult.CompletedUtc - started;
                RebuildAggregates(existingResult, progress);
                return existingResult;
            });
        }

        public Task<RescanReport> RescanChangedDirectoriesAsync(
            ScanResult existingResult,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            return Task.Run(delegate
            {
                if (existingResult == null || existingResult.RootFolder == null)
                {
                    throw new ArgumentNullException("existingResult");
                }

                DateTime started = DateTime.UtcNow;
                List<FolderNode> changedNodes = new List<FolderNode>();
                CollectChangedFolders(existingResult.RootFolder, changedNodes, cancellationToken);

                for (int i = 0; i < changedNodes.Count; i++)
                {
                    if (cancellationToken.IsCancellationRequested) break;
                    RescanSubtreeInPlace(changedNodes[i], existingResult.Errors, progress, cancellationToken);
                }

                if (changedNodes.Count > 0)
                {
                    existingResult.CompletedUtc = DateTime.UtcNow;
                    existingResult.Duration = existingResult.CompletedUtc - started;
                    RebuildAggregates(existingResult, progress);
                }

                return new RescanReport
                {
                    ChangedDirectoriesRescanned = changedNodes.Count,
                    Result = existingResult
                };
            });
        }

        public void PruneDeletedItems(ScanResult result, CleanupSummary summary)
        {
            if (result == null || result.RootFolder == null || summary == null) return;

            HashSet<string> deletedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> deletedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < summary.Results.Count; i++)
            {
                CleanupItemResult r = summary.Results[i];
                if (!r.Succeeded || string.IsNullOrEmpty(r.FullPath)) continue;
                if (r.IsFolder) deletedFolders.Add(PathHelper.NormalizePath(r.FullPath));
                else deletedFiles.Add(PathHelper.NormalizePath(r.FullPath));
            }

            if (deletedFiles.Count == 0 && deletedFolders.Count == 0) return;

            PruneNodeRecursive(result.RootFolder, deletedFiles, deletedFolders);
            RebuildAggregates(result, null);
        }

        private static void PruneNodeRecursive(
            FolderNode node,
            HashSet<string> deletedFiles,
            HashSet<string> deletedFolders)
        {
            if (node == null) return;

            if (node.Files.Count > 0 && deletedFiles.Count > 0)
            {
                node.Files.RemoveAll(delegate(ScannedFileItem f)
                {
                    return deletedFiles.Contains(PathHelper.NormalizePath(f.FullPath));
                });
            }

            if (node.SubFolders.Count > 0)
            {
                node.SubFolders.RemoveAll(delegate(FolderNode sub)
                {
                    return deletedFolders.Contains(PathHelper.NormalizePath(sub.FullPath));
                });

                for (int i = 0; i < node.SubFolders.Count; i++)
                {
                    PruneNodeRecursive(node.SubFolders[i], deletedFiles, deletedFolders);
                }
            }
        }

        private void CollectChangedFolders(FolderNode node, List<FolderNode> changed, CancellationToken ct)
        {
            if (node == null || ct.IsCancellationRequested) return;

            bool isDir;
            if (!Win32Enumerator.EntryExists(node.FullPath, out isDir) || !isDir)
            {
                if (node.Parent != null)
                {
                    changed.Add(node.Parent);
                }
                return;
            }

            if (node.DirectoryModifiedUtc != DateTime.MinValue)
            {
                DateTime currentMod;
                if (Win32Enumerator.TryGetDirectoryModifiedUtc(node.FullPath, out currentMod) &&
                    Math.Abs((currentMod - node.DirectoryModifiedUtc).TotalMilliseconds) > 10.0)
                {
                    // Rescanning this ancestor covers its entire subtree, so stop descending here.
                    changed.Add(node);
                    return;
                }
            }

            for (int i = 0; i < node.SubFolders.Count; i++)
            {
                CollectChangedFolders(node.SubFolders[i], changed, ct);
            }
        }

        private void RescanSubtreeInPlace(
            FolderNode targetNode,
            List<ScanErrorEntry> errorList,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            bool isDir;
            if (!Win32Enumerator.EntryExists(targetNode.FullPath, out isDir) || !isDir)
            {
                if (targetNode.Parent != null)
                {
                    targetNode.Parent.SubFolders.Remove(targetNode);
                }
                return;
            }

            FolderNode fresh = ScanSubtree(targetNode.FullPath, targetNode.Parent, errorList, progress, cancellationToken);
            targetNode.SubFolders = fresh.SubFolders;
            for (int i = 0; i < targetNode.SubFolders.Count; i++)
            {
                targetNode.SubFolders[i].Parent = targetNode;
            }
            targetNode.Files = fresh.Files;
            targetNode.HasAccessError = fresh.HasAccessError;
            targetNode.ErrorMessage = fresh.ErrorMessage;
            targetNode.DirectoryModifiedUtc = fresh.DirectoryModifiedUtc;
        }

        private ScanResult ScanInternal(
            string rootPath,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            string normalizedRoot = PathHelper.NormalizePath(rootPath);
            DateTime startedUtc = DateTime.UtcNow;

            bool isDir;
            if (!(_enumerator is Win32DirectoryEnumerator))
            {
                isDir = true;
            }
            else if (!Win32Enumerator.EntryExists(normalizedRoot, out isDir) || !isDir)
            {
                throw new DirectoryNotFoundException("Scan target directory not found: " + normalizedRoot);
            }

            List<ScanErrorEntry> errorList = new List<ScanErrorEntry>();
            FolderNode rootNode = ScanSubtree(normalizedRoot, null, errorList, progress, cancellationToken);

            ScanResult result = new ScanResult
            {
                RootPath = normalizedRoot,
                StartedUtc = startedUtc,
                CompletedUtc = DateTime.UtcNow,
                WasCancelled = cancellationToken.IsCancellationRequested,
                RootFolder = rootNode,
                Errors = errorList
            };
            result.Duration = result.CompletedUtc - result.StartedUtc;

            RebuildAggregates(result, progress);
            return result;
        }

        private FolderNode ScanSubtree(
            string normalizedRoot,
            FolderNode parent,
            List<ScanErrorEntry> errorOut,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            string rootName = Path.GetFileName(normalizedRoot);
            if (string.IsNullOrEmpty(rootName))
            {
                rootName = normalizedRoot;
            }

            DateTime rootModUtc;
            Win32Enumerator.TryGetDirectoryModifiedUtc(normalizedRoot, out rootModUtc);

            FolderNode rootNode = new FolderNode
            {
                FullPath = normalizedRoot,
                Name = rootName,
                Parent = parent,
                DirectoryModifiedUtc = rootModUtc
            };

            ConcurrentQueue<FolderNode> queue = new ConcurrentQueue<FolderNode>();
            ConcurrentBag<ScanErrorEntry> errors = new ConcurrentBag<ScanErrorEntry>();
            queue.Enqueue(rootNode);

            int pendingCount = 1;
            int filesScanned = 0;
            int foldersScanned = 0;
            long bytesScanned = 0;
            int errorCount = 0;
            string lastPath = normalizedRoot;
            long lastProgressReportTick = 0;

            int workerCount = Math.Max(1, Math.Min(8, _classifier.Rules.MaxWorkerThreads));
            ManualResetEventSlim doneEvent = new ManualResetEventSlim(false);

            Task[] workers = new Task[workerCount];
            for (int w = 0; w < workerCount; w++)
            {
                workers[w] = Task.Run(delegate
                {
                    while (!doneEvent.IsSet)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            doneEvent.Set();
                            return;
                        }

                        FolderNode current;
                        if (!queue.TryDequeue(out current))
                        {
                            if (Volatile.Read(ref pendingCount) <= 0)
                            {
                                doneEvent.Set();
                                return;
                            }
                            Thread.Sleep(2);
                            continue;
                        }

                        try
                        {
                            ProcessFolder(
                                current,
                                queue,
                                errors,
                                ref pendingCount,
                                ref filesScanned,
                                ref foldersScanned,
                                ref bytesScanned,
                                ref errorCount,
                                ref lastPath,
                                ref lastProgressReportTick,
                                progress,
                                cancellationToken);
                        }
                        finally
                        {
                            if (Interlocked.Decrement(ref pendingCount) <= 0)
                            {
                                doneEvent.Set();
                            }
                        }
                    }
                });
            }

            Task.WaitAll(workers);
            doneEvent.Dispose();

            foreach (ScanErrorEntry errEntry in errors)
            {
                errorOut.Add(errEntry);
            }
            return rootNode;
        }

        public void RebuildAggregates(ScanResult result, IProgress<ScanProgress> progress)
        {
            FolderNode rootNode = result.RootFolder;
            List<ScannedFileItem> allFiles = new List<ScannedFileItem>();
            List<ScannedFileItem> emptyFolders = new List<ScannedFileItem>();
            List<FolderNode> allFolders = new List<FolderNode>();

            ComputeBottomUpMetrics(rootNode, allFiles, emptyFolders, allFolders);

            // Sort largest first.
            allFiles.Sort(delegate(ScannedFileItem a, ScannedFileItem b)
            {
                int cmp = b.SizeBytes.CompareTo(a.SizeBytes);
                if (cmp != 0) return cmp;
                return string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase);
            });

            long largeFileThreshold = (long)_classifier.Rules.LargeFileThresholdMB * 1024L * 1024L;
            long largeFolderThreshold = (long)_classifier.Rules.LargeFolderThresholdMB * 1024L * 1024L;

            List<ScannedFileItem> largeFiles = new List<ScannedFileItem>();
            long recoverableBytes = 0L;
            Dictionary<FileCategory, CategoryAccumulator> categoryMap = new Dictionary<FileCategory, CategoryAccumulator>();

            for (int i = 0; i < allFiles.Count; i++)
            {
                ScannedFileItem f = allFiles[i];
                if (f.SizeBytes >= largeFileThreshold)
                {
                    largeFiles.Add(f);
                }
                if (f.Safety == SafetyLevel.SafeCandidate)
                {
                    recoverableBytes += f.SizeBytes;
                }

                CategoryAccumulator acc;
                if (!categoryMap.TryGetValue(f.Category, out acc))
                {
                    acc = new CategoryAccumulator
                    {
                        Category = f.Category,
                        DefaultSafety = f.Safety
                    };
                    categoryMap[f.Category] = acc;
                }
                acc.Count++;
                acc.Bytes += f.SizeBytes;
            }

            if (emptyFolders.Count > 0)
            {
                CategoryAccumulator emptyAcc = new CategoryAccumulator
                {
                    Category = FileCategory.EmptyFolder,
                    DefaultSafety = SafetyLevel.ReviewRequired,
                    Count = emptyFolders.Count,
                    Bytes = 0L
                };
                categoryMap[FileCategory.EmptyFolder] = emptyAcc;
            }

            List<FolderNode> largeFolders = allFolders
                .Where(delegate(FolderNode fn) { return fn != rootNode && fn.RecursiveSizeBytes >= largeFolderThreshold; })
                .OrderByDescending(delegate(FolderNode fn) { return fn.RecursiveSizeBytes; })
                .ToList();

            // Fallback: if no folder exceeds the threshold, still provide top folders by size so Dashboard isn't empty on small drives/folders.
            if (largeFolders.Count == 0)
            {
                largeFolders = allFolders
                    .Where(delegate(FolderNode fn) { return fn != rootNode && fn.RecursiveSizeBytes > 0; })
                    .OrderByDescending(delegate(FolderNode fn) { return fn.RecursiveSizeBytes; })
                    .Take(100)
                    .ToList();
            }

            List<CategoryStat> stats = new List<CategoryStat>();
            long totalBytes = rootNode.RecursiveSizeBytes;
            foreach (KeyValuePair<FileCategory, CategoryAccumulator> kv in categoryMap)
            {
                double share = totalBytes > 0
                    ? Math.Round((double)kv.Value.Bytes * 100.0 / (double)totalBytes, 1)
                    : 0.0;

                stats.Add(new CategoryStat
                {
                    Category = kv.Key,
                    DisplayName = ClassificationEngine.GetCategoryDisplayName(kv.Key),
                    ItemCount = kv.Value.Count,
                    TotalBytes = kv.Value.Bytes,
                    SharePercentage = share,
                    DefaultSafety = kv.Value.DefaultSafety
                });
            }

            stats.Sort(delegate(CategoryStat a, CategoryStat b)
            {
                int cmp = b.TotalBytes.CompareTo(a.TotalBytes);
                if (cmp != 0) return cmp;
                return b.ItemCount.CompareTo(a.ItemCount);
            });

            result.AllFiles = allFiles;
            result.EmptyFolders = emptyFolders;
            result.LargeFiles = largeFiles;
            result.LargeFolders = largeFolders;
            result.CategoryStats = stats;
            result.TotalScannedBytes = totalBytes;
            result.TotalRecoverableBytes = recoverableBytes;
            result.TotalFilesCount = rootNode.TotalFileCount;
            result.TotalFoldersCount = rootNode.TotalFolderCount;

            if (progress != null)
            {
                progress.Report(new ScanProgress
                {
                    FilesScanned = result.TotalFilesCount,
                    FoldersScanned = result.TotalFoldersCount,
                    TotalBytesScanned = result.TotalScannedBytes,
                    ErrorCount = result.Errors.Count,
                    CurrentPath = result.RootPath
                });
            }
        }

        private void ProcessFolder(
            FolderNode folder,
            ConcurrentQueue<FolderNode> queue,
            ConcurrentBag<ScanErrorEntry> errors,
            ref int pendingCount,
            ref int filesScanned,
            ref int foldersScanned,
            ref long bytesScanned,
            ref int errorCount,
            ref string lastPath,
            ref long lastProgressReportTick,
            IProgress<ScanProgress> progress,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref foldersScanned);
            Interlocked.Exchange(ref lastPath, folder.FullPath);

            string err;
            List<Win32Entry> entries = _enumerator.EnumerateDirectory(folder.FullPath, out err);
            if (!string.IsNullOrEmpty(err))
            {
                folder.HasAccessError = true;
                folder.ErrorMessage = err;
                errors.Add(new ScanErrorEntry { Path = folder.FullPath, Message = err });
                Interlocked.Increment(ref errorCount);
                return;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return;
                }

                Win32Entry entry = entries[i];

                // Skip symbolic links and junctions to avoid loops and double-counting.
                if (entry.IsReparsePoint)
                {
                    continue;
                }

                if (entry.IsDirectory)
                {
                    FolderNode child = new FolderNode
                    {
                        FullPath = entry.FullPath,
                        Name = entry.Name,
                        Parent = folder,
                        DirectoryModifiedUtc = entry.ModifiedUtc
                    };
                    folder.SubFolders.Add(child);
                    Interlocked.Increment(ref pendingCount);
                    queue.Enqueue(child);
                }
                else
                {
                    ScannedFileItem fileItem = new ScannedFileItem
                    {
                        FullPath = entry.FullPath,
                        DirectoryPath = folder.FullPath,
                        Name = entry.Name,
                        Extension = Path.GetExtension(entry.Name) ?? string.Empty,
                        SizeBytes = entry.SizeBytes,
                        CreatedUtc = entry.CreatedUtc,
                        ModifiedUtc = entry.ModifiedUtc,
                        LastAccessedUtc = entry.LastAccessedUtc,
                        IsFolder = false,
                        FileCount = 1
                    };

                    _classifier.ClassifyFile(fileItem);
                    folder.Files.Add(fileItem);

                    Interlocked.Increment(ref filesScanned);
                    Interlocked.Add(ref bytesScanned, entry.SizeBytes);
                }
            }

            if (progress != null)
            {
                long nowTicks = DateTime.UtcNow.Ticks;
                long prevTicks = Interlocked.Read(ref lastProgressReportTick);
                // Report at most ~10 times per second to keep UI responsive.
                if (nowTicks - prevTicks >= TimeSpan.TicksPerMillisecond * 100)
                {
                    if (Interlocked.CompareExchange(ref lastProgressReportTick, nowTicks, prevTicks) == prevTicks)
                    {
                        progress.Report(new ScanProgress
                        {
                            FilesScanned = Volatile.Read(ref filesScanned),
                            FoldersScanned = Volatile.Read(ref foldersScanned),
                            TotalBytesScanned = Volatile.Read(ref bytesScanned),
                            ErrorCount = Volatile.Read(ref errorCount),
                            CurrentPath = Volatile.Read(ref lastPath)
                        });
                    }
                }
            }
        }

        private bool ComputeBottomUpMetrics(
            FolderNode node,
            List<ScannedFileItem> allFiles,
            List<ScannedFileItem> emptyFolders,
            List<FolderNode> allFolders)
        {
            long directBytes = 0L;
            int directCount = node.Files.Count;
            bool hasProtectedDescendant = false;

            for (int i = 0; i < node.Files.Count; i++)
            {
                ScannedFileItem f = node.Files[i];
                directBytes += f.SizeBytes;
                allFiles.Add(f);
                if (f.Safety == SafetyLevel.Protected)
                {
                    hasProtectedDescendant = true;
                }
            }

            long subBytes = 0L;
            int subFiles = 0;
            int subFolderTotal = 0;

            for (int i = 0; i < node.SubFolders.Count; i++)
            {
                FolderNode child = node.SubFolders[i];
                bool childHasProtected = ComputeBottomUpMetrics(child, allFiles, emptyFolders, allFolders);
                if (childHasProtected || child.Safety == SafetyLevel.Protected)
                {
                    hasProtectedDescendant = true;
                }
                subBytes += child.RecursiveSizeBytes;
                subFiles += child.TotalFileCount;
                subFolderTotal += 1 + child.TotalFolderCount;
            }

            node.DirectFileBytes = directBytes;
            node.DirectFileCount = directCount;
            node.RecursiveSizeBytes = directBytes + subBytes;
            node.TotalFileCount = directCount + subFiles;
            node.TotalFolderCount = subFolderTotal;
            node.IsEmpty = !node.HasAccessError && node.Files.Count == 0 && node.SubFolders.Count == 0;
            node.Safety = _classifier.DetermineFolderSafety(node, hasProtectedDescendant);

            if (node.Parent != null && node.IsEmpty)
            {
                bool isProtectedEmpty = _classifier.IsProtectedFolder(node.FullPath);
                emptyFolders.Add(new ScannedFileItem
                {
                    FullPath = node.FullPath,
                    DirectoryPath = node.Parent.FullPath,
                    Name = node.Name,
                    Extension = string.Empty,
                    SizeBytes = 0L,
                    Category = isProtectedEmpty ? FileCategory.Application : FileCategory.EmptyFolder,
                    ClassificationLabel = isProtectedEmpty ? "Protected folder" : "Empty folder",
                    Safety = isProtectedEmpty ? SafetyLevel.Protected : SafetyLevel.ReviewRequired,
                    RuleReason = isProtectedEmpty
                        ? "Empty folder inside protected system/application directory"
                        : "Empty directory (contains no files or subdirectories)",
                    IsFolder = true,
                    FileCount = 0
                });
            }

            // Sort children largest-first for explorer view.
            node.Files.Sort(delegate(ScannedFileItem a, ScannedFileItem b)
            {
                return b.SizeBytes.CompareTo(a.SizeBytes);
            });
            node.SubFolders.Sort(delegate(FolderNode a, FolderNode b)
            {
                return b.RecursiveSizeBytes.CompareTo(a.RecursiveSizeBytes);
            });

            allFolders.Add(node);
            return hasProtectedDescendant;
        }

        private sealed class CategoryAccumulator
        {
            public FileCategory Category;
            public SafetyLevel DefaultSafety;
            public int Count;
            public long Bytes;
        }
    }
}
