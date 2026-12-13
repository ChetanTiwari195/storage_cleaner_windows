using System;
using System.Collections.Generic;
using System.IO;
using StorageCleaner.Core.Models;

namespace StorageCleaner.Core.Services
{
    public sealed class DriveService
    {
        public List<DriveSummary> GetAvailableDrives()
        {
            List<DriveSummary> list = new List<DriveSummary>();
            DriveInfo[] drives = DriveInfo.GetDrives();

            foreach (DriveInfo drive in drives)
            {
                try
                {
                    if (!drive.IsReady)
                    {
                        continue;
                    }

                    if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable)
                    {
                        continue;
                    }

                    list.Add(new DriveSummary
                    {
                        Name = drive.Name,
                        RootPath = drive.RootDirectory.FullName,
                        VolumeLabel = drive.VolumeLabel,
                        DriveFormat = drive.DriveFormat,
                        DriveTypeName = drive.DriveType.ToString(),
                        TotalBytes = drive.TotalSize,
                        FreeBytes = drive.AvailableFreeSpace
                    });
                }
                catch
                {
                    // Skip drives that cannot be queried (e.g., locked BitLocker or disconnected media).
                }
            }

            return list;
        }
    }
}
