using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Text;

namespace NiasDiagnostic
{
    public sealed class StorageVolume
    {
        public string Letter = "";
        public string Label = "";
        public string FileSystem = "";
        public long TotalBytes;
        public long FreeBytes;
        public bool Virtual;
    }

    public sealed class StorageDisk
    {
        public int Index;
        public string Model = "";
        public string Media = "";
        public string Bus = "";
        public string Firmware = "";
        public string Health = "";
        public long SizeBytes;
        public int Partitions;
        public readonly List<StorageVolume> Volumes = new List<StorageVolume>();
    }

    internal sealed class PhysicalDiskInfo
    {
        public string Name = "";
        public long MediaType;
        public long BusType;
        public long HealthStatus;
        public long Size;
    }

    // Collects every physical drive plus its mounted volumes and free space.
    public static class StorageProbe
    {
        public static string Describe()
        {
            List<StorageVolume> volumes = ReadVolumes();
            List<StorageDisk> disks = new List<StorageDisk>();
            try { disks = ReadDisks(volumes); }
            catch { disks = new List<StorageDisk>(); }

            if (disks.Count == 0) return DescribeVolumesOnly(volumes);

            List<StorageVolume> assigned = new List<StorageVolume>();
            foreach (StorageDisk disk in disks) assigned.AddRange(disk.Volumes);
            List<StorageVolume> other = volumes.Where(v => !assigned.Contains(v)).ToList();
            foreach (StorageVolume volume in other) volume.Virtual = true;

            long diskBytes = 0;
            foreach (StorageDisk disk in disks) diskBytes += disk.SizeBytes;
            long freeBytes = 0;
            if (assigned.Count > 0)
                foreach (StorageVolume volume in assigned) freeBytes += volume.FreeBytes;
            else
                foreach (StorageVolume volume in volumes) freeBytes += volume.FreeBytes;

            StringBuilder sb = new StringBuilder();
            sb.Append(disks.Count == 1 ? "1 drive" : disks.Count + " drives");
            if (diskBytes > 0) sb.Append(" \u00B7 " + FormatSize(diskBytes) + " total");
            if (volumes.Count > 0)
                sb.Append(" \u00B7 " + (volumes.Count == 1 ? "1 volume" : volumes.Count + " volumes") +
                    " \u00B7 " + FormatSize(freeBytes) + " free");
            if (other.Count > 0)
                sb.Append(" \u00B7 " + other.Count + " virtual/network");

            bool firstDisk = true;
            foreach (StorageDisk disk in disks)
            {
                sb.AppendLine();
                if (firstDisk) sb.AppendLine();
                firstDisk = false;
                sb.AppendLine("Disk " + disk.Index + " \u00B7 " +
                    (string.IsNullOrEmpty(disk.Model) ? "Unknown drive" : disk.Model));

                List<string> facts = new List<string>();
                if (!string.IsNullOrEmpty(disk.Media)) facts.Add(disk.Media);
                if (!string.IsNullOrEmpty(disk.Bus)) facts.Add(disk.Bus);
                if (disk.SizeBytes > 0) facts.Add(FormatSize(disk.SizeBytes));
                if (!string.IsNullOrEmpty(disk.Health)) facts.Add("Health: " + disk.Health);
                if (disk.Partitions > 0)
                    facts.Add(disk.Partitions + (disk.Partitions == 1 ? " partition" : " partitions"));
                if (!string.IsNullOrEmpty(disk.Firmware)) facts.Add("Firmware " + disk.Firmware);
                sb.AppendLine(string.Join(" \u00B7 ", facts.ToArray()));

                if (disk.Volumes.Count == 0) sb.AppendLine("    No mounted volumes");
                else foreach (StorageVolume volume in disk.Volumes)
                    sb.AppendLine("    " + DescribeVolume(volume, false));
            }

            if (other.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Other volumes (virtual, network, or removable)");
                foreach (StorageVolume volume in other)
                    sb.AppendLine("    " + DescribeVolume(volume, true));
            }

            return sb.ToString().TrimEnd('\r', '\n');
        }

