using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public static class ScanExporter
    {
        public static void ExportToCsv(ScanResult result, string outputPath)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentNullException("outputPath");

            using (StreamWriter writer = new StreamWriter(outputPath, false, Encoding.UTF8))
            {
                writer.WriteLine("Name,FullPath,Extension,SizeBytes,SizeFormatted,Category,Classification,Safety,ModifiedUtc,RuleReason");
                for (int i = 0; i < result.AllFiles.Count; i++)
                {
                    ScannedFileItem f = result.AllFiles[i];
                    writer.WriteLine(string.Join(",",
                        CsvEscape(f.Name),
                        CsvEscape(f.FullPath),
                        CsvEscape(f.Extension),
                        f.SizeBytes.ToString(),
                        CsvEscape(PathHelper.FormatBytes(f.SizeBytes)),
                        CsvEscape(ClassificationEngine.GetCategoryDisplayName(f.Category)),
                        CsvEscape(f.ClassificationLabel),
                        CsvEscape(f.Safety.ToString()),
                        CsvEscape(f.ModifiedUtc == DateTime.MinValue ? string.Empty : f.ModifiedUtc.ToString("o")),
                        CsvEscape(f.RuleReason)));
                }
            }
        }

        public static void ExportToJson(ScanResult result, string outputPath)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentNullException("outputPath");

            List<object> filesPayload = new List<object>(result.AllFiles.Count);
            for (int i = 0; i < result.AllFiles.Count; i++)
            {
                ScannedFileItem f = result.AllFiles[i];
                filesPayload.Add(new
                {
                    name = f.Name,
                    fullPath = f.FullPath,
                    extension = f.Extension,
                    sizeBytes = f.SizeBytes,
                    category = f.Category.ToString(),
                    safety = f.Safety.ToString(),
                    modifiedUtc = f.ModifiedUtc == DateTime.MinValue ? null : f.ModifiedUtc.ToString("o"),
                    ruleReason = f.RuleReason
                });
            }

            List<object> emptyPayload = new List<object>(result.EmptyFolders.Count);
            for (int i = 0; i < result.EmptyFolders.Count; i++)
            {
                emptyPayload.Add(result.EmptyFolders[i].FullPath);
            }

            var payload = new
            {
                rootPath = result.RootPath,
                startedUtc = result.StartedUtc.ToString("o"),
                completedUtc = result.CompletedUtc.ToString("o"),
                durationSeconds = Math.Round(result.Duration.TotalSeconds, 2),
                wasCancelled = result.WasCancelled,
                totalScannedBytes = result.TotalScannedBytes,
                totalRecoverableBytes = result.TotalRecoverableBytes,
                totalFilesCount = result.TotalFilesCount,
                totalFoldersCount = result.TotalFoldersCount,
                categoryStats = result.CategoryStats,
                emptyFolders = emptyPayload,
                files = filesPayload
            };

            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            File.WriteAllText(outputPath, serializer.Serialize(payload), Encoding.UTF8);
        }

        private static string CsvEscape(string value)
        {
            if (string.IsNullOrEmpty(value)) return "\"\"";
            bool needsQuotes = value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) >= 0;
            string escaped = value.Replace("\"", "\"\"");
            return needsQuotes ? ("\"" + escaped + "\"") : escaped;
        }
    }
}
