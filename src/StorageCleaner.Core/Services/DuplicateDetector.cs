using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public sealed class DuplicateDetector
    {
        private const int PartialBufferBytes = 4096;

        public Task<List<DuplicateGroup>> FindDuplicatesAsync(
            IEnumerable<ScannedFileItem> files,
            long minimumFileSizeBytes,
            CancellationToken cancellationToken)
        {
            return Task.Run(delegate
            {
                return FindDuplicatesInternal(files, minimumFileSizeBytes, cancellationToken);
            });
        }

        private static List<DuplicateGroup> FindDuplicatesInternal(
            IEnumerable<ScannedFileItem> files,
            long minimumFileSizeBytes,
            CancellationToken cancellationToken)
        {
            List<DuplicateGroup> groups = new List<DuplicateGroup>();
            if (files == null) return groups;

            long minBytes = Math.Max(1L, minimumFileSizeBytes);

            // Stage 1: Group non-protected files by exact size.
            Dictionary<long, List<ScannedFileItem>> bySize = new Dictionary<long, List<ScannedFileItem>>();
            foreach (ScannedFileItem item in files)
            {
                if (cancellationToken.IsCancellationRequested) return groups;
                if (item == null || item.IsFolder) continue;
                if (item.Safety == SafetyLevel.Protected) continue;
                if (item.SizeBytes < minBytes) continue;

                List<ScannedFileItem> bucket;
                if (!bySize.TryGetValue(item.SizeBytes, out bucket))
                {
                    bucket = new List<ScannedFileItem>();
                    bySize[item.SizeBytes] = bucket;
                }
                bucket.Add(item);
            }

            // Stage 2: Partial hash (head + tail) for size-matching candidates.
            foreach (KeyValuePair<long, List<ScannedFileItem>> sizeBucket in bySize)
            {
                if (cancellationToken.IsCancellationRequested) return groups;
                if (sizeBucket.Value.Count < 2) continue;

                Dictionary<string, List<ScannedFileItem>> byPartial = new Dictionary<string, List<ScannedFileItem>>(StringComparer.Ordinal);
                for (int i = 0; i < sizeBucket.Value.Count; i++)
                {
                    if (cancellationToken.IsCancellationRequested) return groups;
                    ScannedFileItem item = sizeBucket.Value[i];
                    string partialHash = ComputePartialSha256(item.FullPath, item.SizeBytes);
                    if (string.IsNullOrEmpty(partialHash)) continue;

                    List<ScannedFileItem> pBucket;
                    if (!byPartial.TryGetValue(partialHash, out pBucket))
                    {
                        pBucket = new List<ScannedFileItem>();
                        byPartial[partialHash] = pBucket;
                    }
                    pBucket.Add(item);
                }

                // Stage 3: Full SHA-256 hash only when partial hashes match.
                foreach (KeyValuePair<string, List<ScannedFileItem>> partialBucket in byPartial)
                {
                    if (cancellationToken.IsCancellationRequested) return groups;
                    if (partialBucket.Value.Count < 2) continue;

                    Dictionary<string, List<ScannedFileItem>> byFull = new Dictionary<string, List<ScannedFileItem>>(StringComparer.Ordinal);
                    for (int i = 0; i < partialBucket.Value.Count; i++)
                    {
                        if (cancellationToken.IsCancellationRequested) return groups;
                        ScannedFileItem item = partialBucket.Value[i];
                        string fullHash = ComputeFullSha256(item.FullPath);
                        if (string.IsNullOrEmpty(fullHash)) continue;

                        List<ScannedFileItem> fBucket;
                        if (!byFull.TryGetValue(fullHash, out fBucket))
                        {
                            fBucket = new List<ScannedFileItem>();
                            byFull[fullHash] = fBucket;
                        }
                        fBucket.Add(item);
                    }

                    foreach (KeyValuePair<string, List<ScannedFileItem>> fullBucket in byFull)
                    {
                        if (fullBucket.Value.Count < 2) continue;

                        List<ScannedFileItem> sortedCopies = fullBucket.Value
                            .OrderBy(delegate(ScannedFileItem f) { return f.ModifiedUtc; })
                            .ThenBy(delegate(ScannedFileItem f) { return f.FullPath; }, StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        DuplicateGroup dupGroup = new DuplicateGroup
                        {
                            Hash = fullBucket.Key,
                            FileSizeBytes = sizeBucket.Key,
                            Files = sortedCopies
                        };
                        groups.Add(dupGroup);
                    }
                }
            }

            groups.Sort(delegate(DuplicateGroup a, DuplicateGroup b)
            {
                int cmp = b.WastedBytes.CompareTo(a.WastedBytes);
                if (cmp != 0) return cmp;
                return string.Compare(a.SampleName, b.SampleName, StringComparison.OrdinalIgnoreCase);
            });

            return groups;
        }

        private static string ComputePartialSha256(string path, long sizeBytes)
        {
            try
            {
                using (FileStream fs = OpenReadStream(path))
                using (SHA256 sha = SHA256.Create())
                {
                    if (sizeBytes <= PartialBufferBytes * 2)
                    {
                        return BytesToHex(sha.ComputeHash(fs));
                    }

                    byte[] head = new byte[PartialBufferBytes];
                    int headRead = ReadExact(fs, head, PartialBufferBytes);

                    fs.Seek(-PartialBufferBytes, SeekOrigin.End);
                    byte[] tail = new byte[PartialBufferBytes];
                    int tailRead = ReadExact(fs, tail, PartialBufferBytes);

                    sha.TransformBlock(head, 0, headRead, head, 0);
                    sha.TransformFinalBlock(tail, 0, tailRead);
                    return BytesToHex(sha.Hash);
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ComputeFullSha256(string path)
        {
            try
            {
                using (FileStream fs = OpenReadStream(path))
                using (SHA256 sha = SHA256.Create())
                {
                    return BytesToHex(sha.ComputeHash(fs));
                }
            }
            catch
            {
                return null;
            }
        }

        private static FileStream OpenReadStream(string path)
        {
            // Try regular path first, fall back to extended path for >260 char paths if supported.
            try
            {
                return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
            }
            catch (PathTooLongException)
            {
                return new FileStream(PathHelper.ToExtendedPath(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536);
            }
        }

        private static int ReadExact(Stream stream, byte[] buffer, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = stream.Read(buffer, total, count - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }

        private static string BytesToHex(byte[] hash)
        {
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
            {
                sb.Append(hash[i].ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
