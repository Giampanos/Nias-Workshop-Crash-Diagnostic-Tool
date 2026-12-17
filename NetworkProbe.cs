using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Text;

namespace NiasDiagnostic
{
    internal sealed class NetworkAdapterInfo
    {
        public string Name = "";
        public string AdapterType = "";
        public string Mac = "";
        public string[] Addresses = new string[0];
        public string[] Gateways = new string[0];
        public string[] Dns = new string[0];
        public bool Dhcp;
        public ulong Speed;
        public int Status;
        public bool HasConfig;
    }

    public static class NetworkProbe
    {
        public static string Describe()
        {
            List<NetworkAdapterInfo> adapters = ReadAdapters();
            if (adapters.Count == 0)
                return "No active physical network adapters were reported.";

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < adapters.Count; i++)
            {
                NetworkAdapterInfo adapter = adapters[i];
                if (i > 0) sb.AppendLine();
                sb.AppendLine(adapter.Name);

                List<string> facts = new List<string>();
                facts.Add(Kind(adapter));
                string status = StatusText(adapter.Status);
                if (!string.IsNullOrEmpty(status)) facts.Add(status);
                if (adapter.Speed > 0) facts.Add(SpeedText(adapter.Speed));
                if (adapter.HasConfig) facts.Add(adapter.Dhcp ? "DHCP" : "Static IP");
                sb.AppendLine(string.Join(" \u00B7 ", facts.ToArray()));

                List<string> addresses = new List<string>();
                foreach (string address in adapter.Addresses)
                {
                    if (string.IsNullOrEmpty(address)) continue;
                    if (address.Contains(":"))
                        addresses.Add("IPv6 " + address);
                    else
                        addresses.Add("IPv4 " + address);
                }
                if (adapter.Gateways.Length > 0)
                    addresses.Add("Gateway " + string.Join(", ", adapter.Gateways));
                if (addresses.Count > 0)
                    sb.AppendLine(string.Join(" \u00B7 ", addresses.ToArray()));

                List<string> hardware = new List<string>();
                if (!string.IsNullOrEmpty(adapter.Mac)) hardware.Add("MAC " + adapter.Mac);
                if (adapter.Dns.Length > 0) hardware.Add("DNS " + string.Join(", ", adapter.Dns));
                if (hardware.Count > 0)
                    sb.AppendLine(string.Join(" \u00B7 ", hardware.ToArray()));
            }
            return sb.ToString().TrimEnd('\r', '\n');
        }

        static List<NetworkAdapterInfo> ReadAdapters()
        {
            List<NetworkAdapterInfo> result = new List<NetworkAdapterInfo>();
            try
            {
                Dictionary<string, NetworkAdapterInfo> configs =
                    new Dictionary<string, NetworkAdapterInfo>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                        "SELECT Index, MACAddress, IPAddress, DefaultIPGateway, DNSServerSearchOrder, " +
                        "DHCPEnabled FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True"))
                    using (ManagementObjectCollection items = searcher.Get())
                    {
                        foreach (ManagementObject item in items)
                        {
                            NetworkAdapterInfo config = new NetworkAdapterInfo();
                            config.HasConfig = true;
                            config.Mac = Text(item["MACAddress"]);
                            config.Addresses = Strings(item["IPAddress"]);
                            config.Gateways = Strings(item["DefaultIPGateway"]);
                            config.Dns = Strings(item["DNSServerSearchOrder"]);
                            config.Dhcp = ToLong(item["DHCPEnabled"]) != 0;
                            string index = Text(item["Index"]);
                            if (!string.IsNullOrEmpty(index)) configs[index] = config;
                        }
                    }
                }
                catch { }

                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(
                    "SELECT Index, Name, AdapterType, Speed, NetConnectionStatus, MACAddress " +
                    "FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True AND NetEnabled=True"))
                using (ManagementObjectCollection items = searcher.Get())
                {
                    foreach (ManagementObject item in items)
                    {
                        NetworkAdapterInfo adapter = new NetworkAdapterInfo();
                        adapter.Name = Text(item["Name"]);
                        if (string.IsNullOrEmpty(adapter.Name)) continue;
                        adapter.AdapterType = Text(item["AdapterType"]);
                        adapter.Speed = (ulong)ToLong(item["Speed"]);
                        adapter.Status = (int)ToLong(item["NetConnectionStatus"]);
                        adapter.Mac = Text(item["MACAddress"]);

                        NetworkAdapterInfo config;
                        if (configs.TryGetValue(Text(item["Index"]), out config))
                        {
                            adapter.Addresses = config.Addresses;
                            adapter.Gateways = config.Gateways;
                            adapter.Dns = config.Dns;
                            adapter.Dhcp = config.Dhcp;
                            adapter.HasConfig = config.HasConfig;
                            if (!string.IsNullOrEmpty(config.Mac)) adapter.Mac = config.Mac;
                        }
                        result.Add(adapter);
                    }
                }
            }
            catch { }

            result.Sort(delegate(NetworkAdapterInfo a, NetworkAdapterInfo b) {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        static string Kind(NetworkAdapterInfo adapter)
        {
            string text = (adapter.Name + " " + adapter.AdapterType).ToLowerInvariant();
            if (text.Contains("wi-fi") || text.Contains("wifi") || text.Contains("wireless") ||
                text.Contains("802.11")) return "Wi-Fi";
            if (text.Contains("bluetooth")) return "Bluetooth";
            if (text.Contains("usb")) return "USB Ethernet";
            if (text.Contains("ethernet") || adapter.AdapterType.Length > 0) return "Ethernet";
            return "Network";
        }

        static string StatusText(int status)
        {
            switch (status)
            {
                case 0: return "Disconnected";
                case 1: return "Connecting";
                case 2: return "Link up";
                case 3: return "Disconnected";
                case 4: return "Hardware missing";
                case 5: return "Hardware disabled";
                case 7: return "Media disconnected";
                case 8: return "Authenticating";
                case 9: return "Authentication succeeded";
                case 10: return "Authentication failed";
                case 11: return "Invalid address";
                case 12: return "Credentials required";
                default: return "";
            }
        }

        static string SpeedText(ulong bitsPerSecond)
        {
            if (bitsPerSecond <= 0) return "";
            double gbps = bitsPerSecond / 1000000000.0;
            if (gbps >= 1.0)
                return gbps.ToString("0.##", CultureInfo.InvariantCulture) + " Gbps";
            double mbps = bitsPerSecond / 1000000.0;
            if (mbps >= 1.0)
                return mbps.ToString("0.#", CultureInfo.InvariantCulture) + " Mbps";
            return (bitsPerSecond / 1000.0).ToString("0", CultureInfo.InvariantCulture) + " Kbps";
        }

        static string[] Strings(object value)
        {
            string[] values = value as string[];
            if (values == null) return new string[0];
            return values.Where(v => !string.IsNullOrEmpty(v)).ToArray();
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
    }
}
