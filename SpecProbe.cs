using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace NiasDiagnostic
{
    // Memory, graphics, and monitor details for the PC Specs page.
    public static class SpecProbe
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DisplayDevice
        {
            public int cb;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
            public int StateFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DevMode
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public short SpecVersion;
            public short DriverVersion;
            public short Size;
            public short DriverExtra;
            public int Fields;
            public int PositionX;
            public int PositionY;
            public int DisplayOrientation;
            public int DisplayFixedOutput;
            public short Color;
            public short Duplex;
            public short YResolution;
            public short TTOption;
            public short Collate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
            public short LogPixels;
            public int BitsPerPel;
            public int PelsWidth;
            public int PelsHeight;
            public int DisplayFlags;
            public int DisplayFrequency;
            public int ICMMethod;
            public int ICMIntent;
            public int MediaType;
            public int DitherType;
            public int Reserved1;
            public int Reserved2;
            public int PanningWidth;
            public int PanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplayDevices(string device, uint deviceNumber,
            ref DisplayDevice displayDevice, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool EnumDisplaySettings(string deviceName, int modeNumber, ref DevMode devMode);

        sealed class MonitorRecord
        {
            public string HardwareCode = "";
            public string Name = "";
            public string ManufacturerCode = "";
            public long WidthCm;
            public long HeightCm;
            public int Connection = -1;
            public int Width;
            public int Height;
            public int RefreshRate;
            public bool Primary;
        }

        public static string DescribeMemory()
        {
            List<string> parts = new List<string>();
            long installed = 0;
            int modules = 0;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Capacity, Speed, ConfiguredClockSpeed, Manufacturer, PartNumber, " +
                    "DeviceLocator, BankLabel, SMBIOSMemoryType, MemoryType, FormFactor " +
                    "FROM Win32_PhysicalMemory"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        long capacity = WmiHelper.ToLong(item["Capacity"]);
                        installed += capacity;
                        modules++;

                        long speed = WmiHelper.ToLong(item["ConfiguredClockSpeed"]);
                        if (speed <= 0) speed = WmiHelper.ToLong(item["Speed"]);
                        string type = MapMemoryType(WmiHelper.ToLong(item["SMBIOSMemoryType"]),
                            WmiHelper.ToLong(item["MemoryType"]));
                        string form = MapFormFactor(WmiHelper.ToLong(item["FormFactor"]));

                        string first = FormatUtil.Bytes(capacity);
                        if (!string.IsNullOrEmpty(type) && speed > 0)
                            first += " " + type + "-" + speed.ToString(CultureInfo.InvariantCulture);
                        else if (!string.IsNullOrEmpty(type)) first += " " + type;
                        else if (speed > 0) first += " " + speed.ToString(CultureInfo.InvariantCulture) + " MHz";
                        if (!string.IsNullOrEmpty(form)) first += " " + form;
                        parts.Add(first);

                        List<string> detail = new List<string>();
                        string slot = WmiHelper.Text(item["DeviceLocator"]);
                        if (string.IsNullOrEmpty(slot)) slot = WmiHelper.Text(item["BankLabel"]);
                        if (!string.IsNullOrEmpty(slot)) detail.Add(slot);
                        string maker = WmiHelper.Text(item["Manufacturer"]);
                        if (!string.IsNullOrEmpty(maker) &&
                            !maker.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) detail.Add(maker);
                        string part = WmiHelper.Text(item["PartNumber"]);
                        if (!string.IsNullOrEmpty(part) &&
                            !part.Equals("Unknown", StringComparison.OrdinalIgnoreCase)) detail.Add(part);
                        if (detail.Count > 0) parts.Add("    " + string.Join(" \u00B7 ", detail.ToArray()));
                    }
                }
            }
            catch { }

            if (installed <= 0)
                installed = WmiHelper.ToLong(WmiHelper.Value(
                    "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem", "TotalPhysicalMemory"));
            if (installed <= 0 && parts.Count == 0) return "Not reported";

            int slots;
            long maxCapacityKb;
            ReadMemoryArray(out slots, out maxCapacityKb);
            StringBuilder sb = new StringBuilder();
            sb.Append(FormatUtil.Bytes(installed) + " installed");
            if (slots > 0 && modules > 0)
                sb.Append(" \u00B7 " + modules.ToString(CultureInfo.InvariantCulture) +
                    " of " + slots.ToString(CultureInfo.InvariantCulture) + " slots used");
            else if (modules > 0)
                sb.Append(" \u00B7 " + modules.ToString(CultureInfo.InvariantCulture) +
                    (modules == 1 ? " module" : " modules"));
            if (maxCapacityKb > 0)
                sb.Append(" \u00B7 max " + FormatUtil.Bytes(maxCapacityKb * 1024L));

            if (parts.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine();
                foreach (string part in parts) sb.AppendLine(part);
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }

        public static string DescribeGraphics()
        {
            List<string> blocks = new List<string>();
            Dictionary<string, long> dedicated = ReadDedicatedVideoMemory();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Name, AdapterRAM, DriverVersion, DriverDate, CurrentHorizontalResolution, " +
                    "CurrentVerticalResolution, CurrentRefreshRate, Status FROM Win32_VideoController"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        string name = WmiHelper.Text(item["Name"]);
                        if (string.IsNullOrEmpty(name)) continue;

                        long memory = 0;
                        long known;
                        if (dedicated.TryGetValue(name, out known)) memory = known;
                        else
                        {
                            long adapterRam = WmiHelper.ToLong(item["AdapterRAM"]);
                            if (adapterRam > 0 && adapterRam < 4294967295L) memory = adapterRam;
                        }

                        List<string> facts = new List<string>();
                        if (memory > 0) facts.Add(FormatUtil.Bytes(memory) + " VRAM");
                        string driver = WmiHelper.Text(item["DriverVersion"]);
                        if (!string.IsNullOrEmpty(driver))
                        {
                            string date = FormatDriverDate(item["DriverDate"]);
                            facts.Add("Driver " + driver + (string.IsNullOrEmpty(date) ? "" : " (" + date + ")"));
                        }
                        long width = WmiHelper.ToLong(item["CurrentHorizontalResolution"]);
                        long height = WmiHelper.ToLong(item["CurrentVerticalResolution"]);
                        long hz = WmiHelper.ToLong(item["CurrentRefreshRate"]);
                        if (width > 0 && height > 0)
                            facts.Add(width.ToString(CultureInfo.InvariantCulture) + " x " +
                                height.ToString(CultureInfo.InvariantCulture) +
                                (hz > 0 ? " @ " + hz.ToString(CultureInfo.InvariantCulture) + " Hz" : ""));
                        string status = WmiHelper.Text(item["Status"]);
                        if (!string.IsNullOrEmpty(status) &&
                            !status.Equals("OK", StringComparison.OrdinalIgnoreCase)) facts.Add(status);

                        StringBuilder block = new StringBuilder();
                        block.Append(name);
                        if (facts.Count > 0)
                            block.AppendLine().Append(string.Join(" \u00B7 ", facts.ToArray()));
                        blocks.Add(block.ToString());
                    }
                }
            }
            catch { }

            string monitors = DescribeMonitors();
            if (!string.IsNullOrEmpty(monitors)) blocks.Add(monitors);

            if (blocks.Count == 0) return "Not reported";
            return string.Join(Environment.NewLine + Environment.NewLine, blocks.ToArray());
        }

        static string DescribeMonitors()
        {
            Dictionary<string, MonitorRecord> edid = ReadEdidMonitors();
            List<MonitorRecord> monitors = ReadConnectedMonitors(edid);
            if (monitors.Count == 0)
                monitors = new List<MonitorRecord>(edid.Values);
            if (monitors.Count == 0) return "";

            StringBuilder sb = new StringBuilder();
            sb.Append("Monitors (" + monitors.Count.ToString(CultureInfo.InvariantCulture) + ")");
            foreach (MonitorRecord monitor in monitors)
            {
                sb.AppendLine();
                sb.Append(FormatMonitor(monitor));
            }
            return sb.ToString();
        }

        static List<MonitorRecord> ReadConnectedMonitors(Dictionary<string, MonitorRecord> edid)
        {
            List<MonitorRecord> monitors = new List<MonitorRecord>();
            try
            {
                DisplayDevice adapter = new DisplayDevice();
                adapter.cb = Marshal.SizeOf(typeof(DisplayDevice));
                for (uint i = 0; EnumDisplayDevices(null, i, ref adapter, 0); i++)
                {
                    adapter.cb = Marshal.SizeOf(typeof(DisplayDevice));
                    if ((adapter.StateFlags & 1) == 0) continue;

                    bool primary = (adapter.StateFlags & 4) != 0;
                    int width = 0, height = 0, hz = 0;
                    DevMode mode = new DevMode();
                    mode.Size = (short)Marshal.SizeOf(typeof(DevMode));
                    if (EnumDisplaySettings(adapter.DeviceName, -1, ref mode))
                    {
                        width = mode.PelsWidth;
                        height = mode.PelsHeight;
                        if (mode.DisplayFrequency > 1) hz = mode.DisplayFrequency;
                    }

                    bool added = false;
                    DisplayDevice device = new DisplayDevice();
                    device.cb = Marshal.SizeOf(typeof(DisplayDevice));
                    for (uint j = 0; EnumDisplayDevices(adapter.DeviceName, j, ref device, 0); j++)
                    {
                        device.cb = Marshal.SizeOf(typeof(DisplayDevice));
                        if ((device.StateFlags & 3) == 0) continue;

                        MonitorRecord record = new MonitorRecord();
                        record.HardwareCode = ParseMonitorCode(device.DeviceID);
                        MonitorRecord edidRecord;
                        if (record.HardwareCode.Length > 0 &&
                            edid.TryGetValue(record.HardwareCode, out edidRecord))
                        {
                            record.Name = edidRecord.Name;
                            record.ManufacturerCode = edidRecord.ManufacturerCode;
                            record.WidthCm = edidRecord.WidthCm;
                            record.HeightCm = edidRecord.HeightCm;
                            record.Connection = edidRecord.Connection;
                        }
                        if (string.IsNullOrEmpty(record.Name))
                            record.Name = WmiHelper.Text(device.DeviceString);
                        record.Width = width;
                        record.Height = height;
                        record.RefreshRate = hz;
                        record.Primary = primary;
                        monitors.Add(record);
                        added = true;
                    }
                    if (!added)
                    {
                        MonitorRecord record = new MonitorRecord();
                        record.Name = WmiHelper.Text(adapter.DeviceString);
                        record.Width = width;
                        record.Height = height;
                        record.RefreshRate = hz;
                        record.Primary = primary;
                        monitors.Add(record);
                    }
                }
            }
            catch { }
            return monitors;
        }

        static Dictionary<string, MonitorRecord> ReadEdidMonitors()
        {
            Dictionary<string, MonitorRecord> result = new Dictionary<string, MonitorRecord>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"root\wmi",
                    "SELECT InstanceName, UserFriendlyName, ManufacturerName FROM WmiMonitorID"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        string code = ParseMonitorCode(WmiHelper.Text(item["InstanceName"]));
                        if (code.Length == 0) continue;
                        MonitorRecord record;
                        if (!result.TryGetValue(code, out record))
                        {
                            record = new MonitorRecord();
                            record.HardwareCode = code;
                            result[code] = record;
                        }
                        string name = DecodeEdidText(item["UserFriendlyName"]);
                        if (name.Length > 0) record.Name = name;
                        string maker = DecodeEdidText(item["ManufacturerName"]);
                        if (maker.Length > 0) record.ManufacturerCode = maker;
                    }
                }
            }
            catch { }
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"root\wmi",
                    "SELECT InstanceName, MaxHorizontalImageSize, MaxVerticalImageSize " +
                    "FROM WmiMonitorBasicDisplayParams"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        string code = ParseMonitorCode(WmiHelper.Text(item["InstanceName"]));
                        MonitorRecord record;
                        if (code.Length > 0 && result.TryGetValue(code, out record))
                        {
                            record.WidthCm = WmiHelper.ToLong(item["MaxHorizontalImageSize"]);
                            record.HeightCm = WmiHelper.ToLong(item["MaxVerticalImageSize"]);
                        }
                    }
                }
            }
            catch { }
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    @"root\wmi",
                    "SELECT InstanceName, VideoOutputTechnology FROM WmiMonitorConnectionParams"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        string code = ParseMonitorCode(WmiHelper.Text(item["InstanceName"]));
                        MonitorRecord record;
                        if (code.Length > 0 && result.TryGetValue(code, out record))
                        {
                            object value = item["VideoOutputTechnology"];
                            if (value == null) continue;
                            try
                            {
                                record.Connection = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
            return result;
        }

        static string FormatMonitor(MonitorRecord monitor)
        {
            return FormatMonitorLine(monitor.Name, monitor.HardwareCode, monitor.ManufacturerCode,
                monitor.WidthCm, monitor.HeightCm, monitor.Width, monitor.Height,
                monitor.RefreshRate, monitor.Connection, monitor.Primary);
        }

        public static string FormatMonitorLine(string name, string hardwareCode, string manufacturerCode,
            long widthCm, long heightCm, int width, int height, int refreshRate,
            int connection, bool primary)
        {
            List<string> facts = new List<string>();
            if (widthCm > 0 && heightCm > 0)
            {
                double diagonal = Math.Sqrt(
                    widthCm * (double)widthCm + heightCm * (double)heightCm) / 2.54;
                if (diagonal > 0)
                    facts.Add(diagonal.ToString("0.#", CultureInfo.InvariantCulture) + " in");
            }
            if (width > 0 && height > 0)
                facts.Add(width.ToString(CultureInfo.InvariantCulture) + " x " +
                    height.ToString(CultureInfo.InvariantCulture) +
                    (refreshRate > 0
                        ? " @ " + refreshRate.ToString(CultureInfo.InvariantCulture) + " Hz"
                        : ""));
            string output = MapVideoOutput(connection);
            if (output.Length > 0) facts.Add(output);
            if (primary) facts.Add("Primary");

            string title = FormatMonitorName(name, hardwareCode, manufacturerCode);
            return facts.Count == 0 ? title : title + " \u00B7 " + string.Join(" \u00B7 ", facts.ToArray());
        }

        static string FormatMonitorName(string rawName, string hardwareCode, string manufacturerCode)
        {
            string name = (rawName ?? "").Trim();
            string brand = MonitorBrand(hardwareCode);
            if (brand.Length == 0) brand = MonitorBrand(manufacturerCode);
            bool generic = name.Length == 0 ||
                name.Equals("Generic PnP Monitor", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Generic Monitor", StringComparison.OrdinalIgnoreCase);
            if (generic)
            {
                if (brand.Length > 0 && !string.IsNullOrEmpty(hardwareCode))
                    return brand + " " + hardwareCode;
                if (name.Length > 0) return name;
                return string.IsNullOrEmpty(hardwareCode) ? "Monitor" : hardwareCode;
            }
            if (brand.Length > 0 &&
                name.IndexOf(brand, StringComparison.OrdinalIgnoreCase) < 0)
                return brand + " " + name;
            return name;
        }

        public static string MonitorBrand(string code)
        {
            switch ((code ?? "").Trim().ToUpperInvariant())
            {
                case "AUS": return "ASUS";
                case "GSM": return "LG";
                case "DEL": return "Dell";
                case "SAM": return "Samsung";
                case "HWP": return "HP";
                case "HPN": return "HP";
                case "LEN": return "Lenovo";
                case "ACR": return "Acer";
                case "BNQ": return "BenQ";
                case "AOC": return "AOC";
                case "VSC": return "ViewSonic";
                case "PHC": return "Philips";
                case "IVM": return "Iiyama";
                case "EIZ": return "EIZO";
                case "NEC": return "NEC";
                case "SNY": return "Sony";
                case "PAN": return "Panasonic";
                case "TCL": return "TCL";
                case "XMI": return "Xiaomi";
                case "HKC": return "HKC";
                case "MSI": return "MSI";
                case "GIG": return "Gigabyte";
                case "GBT": return "Gigabyte";
            }
            return "";
        }

        public static string ParseMonitorCode(string deviceId)
        {
            if (string.IsNullOrEmpty(deviceId)) return "";
            string[] parts = deviceId.Trim().Split('\\');
            if (parts.Length < 2) return "";
            string code = parts[1].Trim().ToUpperInvariant();
            if (code.Length < 3 || code.Length > 12) return "";
            return code;
        }

        public static string DecodeEdidText(object value)
        {
            if (value == null) return "";
            string direct = value as string;
            if (direct != null) return direct.Trim();
            Array array = value as Array;
            if (array == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (object part in array)
            {
                int code = (int)WmiHelper.ToLong(part);
                if (code <= 0) continue;
                sb.Append((char)code);
            }
            return sb.ToString().Trim();
        }

        public static string MapVideoOutput(int technology)
        {
            switch (technology)
            {
                case 0: return "VGA";
                case 1: return "S-Video";
                case 2: return "Composite";
                case 3: return "Component";
                case 4: return "DVI";
                case 5: return "HDMI";
                case 6: return "LVDS";
                case 9: return "SDI";
                case 10: return "DisplayPort";
                case 11: return "DisplayPort";
                case 12: return "UDI";
                case 13: return "UDI";
                case 14: return "SDTV";
                case 15: return "Miracast";
                case 16: return "Internal";
                case unchecked((int)0x80000000): return "Internal";
            }
            return "";
        }

        static void ReadMemoryArray(out int slots, out long maxCapacityKb)
        {
            slots = 0;
            maxCapacityKb = 0;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT MemoryDevices, MaxCapacity, MaxCapacityEx FROM Win32_PhysicalMemoryArray"))
                using (ManagementObjectCollection items = searcher.Get())
                    foreach (ManagementObject item in items)
                    {
                        slots += (int)WmiHelper.ToLong(item["MemoryDevices"]);
                        long capacity = WmiHelper.ToLong(item["MaxCapacityEx"]);
                        if (capacity <= 0) capacity = WmiHelper.ToLong(item["MaxCapacity"]);
                        if (capacity > maxCapacityKb) maxCapacityKb = capacity;
                    }
            }
            catch { }
        }

        static Dictionary<string, long> ReadDedicatedVideoMemory()
        {
            Dictionary<string, long> result = new Dictionary<string, long>(
                StringComparer.OrdinalIgnoreCase);
            try
            {
                using (RegistryKey displayClass = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (displayClass == null) return result;
                    foreach (string name in displayClass.GetSubKeyNames())
                    {
                        if (name.Length != 4) continue;
                        using (RegistryKey adapter = displayClass.OpenSubKey(name))
                        {
                            if (adapter == null) continue;
                            object description = adapter.GetValue("DriverDesc");
                            object size = adapter.GetValue("HardwareInformation.qwMemorySize");
                            if (description == null || size == null) continue;
                            long bytes;
                            if (!long.TryParse(Convert.ToString(size, CultureInfo.InvariantCulture),
                                out bytes) || bytes <= 0) continue;
                            result[Convert.ToString(description)] = bytes;
                        }
                    }
                }
            }
            catch { }
            return result;
        }

        static string FormatDriverDate(object value)
        {
            string text = WmiHelper.Text(value);
            if (text.Length < 8) return "";
            DateTime date;
            if (DateTime.TryParseExact(text.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date))
                return date.ToString("MMM yyyy", CultureInfo.InvariantCulture);
            return "";
        }

        static string MapMemoryType(long smbiosType, long legacyType)
        {
            switch (smbiosType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 22: return "DDR2 FB-DIMM";
                case 24: return "DDR3";
                case 26: return "DDR4";
                case 27: return "LPDDR";
                case 28: return "LPDDR2";
                case 29: return "LPDDR3";
                case 30: return "LPDDR4";
                case 34: return "DDR5";
                case 35: return "LPDDR5";
            }
            switch (legacyType)
            {
                case 20: return "DDR";
                case 21: return "DDR2";
                case 22: return "DDR2 FB-DIMM";
                case 24: return "DDR3";
            }
            return "";
        }

        static string MapFormFactor(long value)
        {
            switch (value)
            {
                case 8: return "DIMM";
                case 12: return "SODIMM";
                case 13: return "SRIMM";
                case 24: return "FB-DIMM";
                default: return "";
            }
        }
    }
}
