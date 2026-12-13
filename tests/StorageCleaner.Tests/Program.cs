using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using StorageCleaner.Core.Models;
using StorageCleaner.Core.Services;

namespace StorageCleaner.Tests
{
    internal sealed class Program
    {
        private static int _passed = 0;
        private static int _failed = 0;

        private static int Main(string[] args)
        {
            Console.WriteLine("Running StorageCleaner.Core test suite...");
            Console.WriteLine();

            RunTest("RulesConfigLoader_LoadsJsonRulesCorrectly", TestRulesConfigLoader);
            RunTest("PathHelper_BoundaryAndLongPathChecks", TestPathHelper);
            RunTest("ClassificationEngine_RespectsSafetyPrecedence", TestClassificationEngine);
            RunTest("StorageScanner_BottomUpSizesEmptyFoldersAndLongPaths", TestStorageScannerMetricsAndLongPaths);
            RunTest("StorageScanner_SkipsDirectoryJunctionsWithoutLoopOrDoubleCount", TestStorageScannerSkipsJunctions);
            RunTest("CleanupEngine_ValidationBlocksProtectedLockedAndModifiedItems", TestCleanupEngineValidation);
            RunTest("CleanupEngine_ReportsDeletionProgress", TestCleanupProgressReporting);
            RunTest("CleanupEngine_SafeModeOffUsesPermanentDeleteAndStillProtectsDriveRoot", TestSafeModeOffBehavior);
            RunTest("RulesConfigLoader_SaveAndReloadRoundTrip", TestRulesSaveAndReload);
            RunTest("LocalHistoryStore_PersistsHistoryAndSettings", TestLocalHistoryStore);
            RunTest("DriveService_EnumeratesReadyDrives", TestDriveService);
            RunTest("DuplicateDetector_FindsExactDuplicatesAndSkipsMiddleCollisions", TestDuplicateDetector);
            RunTest("ScanExporter_ExportsCsvAndJson", TestScanExporter);
            RunTest("StorageScanner_RescanFolderAndChangedDirectories", TestRescanChangedDirectories);
            RunTest("StorageScanner_PruneDeletedItemsUpdatesTreeAndTotals", TestPruneDeletedItems);

            Console.WriteLine();
            Console.WriteLine(string.Format("Results: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void RunTest(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception(message);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception(string.Format("{0} (expected: {1}, actual: {2})", message, expected, actual));
            }
        }

        private static void TestRulesConfigLoader()
        {
            string rulesPath = RulesConfigLoader.GetDefaultRulesFilePath();
            AssertTrue(File.Exists(rulesPath), "Expected rules.json at " + rulesPath);
            ClassificationRulesConfig cfg = RulesConfigLoader.LoadOrDefault(rulesPath);
            AssertTrue(cfg.ProtectedPaths.Count >= 5, "ProtectedPaths should load from rules.json");
            AssertTrue(cfg.TemporaryExtensions.Contains(".tmp"), "TemporaryExtensions should contain .tmp");
            AssertTrue(cfg.CachePathFragments.Count >= 5, "CachePathFragments should load from rules.json");
            AssertEqual(100, cfg.LargeFileThresholdMB, "LargeFileThresholdMB should match rules.json");
        }

        private static void TestPathHelper()
        {
            AssertTrue(PathHelper.IsSubPathOrEqual(@"C:\Windows\System32\drivers", @"C:\Windows"), "System32 should match C:\\Windows");
            AssertTrue(!PathHelper.IsSubPathOrEqual(@"C:\WindowsTest\file.tmp", @"C:\Windows"), "C:\\WindowsTest must NOT match C:\\Windows");

            string longPath = @"C:\" + new string('a', 150) + @"\" + new string('b', 150);
            string ext = PathHelper.ToExtendedPath(longPath);
            AssertTrue(ext.StartsWith(@"\\?\C:\", StringComparison.Ordinal), "Long path should use \\\\?\\ prefix");
            AssertEqual("1 KB", PathHelper.FormatBytes(1024), "FormatBytes 1024");
        }

        private static void TestClassificationEngine()
        {
            ClassificationEngine engine = new ClassificationEngine(RulesConfigLoader.LoadOrDefault(RulesConfigLoader.GetDefaultRulesFilePath()));

            ScannedFileItem winTemp = MakeItem(@"C:\Windows\Temp\abc.tmp", ".tmp");
            engine.ClassifyFile(winTemp);
            AssertEqual(SafetyLevel.Protected, winTemp.Safety, "C:\\Windows\\Temp must remain Protected");
            AssertEqual(FileCategory.System, winTemp.Category, "C:\\Windows\\Temp category");

            ScannedFileItem appLog = MakeItem(@"C:\Program Files\MyApp\trace.log", ".log");
            engine.ClassifyFile(appLog);
            AssertEqual(SafetyLevel.Protected, appLog.Safety, "Program Files log must remain Protected");

            ScannedFileItem userTemp = MakeItem(@"C:\Users\Alice\AppData\Local\Temp\stale.tmp", ".tmp");
            engine.ClassifyFile(userTemp);
            AssertEqual(FileCategory.Temporary, userTemp.Category, "User Temp category");
            AssertEqual(SafetyLevel.SafeCandidate, userTemp.Safety, "User Temp safety");

            ScannedFileItem chromeCache = MakeItem(@"C:\Users\Alice\AppData\Local\Google\Chrome\User Data\Default\Cache\f_001", "");
            engine.ClassifyFile(chromeCache);
            AssertEqual(FileCategory.Cache, chromeCache.Category, "Chrome Cache category");
            AssertEqual(SafetyLevel.SafeCandidate, chromeCache.Safety, "Chrome Cache safety");

            ScannedFileItem crashLog = MakeItem(@"C:\Users\Alice\AppData\Local\CrashDumps\app.mdmp", ".mdmp");
            engine.ClassifyFile(crashLog);
            AssertEqual(FileCategory.Logs, crashLog.Category, "CrashDumps category");
            AssertEqual(SafetyLevel.SafeCandidate, crashLog.Safety, "CrashDumps safety");

            ScannedFileItem downloadZip = MakeItem(@"C:\Users\Alice\Downloads\setup.zip", ".zip");
            engine.ClassifyFile(downloadZip);
            AssertEqual(FileCategory.Downloads, downloadZip.Category, "Downloads category");
            AssertEqual(SafetyLevel.ReviewRequired, downloadZip.Safety, "Downloads safety");

            ScannedFileItem looseTmp = MakeItem(@"C:\Users\Alice\Documents\draft.tmp", ".tmp");
            engine.ClassifyFile(looseTmp);
            AssertEqual(FileCategory.Temporary, looseTmp.Category, "Loose .tmp category");
            AssertEqual(SafetyLevel.ReviewRequired, looseTmp.Safety, "Loose .tmp outside known temp folder must require review");

            ScannedFileItem unknownFile = MakeItem(@"C:\Users\Alice\Documents\custom.xyz123", ".xyz123");
            engine.ClassifyFile(unknownFile);
            AssertEqual(FileCategory.Unknown, unknownFile.Category, "Unknown category");
            AssertEqual(SafetyLevel.ReviewRequired, unknownFile.Safety, "Unknown safety");
        }

        private static void TestStorageScannerMetricsAndLongPaths()
        {
            string tempRoot = CreateTempDir("scan_metrics");
            try
            {
                string subA = Path.Combine(tempRoot, "SubA");
                string subB = Path.Combine(subA, "SubB");
                string emptySub = Path.Combine(tempRoot, "EmptyDir");
                string tempCacheDir = Path.Combine(tempRoot, "SafeTempZone");
                Directory.CreateDirectory(subB);
                Directory.CreateDirectory(emptySub);
                Directory.CreateDirectory(tempCacheDir);

                WriteSizedFile(Path.Combine(tempRoot, "root.bin"), 100);
                WriteSizedFile(Path.Combine(subA, "a.bin"), 250);
                WriteSizedFile(Path.Combine(subB, "b.bin"), 500);
                WriteSizedFile(Path.Combine(tempCacheDir, "junk.tmp"), 300);

                // Create a file whose full path exceeds 260 characters using extended Win32 file creation.
                string deepDir = PathHelper.Combine(subB, new string('x', 120));
                string deepDir2 = PathHelper.Combine(deepDir, new string('y', 120));
                CreateExtendedDirectory(deepDir);
                CreateExtendedDirectory(deepDir2);
                string longFilePath = PathHelper.Combine(deepDir2, "long_name_file.tmp");
                AssertTrue(longFilePath.Length > 270, "Expected test long path > 270 chars");
                WriteExtendedFile(longFilePath, 400);

                ClassificationRulesConfig rules = RulesConfigLoader.CreateDefault();
                rules.TemporaryPathFragments.Clear();
                rules.TemporaryPathFragments.Add(@"\SafeTempZone\");
                rules.LargeFileThresholdMB = 1;
                StorageScanner scanner = new StorageScanner(new ClassificationEngine(rules));
                ScanResult result = scanner.ScanAsync(tempRoot, null, CancellationToken.None).GetAwaiter().GetResult();

                // Total must equal 100 + 250 + 500 + 300 + 400 = 1550 (zero double counting).
                AssertEqual(1550L, result.TotalScannedBytes, "TotalScannedBytes bottom-up sum");
                AssertEqual(5, result.TotalFilesCount, "TotalFilesCount");
                AssertEqual(1, result.EmptyFolders.Count, "EmptyFolders count (only EmptyDir, not SubA)");
                AssertEqual(emptySub, result.EmptyFolders[0].FullPath, "EmptyDir path");

                // Largest file must be first (500 bytes: b.bin).
                AssertEqual(500L, result.AllFiles[0].SizeBytes, "Largest file sorted first");

                // SubA recursive size = 250 + 500 + 400 = 1150.
                FolderNode subANode = result.RootFolder.SubFolders.FirstOrDefault(delegate(FolderNode f) { return f.Name == "SubA"; });
                AssertTrue(subANode != null, "SubA node present");
                AssertEqual(1150L, subANode.RecursiveSizeBytes, "SubA recursive size");
                AssertEqual(3, subANode.TotalFileCount, "SubA total file count");

                // Recoverable bytes = junk.tmp (300) inside \SafeTempZone\ (long_name_file.tmp is in SubB, so ReviewRequired).
                AssertEqual(300L, result.TotalRecoverableBytes, "Recoverable bytes");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestStorageScannerSkipsJunctions()
        {
            FakeDirectoryEnumerator fake = new FakeDirectoryEnumerator();
            fake.AddDirectory(@"X:\Root", new List<Win32Entry>
            {
                new Win32Entry { Name = "RealData", FullPath = @"X:\Root\RealData", IsDirectory = true },
                new Win32Entry { Name = "JunctionLoop", FullPath = @"X:\Root\JunctionLoop", IsDirectory = true, IsReparsePoint = true },
                new Win32Entry { Name = "SymlinkFile.tmp", FullPath = @"X:\Root\SymlinkFile.tmp", IsDirectory = false, IsReparsePoint = true, SizeBytes = 9999 },
                new Win32Entry { Name = "LockedDir", FullPath = @"X:\Root\LockedDir", IsDirectory = true }
            });
            fake.AddDirectory(@"X:\Root\RealData", new List<Win32Entry>
            {
                new Win32Entry { Name = "payload.dat", FullPath = @"X:\Root\RealData\payload.dat", IsDirectory = false, SizeBytes = 1024 }
            });
            fake.AddDirectory(@"X:\Root\JunctionLoop", new List<Win32Entry>
            {
                new Win32Entry { Name = "duplicate.dat", FullPath = @"X:\Root\JunctionLoop\duplicate.dat", IsDirectory = false, SizeBytes = 5000 }
            });
            fake.AddError(@"X:\Root\LockedDir", "Access denied");

            StorageScanner scanner = new StorageScanner(new ClassificationEngine(RulesConfigLoader.CreateDefault()), fake);
            ScanResult result = scanner.ScanAsync(@"X:\Root", null, CancellationToken.None).GetAwaiter().GetResult();

            AssertEqual(1024L, result.TotalScannedBytes, "Reparse points must be skipped without double-counting");
            AssertEqual(1, result.TotalFilesCount, "Only 1 real file should be counted");
            AssertEqual(1, result.Errors.Count, "Access denied directory should be recorded without aborting scan");
            AssertTrue(!fake.VisitedPaths.Contains(@"X:\Root\JunctionLoop"), "Scanner must never descend into reparse points");
        }

        private sealed class FakeDirectoryEnumerator : IDirectoryEnumerator
        {
            private readonly Dictionary<string, List<Win32Entry>> _entries = new Dictionary<string, List<Win32Entry>>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, string> _errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly HashSet<string> VisitedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public void AddDirectory(string path, List<Win32Entry> entries)
            {
                _entries[path] = entries;
            }

            public void AddError(string path, string err)
            {
                _errors[path] = err;
            }

            public List<Win32Entry> EnumerateDirectory(string directoryPath, out string errorMessage)
            {
                lock (VisitedPaths)
                {
                    VisitedPaths.Add(directoryPath);
                }
                string err;
                if (_errors.TryGetValue(directoryPath, out err))
                {
                    errorMessage = err;
                    return new List<Win32Entry>();
                }
                errorMessage = null;
                List<Win32Entry> list;
                if (_entries.TryGetValue(directoryPath, out list))
                {
                    return list;
                }
                return new List<Win32Entry>();
            }
        }

        private static void TestCleanupEngineValidation()
        {
            string tempRoot = CreateTempDir("cleanup_test");
            try
            {
                string safeTempDir = Path.Combine(tempRoot, "Temp");
                string safeEmptyDir = Path.Combine(tempRoot, "EmptyOne");
                string folderWithProtected = Path.Combine(tempRoot, "MixedFolder");
                Directory.CreateDirectory(safeTempDir);
                Directory.CreateDirectory(safeEmptyDir);
                Directory.CreateDirectory(folderWithProtected);

                string safeFile = Path.Combine(safeTempDir, "old.tmp");
                string modifiedFile = Path.Combine(safeTempDir, "changed.tmp");
                string lockedFile = Path.Combine(safeTempDir, "locked.tmp");
                string nestedInDeletedFolder = Path.Combine(safeEmptyDir, "should_skip_child.tmp");
                string nestedDll = Path.Combine(folderWithProtected, "app.dll");

                WriteSizedFile(safeFile, 200);
                WriteSizedFile(modifiedFile, 150);
                WriteSizedFile(lockedFile, 120);
                WriteSizedFile(nestedDll, 50);

                DateTime modifiedFileStamp = File.GetLastWriteTimeUtc(modifiedFile);
                DateTime safeFileStamp = File.GetLastWriteTimeUtc(safeFile);
                DateTime lockedFileStamp = File.GetLastWriteTimeUtc(lockedFile);

                // Mutate modifiedFile after "scan" snapshot.
                File.WriteAllBytes(modifiedFile, new byte[222]);

                SpyRecycleBinDeleter spy = new SpyRecycleBinDeleter();
                CleanupEngine engine = new CleanupEngine(new ClassificationEngine(RulesConfigLoader.CreateDefault()), spy);

                using (FileStream lockStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    List<CleanupCandidateSnapshot> batch = new List<CleanupCandidateSnapshot>
                    {
                        // 1. Protected Windows path (must be blocked)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = @"C:\Windows\System32\kernel32.dll",
                            IsFolder = false,
                            ExpectedSizeBytes = 100,
                            Safety = SafetyLevel.Protected,
                            Category = FileCategory.System
                        },
                        // 2. Folder containing protected .dll (must be blocked)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = folderWithProtected,
                            IsFolder = true,
                            ExpectedSizeBytes = 50,
                            Safety = SafetyLevel.ReviewRequired,
                            Category = FileCategory.Unknown
                        },
                        // 3. Modified since scan (must be skipped/failed)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = modifiedFile,
                            IsFolder = false,
                            ExpectedSizeBytes = 150,
                            ExpectedModifiedUtc = modifiedFileStamp,
                            Safety = SafetyLevel.SafeCandidate,
                            Category = FileCategory.Temporary
                        },
                        // 4. Locked file (must be blocked)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = lockedFile,
                            IsFolder = false,
                            ExpectedSizeBytes = 120,
                            ExpectedModifiedUtc = lockedFileStamp,
                            Safety = SafetyLevel.SafeCandidate,
                            Category = FileCategory.Temporary
                        },
                        // 5. Missing file (must fail safely)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = Path.Combine(safeTempDir, "nonexistent.tmp"),
                            IsFolder = false,
                            ExpectedSizeBytes = 10,
                            Safety = SafetyLevel.SafeCandidate,
                            Category = FileCategory.Temporary
                        },
                        // 6. Valid safe file (must succeed)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = safeFile,
                            IsFolder = false,
                            ExpectedSizeBytes = 200,
                            ExpectedModifiedUtc = safeFileStamp,
                            Safety = SafetyLevel.SafeCandidate,
                            Category = FileCategory.Temporary
                        },
                        // 7. Valid empty folder (must succeed)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = safeEmptyDir,
                            IsFolder = true,
                            ExpectedSizeBytes = 0,
                            Safety = SafetyLevel.ReviewRequired,
                            Category = FileCategory.EmptyFolder
                        },
                        // 8. Child inside selected folder (must be skipped as covered by parent folder)
                        new CleanupCandidateSnapshot
                        {
                            FullPath = nestedInDeletedFolder,
                            IsFolder = false,
                            ExpectedSizeBytes = 999,
                            Safety = SafetyLevel.SafeCandidate,
                            Category = FileCategory.Temporary
                        }
                    };

                    CleanupSummary summary = engine.MoveToRecycleBin(batch);
                    AssertEqual(2, summary.SucceededCount, "Only safeFile and safeEmptyDir should succeed");
                    AssertEqual(5, summary.FailedCount, "Protected/Modified/Locked/Missing should fail");
                    AssertEqual(1, summary.SkippedCount, "Child under deleted folder should be skipped");
                    AssertEqual(200L, summary.ReclaimedBytes, "ReclaimedBytes should equal 200");
                    AssertEqual(1, spy.DeletedFiles.Count, "Spy deleted files count");
                    AssertEqual(1, spy.DeletedDirectories.Count, "Spy deleted directories count");
                    AssertTrue(!spy.DeletedFiles.Contains(@"C:\Windows\System32\kernel32.dll"), "Protected file must never reach deleter");
                }
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestLocalHistoryStore()
        {
            string tempRoot = CreateTempDir("history_store");
            try
            {
                LocalHistoryStore store = new LocalHistoryStore(tempRoot);
                AppSettings settings = new AppSettings
                {
                    LargeFileThresholdMB = 250,
                    LargeFolderThresholdMB = 1024,
                    MaxWorkerThreads = 6,
                    ConfirmBeforeRecycleBin = true
                };
                store.SaveSettings(settings);
                AppSettings loadedSettings = store.LoadSettings();
                AssertEqual(250, loadedSettings.LargeFileThresholdMB, "Settings LargeFileThresholdMB");
                AssertEqual(6, loadedSettings.MaxWorkerThreads, "Settings MaxWorkerThreads");

                CleanupHistoryEntry entry = new CleanupHistoryEntry
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ExecutedUtc = DateTime.UtcNow,
                    ScanRoot = @"D:\test",
                    DeletedCount = 3,
                    FailedCount = 1,
                    ReclaimedBytes = 4096
                };
                entry.DeletedPathsSample.Add(@"D:\test\a.tmp");
                store.AppendHistory(entry);

                List<CleanupHistoryEntry> history = store.LoadHistory();
                AssertEqual(1, history.Count, "History count");
                AssertEqual(4096L, history[0].ReclaimedBytes, "History reclaimed bytes");

                ScanHistoryEntry scanEntry = new ScanHistoryEntry
                {
                    Id = Guid.NewGuid().ToString("N"),
                    ScanRoot = @"D:\test",
                    StartedUtc = DateTime.UtcNow.AddSeconds(-5),
                    CompletedUtc = DateTime.UtcNow,
                    DurationSeconds = 5.0,
                    TotalFilesCount = 42,
                    TotalFoldersCount = 7,
                    TotalScannedBytes = 8192,
                    TotalRecoverableBytes = 1024
                };
                store.AppendScanHistory(scanEntry);
                List<ScanHistoryEntry> scanHistory = store.LoadScanHistory();
                AssertEqual(1, scanHistory.Count, "Scan history count");
                AssertEqual(42, scanHistory[0].TotalFilesCount, "Scan history files count");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestDuplicateDetector()
        {
            string tempRoot = CreateTempDir("dup_test");
            try
            {
                string copy1 = Path.Combine(tempRoot, "a_copy1.bin");
                string copy2 = Path.Combine(tempRoot, "b_copy2.bin");
                string middleDiff = Path.Combine(tempRoot, "c_middle_diff.bin");
                string protectedDup = Path.Combine(tempRoot, "d_protected.dll");

                byte[] payload = new byte[20000];
                for (int i = 0; i < payload.Length; i++) payload[i] = (byte)(i % 251);
                File.WriteAllBytes(copy1, payload);
                File.WriteAllBytes(copy2, payload);
                File.WriteAllBytes(protectedDup, payload);

                // Same size & identical first 4KB + last 4KB, different byte in the middle -> must NOT match!
                byte[] modified = (byte[])payload.Clone();
                modified[10000] = (byte)(modified[10000] ^ 0xFF);
                File.WriteAllBytes(middleDiff, modified);

                List<ScannedFileItem> items = new List<ScannedFileItem>
                {
                    new ScannedFileItem { FullPath = copy1, Name = "a_copy1.bin", SizeBytes = payload.Length, Safety = SafetyLevel.ReviewRequired, ModifiedUtc = DateTime.UtcNow.AddMinutes(-5) },
                    new ScannedFileItem { FullPath = copy2, Name = "b_copy2.bin", SizeBytes = payload.Length, Safety = SafetyLevel.ReviewRequired, ModifiedUtc = DateTime.UtcNow },
                    new ScannedFileItem { FullPath = middleDiff, Name = "c_middle_diff.bin", SizeBytes = modified.Length, Safety = SafetyLevel.ReviewRequired },
                    new ScannedFileItem { FullPath = protectedDup, Name = "d_protected.dll", SizeBytes = payload.Length, Safety = SafetyLevel.Protected }
                };

                DuplicateDetector detector = new DuplicateDetector();
                List<DuplicateGroup> groups = detector.FindDuplicatesAsync(items, 1, CancellationToken.None).GetAwaiter().GetResult();

                AssertEqual(1, groups.Count, "Expected exactly 1 duplicate group");
                AssertEqual(2, groups[0].FileCount, "Duplicate group should have 2 non-protected identical files");
                AssertEqual((long)payload.Length, groups[0].WastedBytes, "WastedBytes should equal 1 extra copy");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestScanExporter()
        {
            string tempRoot = CreateTempDir("export_test");
            try
            {
                ScanResult result = new ScanResult
                {
                    RootPath = @"D:\Sample,Folder",
                    StartedUtc = DateTime.UtcNow.AddSeconds(-2),
                    CompletedUtc = DateTime.UtcNow,
                    Duration = TimeSpan.FromSeconds(2),
                    TotalScannedBytes = 2048,
                    TotalRecoverableBytes = 1024,
                    TotalFilesCount = 1,
                    TotalFoldersCount = 1
                };
                result.AllFiles.Add(new ScannedFileItem
                {
                    Name = "hello,\"world\".tmp",
                    FullPath = @"D:\Sample,Folder\hello,""world"".tmp",
                    Extension = ".tmp",
                    SizeBytes = 1024,
                    Category = FileCategory.Temporary,
                    ClassificationLabel = "Temporary",
                    Safety = SafetyLevel.SafeCandidate,
                    ModifiedUtc = DateTime.UtcNow,
                    RuleReason = "Test"
                });

                string csvPath = Path.Combine(tempRoot, "scan.csv");
                string jsonPath = Path.Combine(tempRoot, "scan.json");

                ScanExporter.ExportToCsv(result, csvPath);
                ScanExporter.ExportToJson(result, jsonPath);

                string csvText = File.ReadAllText(csvPath);
                string jsonText = File.ReadAllText(jsonPath);

                AssertTrue(csvText.Contains("Name,FullPath"), "CSV header expected");
                AssertTrue(csvText.Contains("\"hello,\"\"world\"\".tmp\""), "CSV escaping expected");
                AssertTrue(jsonText.Contains("totalScannedBytes") && jsonText.Contains("2048"), "JSON summary expected");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestPruneDeletedItems()
        {
            string tempRoot = CreateTempDir("prune_test");
            try
            {
                string sub = Path.Combine(tempRoot, "Sub");
                Directory.CreateDirectory(sub);
                string f1 = Path.Combine(tempRoot, "keep.bin");
                string f2 = Path.Combine(sub, "delete.tmp");
                WriteSizedFile(f1, 400);
                WriteSizedFile(f2, 600);

                StorageScanner scanner = new StorageScanner(new ClassificationEngine(RulesConfigLoader.CreateDefault()));
                ScanResult result = scanner.ScanAsync(tempRoot, null, CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(1000L, result.TotalScannedBytes, "Initial total bytes");
                AssertEqual(2, result.TotalFilesCount, "Initial file count");

                CleanupSummary summary = new CleanupSummary();
                summary.Results.Add(new CleanupItemResult { FullPath = f2, IsFolder = false, SizeBytes = 600, Succeeded = true });
                scanner.PruneDeletedItems(result, summary);

                AssertEqual(400L, result.TotalScannedBytes, "Total bytes after prune");
                AssertEqual(1, result.TotalFilesCount, "File count after prune");
                AssertEqual(1, result.EmptyFolders.Count, "Sub should now be detected as empty folder");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestRescanChangedDirectories()
        {
            string tempRoot = CreateTempDir("rescan_test");
            try
            {
                string dirA = Path.Combine(tempRoot, "DirA");
                string dirB = Path.Combine(tempRoot, "DirB");
                Directory.CreateDirectory(dirA);
                Directory.CreateDirectory(dirB);
                WriteSizedFile(Path.Combine(dirA, "a.bin"), 400);
                WriteSizedFile(Path.Combine(dirB, "b.bin"), 600);

                StorageScanner scanner = new StorageScanner(new ClassificationEngine(RulesConfigLoader.CreateDefault()));
                ScanResult result = scanner.ScanAsync(tempRoot, null, CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(1000L, result.TotalScannedBytes, "Initial scan size");

                // Wait briefly so NTFS directory timestamp advances reliably, then add a file to DirB.
                Thread.Sleep(50);
                WriteSizedFile(Path.Combine(dirB, "b2.bin"), 500);
                Directory.SetLastWriteTimeUtc(dirB, DateTime.UtcNow.AddSeconds(2));

                RescanReport report = scanner.RescanChangedDirectoriesAsync(result, null, CancellationToken.None).GetAwaiter().GetResult();
                AssertTrue(report.ChangedDirectoriesRescanned >= 1, "At least DirB should be detected as changed");
                AssertEqual(1500L, report.Result.TotalScannedBytes, "Updated TotalScannedBytes after rescan");
                AssertEqual(3, report.Result.TotalFilesCount, "Updated file count after rescan");

                // Also test direct RescanFolderAsync on DirA after adding a file there.
                WriteSizedFile(Path.Combine(dirA, "a2.bin"), 250);
                FolderNode dirANode = result.RootFolder.SubFolders.First(delegate(FolderNode f) { return f.Name == "DirA"; });
                ScanResult afterTargeted = scanner.RescanFolderAsync(result, dirANode, null, CancellationToken.None).GetAwaiter().GetResult();
                AssertEqual(1750L, afterTargeted.TotalScannedBytes, "Updated TotalScannedBytes after targeted folder rescan");
                AssertEqual(4, afterTargeted.TotalFilesCount, "Updated file count after targeted folder rescan");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestDriveService()
        {
            DriveService ds = new DriveService();
            List<DriveSummary> drives = ds.GetAvailableDrives();
            AssertTrue(drives.Count >= 1, "At least one ready drive should exist");
            AssertTrue(drives[0].TotalBytes > 0, "Drive TotalBytes should be > 0");
        }

        private static ScannedFileItem MakeItem(string fullPath, string ext)
        {
            return new ScannedFileItem
            {
                FullPath = fullPath,
                Name = Path.GetFileName(fullPath),
                Extension = ext,
                SizeBytes = 1024
            };
        }

        private static string CreateTempDir(string suffix)
        {
            string dir = Path.Combine(Path.GetTempPath(), "StorageCleanerTests_" + suffix + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void WriteSizedFile(string path, int bytes)
        {
            File.WriteAllBytes(path, new byte[bytes]);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateDirectoryW(string lpPathName, IntPtr lpSecurityAttributes);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(
            IntPtr hFile,
            byte[] lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool RemoveDirectoryW(string lpPathName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool DeleteFileW(string lpFileName);

        private static void CreateExtendedDirectory(string path)
        {
            CreateDirectoryW(PathHelper.ToExtendedPath(path), IntPtr.Zero);
        }

        private static void WriteExtendedFile(string path, int byteCount)
        {
            const uint GenericWrite = 0x40000000;
            const uint CreateAlways = 2;
            const uint FileAttributeNormal = 0x80;

            IntPtr h = CreateFileW(PathHelper.ToExtendedPath(path), GenericWrite, 0, IntPtr.Zero, CreateAlways, FileAttributeNormal, IntPtr.Zero);
            if (h == new IntPtr(-1))
            {
                throw new IOException("CreateFileW failed with error " + Marshal.GetLastWin32Error());
            }
            try
            {
                byte[] buf = new byte[byteCount];
                uint written;
                WriteFile(h, buf, (uint)buf.Length, out written, IntPtr.Zero);
            }
            finally
            {
                CloseHandle(h);
            }
        }

        private static void DeleteTempDirForce(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string err;
                List<Win32Entry> entries = Win32Enumerator.EnumerateDirectory(path, out err);
                for (int i = 0; i < entries.Count; i++)
                {
                    Win32Entry e = entries[i];
                    if (e.IsReparsePoint)
                    {
                        RemoveDirectoryW(PathHelper.ToExtendedPath(e.FullPath));
                    }
                    else if (e.IsDirectory)
                    {
                        DeleteTempDirForce(e.FullPath);
                    }
                    else
                    {
                        DeleteFileW(PathHelper.ToExtendedPath(e.FullPath));
                    }
                }
                RemoveDirectoryW(PathHelper.ToExtendedPath(path));
            }
            catch
            {
            }
        }

        private static void TestCleanupProgressReporting()
        {
            string tempRoot = CreateTempDir("cleanup_progress");
            try
            {
                string tempZone = Path.Combine(tempRoot, "Temp");
                Directory.CreateDirectory(tempZone);
                string f1 = Path.Combine(tempZone, "one.tmp");
                string f2 = Path.Combine(tempZone, "two.tmp");
                WriteSizedFile(f1, 100);
                WriteSizedFile(f2, 250);

                SpyRecycleBinDeleter spy = new SpyRecycleBinDeleter();
                CleanupEngine engine = new CleanupEngine(new ClassificationEngine(RulesConfigLoader.CreateDefault()), spy);

                List<CleanupCandidateSnapshot> items = new List<CleanupCandidateSnapshot>
                {
                    new CleanupCandidateSnapshot { FullPath = f1, ExpectedSizeBytes = 100, ExpectedModifiedUtc = File.GetLastWriteTimeUtc(f1), Safety = SafetyLevel.SafeCandidate, Category = FileCategory.Temporary },
                    new CleanupCandidateSnapshot { FullPath = f2, ExpectedSizeBytes = 250, ExpectedModifiedUtc = File.GetLastWriteTimeUtc(f2), Safety = SafetyLevel.SafeCandidate, Category = FileCategory.Temporary }
                };

                List<CleanupProgress> updates = new List<CleanupProgress>();
                CleanupSummary summary = engine.MoveToRecycleBin(items, new SynchronousProgress<CleanupProgress>(delegate(CleanupProgress p)
                {
                    updates.Add(p);
                }));

                AssertEqual(2, summary.SucceededCount, "Both files should succeed");
                AssertTrue(updates.Count >= 2, "Progress updates should be emitted during cleanup");
                CleanupProgress last = updates[updates.Count - 1];
                AssertEqual(2, last.ProcessedCount, "Final ProcessedCount");
                AssertEqual(2, last.TotalCount, "Final TotalCount");
                AssertEqual(100.0, last.PercentComplete, "Final PercentComplete");
                AssertEqual(350L, last.ReclaimedBytes, "Final ReclaimedBytes");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestSafeModeOffBehavior()
        {
            string tempRoot = CreateTempDir("safe_mode_off");
            try
            {
                string dllPath = Path.Combine(tempRoot, "custom.dll");
                WriteSizedFile(dllPath, 128);

                SpyRecycleBinDeleter spy = new SpyRecycleBinDeleter();
                CleanupEngine engine = new CleanupEngine(new ClassificationEngine(RulesConfigLoader.CreateDefault()), spy);

                List<CleanupCandidateSnapshot> items = new List<CleanupCandidateSnapshot>
                {
                    new CleanupCandidateSnapshot
                    {
                        FullPath = @"C:\",
                        IsFolder = true,
                        ExpectedSizeBytes = 0,
                        Safety = SafetyLevel.Protected,
                        Category = FileCategory.System
                    },
                    new CleanupCandidateSnapshot
                    {
                        FullPath = dllPath,
                        IsFolder = false,
                        ExpectedSizeBytes = 128,
                        ExpectedModifiedUtc = File.GetLastWriteTimeUtc(dllPath),
                        Safety = SafetyLevel.Protected,
                        Category = FileCategory.System
                    }
                };

                CleanupSummary summary = engine.DeleteItems(items, null, false);
                AssertEqual(1, summary.SucceededCount, "Protected file should delete when SafeMode is OFF");
                AssertEqual(1, summary.FailedCount, "Drive root C:\\ must always remain blocked");
                AssertEqual(0, spy.DeletedFiles.Count, "SafeMode OFF must not send to Recycle Bin");
                AssertEqual(1, spy.PermanentDeletedFiles.Count, "SafeMode OFF must invoke permanent deletion");
                AssertEqual(dllPath, spy.PermanentDeletedFiles[0], "Deleted file path");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private static void TestRulesSaveAndReload()
        {
            string tempRoot = CreateTempDir("rules_save");
            try
            {
                string targetPath = Path.Combine(tempRoot, "rules.json");
                ClassificationRulesConfig cfg = RulesConfigLoader.CreateDefault();
                cfg.ProtectedPaths.Add(@"D:\CriticalBackup");
                cfg.TemporaryExtensions.Add(".customtmp");
                cfg.LargeFileThresholdMB = 333;

                string savedPath = RulesConfigLoader.Save(cfg, targetPath);
                AssertEqual(targetPath, savedPath, "Saved path should match target");

                ClassificationRulesConfig reloaded = RulesConfigLoader.LoadOrDefault(savedPath);
                AssertEqual(333, reloaded.LargeFileThresholdMB, "Reloaded LargeFileThresholdMB");
                AssertTrue(reloaded.ProtectedPaths.Contains(@"D:\CriticalBackup"), "Reloaded custom ProtectedPath");
                AssertTrue(reloaded.TemporaryExtensions.Contains(".customtmp"), "Reloaded custom TemporaryExtension");
            }
            finally
            {
                DeleteTempDirForce(tempRoot);
            }
        }

        private sealed class SynchronousProgress<T> : IProgress<T>
        {
            private readonly Action<T> _handler;
            public SynchronousProgress(Action<T> handler) { _handler = handler; }
            public void Report(T value) { _handler(value); }
        }

        private sealed class SpyRecycleBinDeleter : IRecycleBinDeleter, IPermanentDeleter
        {
            public readonly List<string> DeletedFiles = new List<string>();
            public readonly List<string> DeletedDirectories = new List<string>();
            public readonly List<string> PermanentDeletedFiles = new List<string>();
            public readonly List<string> PermanentDeletedDirectories = new List<string>();

            public void MoveFileToRecycleBin(string fullPath)
            {
                DeletedFiles.Add(fullPath);
            }

            public void MoveDirectoryToRecycleBin(string fullPath)
            {
                DeletedDirectories.Add(fullPath);
            }

            public void DeleteFilePermanently(string fullPath)
            {
                PermanentDeletedFiles.Add(fullPath);
            }

            public void DeleteDirectoryPermanently(string fullPath)
            {
                PermanentDeletedDirectories.Add(fullPath);
            }
        }
    }
}
