using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace StorageCleaner.Core.Services
{
    public sealed class Win32Entry
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public bool IsDirectory { get; set; }
        public bool IsReparsePoint { get; set; }
        public long SizeBytes { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime ModifiedUtc { get; set; }
        public DateTime LastAccessedUtc { get; set; }
    }

    public interface IDirectoryEnumerator
    {
        List<Win32Entry> EnumerateDirectory(string directoryPath, out string errorMessage);
    }

    public sealed class Win32DirectoryEnumerator : IDirectoryEnumerator
    {
        public List<Win32Entry> EnumerateDirectory(string directoryPath, out string errorMessage)
        {
            return Win32Enumerator.EnumerateDirectory(directoryPath, out errorMessage);
        }
    }

    public static class Win32Enumerator
    {
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);
        private const int ErrorFileNotFound = 2;
        private const int ErrorPathNotFound = 3;
        private const int ErrorAccessDenied = 5;
        private const int ErrorNoMoreFiles = 18;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WIN32_FIND_DATAW
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FindClose(IntPtr hFindFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string lpFileName);

        private const uint InvalidFileAttributes = 0xFFFFFFFF;

        public static bool EntryExists(string path, out bool isDirectory)
        {
            isDirectory = false;
            string extended = PathHelper.ToExtendedPath(path);
            uint attrs = GetFileAttributesW(extended);
            if (attrs == InvalidFileAttributes)
            {
                return false;
            }
            isDirectory = (attrs & (uint)FileAttributes.Directory) != 0;
            return true;
        }

        public static bool TryGetDirectoryModifiedUtc(string path, out DateTime modifiedUtc)
        {
            modifiedUtc = DateTime.MinValue;
            string norm = PathHelper.NormalizePath(path);
            if (norm.Length <= 3)
            {
                return false;
            }
            WIN32_FIND_DATAW data;
            IntPtr handle = FindFirstFileW(PathHelper.ToExtendedPath(norm), out data);
            if (handle == InvalidHandleValue)
            {
                return false;
            }
            try
            {
                if ((data.dwFileAttributes & (uint)FileAttributes.Directory) == 0)
                {
                    return false;
                }
                modifiedUtc = FileTimeToUtc(data.ftLastWriteTime);
                return true;
            }
            finally
            {
                FindClose(handle);
            }
        }

        public static bool TryGetFileMetadata(string path, out long sizeBytes, out DateTime modifiedUtc)
        {
            sizeBytes = 0;
            modifiedUtc = DateTime.MinValue;
            WIN32_FIND_DATAW data;
            IntPtr handle = FindFirstFileW(PathHelper.ToExtendedPath(path), out data);
            if (handle == InvalidHandleValue)
            {
                return false;
            }
            try
            {
                if ((data.dwFileAttributes & (uint)FileAttributes.Directory) != 0)
                {
                    return false;
                }
                sizeBytes = (((long)data.nFileSizeHigh) << 32) | (uint)data.nFileSizeLow;
                modifiedUtc = FileTimeToUtc(data.ftLastWriteTime);
                return true;
            }
            finally
            {
                FindClose(handle);
            }
        }

        public static List<Win32Entry> EnumerateDirectory(string directoryPath, out string errorMessage)
        {
            errorMessage = null;
            List<Win32Entry> results = new List<Win32Entry>();

            string normalized = PathHelper.NormalizePath(directoryPath);
            string searchPattern = PathHelper.ToExtendedPath(PathHelper.Combine(normalized, "*"));

            WIN32_FIND_DATAW findData;
            IntPtr handle = FindFirstFileW(searchPattern, out findData);
            if (handle == InvalidHandleValue)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == ErrorFileNotFound || err == ErrorNoMoreFiles)
                {
                    return results;
                }
                if (err == ErrorAccessDenied)
                {
                    errorMessage = "Access denied";
                }
                else if (err == ErrorPathNotFound)
                {
                    errorMessage = "Path not found";
                }
                else
                {
                    errorMessage = string.Format("Win32 error {0}", err);
                }
                return results;
            }

            try
            {
                do
                {
                    string name = findData.cFileName;
                    if (name == "." || name == "..")
                    {
                        continue;
                    }

                    FileAttributes attrs = (FileAttributes)findData.dwFileAttributes;
                    bool isDir = (attrs & FileAttributes.Directory) != 0;
                    bool isReparse = (attrs & FileAttributes.ReparsePoint) != 0;

                    long size = isDir
                        ? 0L
                        : (((long)findData.nFileSizeHigh) << 32) | (uint)findData.nFileSizeLow;

                    Win32Entry entry = new Win32Entry
                    {
                        Name = name,
                        FullPath = PathHelper.Combine(normalized, name),
                        IsDirectory = isDir,
                        IsReparsePoint = isReparse,
                        SizeBytes = size,
                        CreatedUtc = FileTimeToUtc(findData.ftCreationTime),
                        ModifiedUtc = FileTimeToUtc(findData.ftLastWriteTime),
                        LastAccessedUtc = FileTimeToUtc(findData.ftLastAccessTime)
                    };
                    results.Add(entry);
                }
                while (FindNextFileW(handle, out findData));
            }
            finally
            {
                FindClose(handle);
            }

            return results;
        }

        private static DateTime FileTimeToUtc(System.Runtime.InteropServices.ComTypes.FILETIME ft)
        {
            long raw = (((long)ft.dwHighDateTime) << 32) | (uint)ft.dwLowDateTime;
            if (raw <= 0)
            {
                return DateTime.MinValue;
            }
            try
            {
                return DateTime.FromFileTimeUtc(raw);
            }
            catch
            {
                return DateTime.MinValue;
            }
        }
    }
}