        static string DescribeVolumesOnly(List<StorageVolume> volumes)
        {
            if (volumes.Count == 0) return "No storage volumes were reported.";

            StringBuilder sb = new StringBuilder();
            long total = 0;
            long free = 0;
            foreach (StorageVolume volume in volumes)
            {
                total += volume.TotalBytes;
                free += volume.FreeBytes;
            }
            sb.Append(volumes.Count == 1 ? "1 volume" : volumes.Count + " volumes");
            if (total > 0) sb.Append(" \u00B7 " + FormatSize(total) + " total");
            if (free > 0) sb.Append(" \u00B7 " + FormatSize(free) + " free");

            foreach (StorageVolume volume in volumes)
            {
                sb.AppendLine();
                sb.AppendLine();
                sb.AppendLine("Disk volume " + volume.Letter);
                sb.AppendLine("    " + DescribeVolume(volume, false));
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }

        static string DescribeVolume(StorageVolume volume, bool virtualVolume)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(volume.Letter);
            if (!string.IsNullOrEmpty(volume.Label)) sb.Append(" " + volume.Label);
            sb.Append(" (" + (string.IsNullOrEmpty(volume.FileSystem) ? "unknown file system" : volume.FileSystem) +
                (virtualVolume ? ", virtual or network" : "") + ")");
            sb.Append(" \u2014 " + FormatSize(volume.FreeBytes) + " free of " + FormatSize(volume.TotalBytes));
            if (volume.TotalBytes > 0)
                sb.Append(" (" + (volume.FreeBytes * 100.0 / volume.TotalBytes)
                    .ToString("0", CultureInfo.InvariantCulture) + "% free)");
            return sb.ToString();
        }

        static List<StorageVolume> ReadVolumes()
        {
            List<StorageVolume> result = new List<StorageVolume>();
            try
            {
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable)
                            continue;
                        if (!drive.IsReady) continue;
                        StorageVolume volume = new StorageVolume();
                        volume.Letter = drive.Name.TrimEnd('\\');
                        try { volume.FileSystem = drive.DriveFormat ?? ""; }
                        catch { volume.FileSystem = ""; }
                        try { volume.Label = drive.VolumeLabel ?? ""; }
                        catch { volume.Label = ""; }
                        try { volume.TotalBytes = drive.TotalSize; }
                        catch { volume.TotalBytes = 0; }
                        try { volume.FreeBytes = drive.AvailableFreeSpace; }
                        catch { volume.FreeBytes = 0; }
                        if (volume.TotalBytes > 0) result.Add(volume);
                    }
                    catch { }
                }
            }
            catch { }
            result.Sort(delegate(StorageVolume a, StorageVolume b) {
                return string.Compare(a.Letter, b.Letter, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        static List<StorageDisk> ReadDisks(List<StorageVolume> volumes)
        {
            Dictionary<string, PhysicalDiskInfo> physical = ReadPhysicalDisks();
            List<StorageDisk> disks = new List<StorageDisk>();
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                "SELECT Index, Model, Size, InterfaceType, MediaType, FirmwareRevision, " +
                "Status, Partitions, DeviceID FROM Win32_DiskDrive"))
            using (ManagementObjectCollection items = searcher.Get())
            {
                foreach (ManagementObject item in items)
                {
                    StorageDisk disk = new StorageDisk();
                    disk.Index = (int)ToLong(item["Index"]);
                    disk.Model = Text(item["Model"]);
                    disk.SizeBytes = ToLong(item["Size"]);
                    disk.Partitions = (int)ToLong(item["Partitions"]);
                    disk.Firmware = Text(item["FirmwareRevision"]);
                    string deviceId = Text(item["DeviceID"]);
                    string status = Text(item["Status"]);
                    string interfaceType = Text(item["InterfaceType"]);
                    string mediaType = Text(item["MediaType"]);

                    PhysicalDiskInfo physicalDisk;
                    if (physical.TryGetValue(disk.Index.ToString(CultureInfo.InvariantCulture), out physicalDisk))
                    {
                        if (!string.IsNullOrEmpty(physicalDisk.Name)) disk.Model = physicalDisk.Name;
                        disk.Media = MapMedia(physicalDisk.MediaType);
                        disk.Bus = MapBus(physicalDisk.BusType);
                        disk.Health = MapHealth(physicalDisk.HealthStatus);
                        if (physicalDisk.Size > 0) disk.SizeBytes = physicalDisk.Size;
                    }
                    if (string.IsNullOrEmpty(disk.Media)) disk.Media = GuessMedia(disk.Model, mediaType);
                    if (string.IsNullOrEmpty(disk.Bus)) disk.Bus = NormalizeBus(interfaceType);
                    if (string.IsNullOrEmpty(disk.Health)) disk.Health = NormalizeHealth(status);
                    disk.Volumes.AddRange(VolumesForDisk(deviceId, volumes));
                    disks.Add(disk);
                }
            }
            disks.Sort(delegate(StorageDisk a, StorageDisk b) { return a.Index.CompareTo(b.Index); });
            return disks;
        }

        static Dictionary<string, PhysicalDiskInfo> ReadPhysicalDisks()
        {
            Dictionary<string, PhysicalDiskInfo> result = new Dictionary<string, PhysicalDiskInfo>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "root\\Microsoft\\Windows\\Storage",
                    "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, Size FROM MSFT_PhysicalDisk"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        PhysicalDiskInfo info = new PhysicalDiskInfo();
                        info.Name = Text(item["FriendlyName"]);
                        info.MediaType = ToLong(item["MediaType"]);
                        info.BusType = ToLong(item["BusType"]);
                        info.HealthStatus = item["HealthStatus"] == null ? -1 : ToLong(item["HealthStatus"]);
                        info.Size = ToLong(item["Size"]);
                        string id = Text(item["DeviceId"]);
                        if (!string.IsNullOrEmpty(id)) result[id] = info;
                    }
                }
            }
            catch { }
            return result;
        }

        static List<StorageVolume> VolumesForDisk(string deviceId, List<StorageVolume> volumes)
        {
            List<StorageVolume> result = new List<StorageVolume>();
            if (string.IsNullOrEmpty(deviceId)) return result;
            try
            {
                string partitionQuery = "ASSOCIATORS OF {Win32_DiskDrive.DeviceID='" +
                    deviceId.Replace("'", "''") + "'} WHERE AssocClass=Win32_DiskDriveToDiskPartition";
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(partitionQuery))
                using (ManagementObjectCollection partitions = searcher.Get())
                {
                    foreach (ManagementObject partition in partitions)
                    {
                        string partitionId = Text(partition["DeviceID"]);
                        if (string.IsNullOrEmpty(partitionId)) continue;
                        try
                        {
                            string logicalQuery = "ASSOCIATORS OF {Win32_DiskPartition.DeviceID='" +
                                partitionId.Replace("'", "''") + "'} WHERE AssocClass=Win32_LogicalDiskToPartition";
                            using (ManagementObjectSearcher logicalSearcher = new ManagementObjectSearcher(logicalQuery))
                            using (ManagementObjectCollection logicals = logicalSearcher.Get())
                            {
                                foreach (ManagementObject logical in logicals)
                                {
                                    string letter = Text(logical["DeviceID"]);
                                    StorageVolume volume = volumes.FirstOrDefault(v =>
                                        v.Letter.Equals(letter, StringComparison.OrdinalIgnoreCase));
                                    if (volume != null && !result.Contains(volume)) result.Add(volume);
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return result;
        }

        static string Text(object value)
        {
            return value == null ? "" : Convert.ToString(value).Trim();
        }

        static long ToLong(object value)
        {
            if (value == null) return 0;
            try { return Convert.ToInt64(value, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        static string MapMedia(long value)
        {
            switch (value)
            {
                case 3: return "HDD";
                case 4: return "SSD";
                case 5: return "SCM";
                default: return "";
            }
        }

        static string GuessMedia(string model, string mediaType)
        {
            string text = (model + " " + mediaType).ToUpperInvariant();
            if (text.Contains("SSD") || text.Contains("NVME") || text.Contains("SOLID STATE")) return "SSD";
            return "";
        }

        static string MapBus(long value)
        {
            switch (value)
            {
                case 1: return "SCSI";
                case 2: return "ATAPI";
                case 3: return "ATA";
                case 4: return "FireWire";
                case 6: return "Fibre Channel";
                case 7: return "USB";
                case 8: return "RAID";
                case 9: return "iSCSI";
                case 10: return "SAS";
                case 11: return "SATA";
                case 12: return "SD";
                case 13: return "MMC";
                case 14: return "Virtual";
                case 15: return "File-backed virtual";
                case 16: return "Storage Spaces";
                case 17: return "NVMe";
                case 18: return "SCM";
                case 19: return "UFS";
                default: return "";
            }
        }

        static string MapHealth(long value)
        {
            switch (value)
            {
                case 0: return "Healthy";
                case 1: return "Warning";
                case 2: return "Unhealthy";
                default: return "";
            }
        }

        static string NormalizeBus(string interfaceType)
        {
            if (string.IsNullOrEmpty(interfaceType)) return "";
            if (interfaceType.Equals("IDE", StringComparison.OrdinalIgnoreCase)) return "ATA";
            return interfaceType;
        }

        static string NormalizeHealth(string status)
        {
            if (string.IsNullOrEmpty(status)) return "";
            return status.Equals("OK", StringComparison.OrdinalIgnoreCase) ? "Healthy" : status;
        }

        static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "unknown size";
            double gigabytes = bytes / (1024.0 * 1024.0 * 1024.0);
            if (gigabytes >= 1024.0)
                return (gigabytes / 1024.0).ToString("0.##", CultureInfo.InvariantCulture) + " TB";
            return gigabytes.ToString("0.#", CultureInfo.InvariantCulture) + " GB";
        }
    }
}
