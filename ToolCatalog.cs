namespace NiasDiagnostic
{
    public sealed class ToolDefinition
    {
        public readonly string Label;
        public readonly string Description;
        public readonly string Target;
        public readonly string Args;
        public readonly bool Admin;

        public ToolDefinition(string label, string description, string target, string args, bool admin)
        {
            Label = label;
            Description = description;
            Target = target;
            Args = args;
            Admin = admin;
        }
    }

    public sealed class ToolGroupDefinition
    {
        public readonly string Title;
        public readonly int Columns;
        public readonly ToolDefinition[] Tools;

        public ToolGroupDefinition(string title, int columns, ToolDefinition[] tools)
        {
            Title = title;
            Columns = columns;
            Tools = tools;
        }
    }

    // Every shortcut shown on the System & Tools page.
    public static class ToolCatalog
    {
        public static readonly ToolGroupDefinition[] Groups = {
            Group("WINDOWS TOOLS", 2,
                Tool("Event Viewer", "Open the classic Windows event viewer.",
                    "eventvwr.msc", "", false),
                Tool("Reliability Monitor", "Review reliability history and crash timeline.",
                    "perfmon.exe", "/rel", false),
                Tool("Resource Monitor", "Live CPU, memory, disk, and network activity.",
                    "resmon.exe", "", false),
                Tool("Services", "Check Windows services and startup failures.",
                    "services.msc", "", false),
                Tool("Device Manager", "Check devices with warnings and update drivers.",
                    "devmgmt.msc", "", false),
                Tool("Disk Management", "Inspect disks, partitions, and volumes.",
                    "diskmgmt.msc", "", false),
                Tool("System Information", "View detailed hardware and OS details.",
                    "msinfo32.exe", "", false),
                Tool("DirectX Diagnostic (DXDiag)", "Check display and DirectX driver details.",
                    "dxdiag.exe", "", false),
                Tool("Windows Update", "Check for Windows and optional driver updates.",
                    "ms-settings:windowsupdate", "", false),
                Tool("Windows Update history", "See which updates were installed recently.",
                    "ms-settings:windowsupdate-history", "", false),
                Tool("Task Manager", "Check running processes and live resource use.",
                    "taskmgr.exe", "", false),
                Tool("System Configuration", "Safe Mode, boot options, and startup services.",
                    "msconfig.exe", "", false),
                Tool("System Restore", "Roll back recent driver, update, or app changes.",
                    "rstrui.exe", "", false),
                Tool("Task Scheduler", "Find tasks that restart or shut down the PC.",
                    "taskschd.msc", "", false),
                Tool("Computer Management", "Manage devices, disks, services, and events.",
                    "compmgmt.msc", "", false),
                Tool("Network Connections", "Check adapter status and connection details.",
                    "ncpa.cpl", "", false),
                Tool("Startup Apps", "Disable apps that start with Windows.",
                    "ms-settings:startupapps", "", false),
                Tool("Power & sleep settings", "Review sleep, hibernate, and power settings.",
                    "ms-settings:powersleep", "", false),
                Tool("Programs and Features", "Review installed apps and recent changes.",
                    "appwiz.cpl", "", false),
                Tool("Security and Maintenance", "See issues Windows is already flagging.",
                    "wscui.cpl", "", false),
                Tool("Recovery", "Open Advanced startup and recovery options.",
                    "ms-settings:recovery", "", false),
                Tool("Disk Cleanup", "Free space so Windows can write crash dumps.",
                    "cleanmgr.exe", "", false),
                Tool("Performance Options", "Paging file and virtual memory settings.",
                    "SystemPropertiesPerformance.exe", "", false),
                Tool("Optimize Drives", "Storage maintenance and SSD TRIM.",
                    "dfrgui.exe", "", false)
            ),
            Group("REPAIR & DIAGNOSTICS", 2,
                Tool("Memory Diagnostic", "Test RAM; Windows may ask to restart.",
                    "mdsched.exe", "", true),
                Tool("Check system files (SFC)", "Scan and repair protected Windows files.",
                    "cmd.exe", "/k sfc /scannow", true),
                Tool("DISM ScanHealth", "Check component store for corruption.",
                    "cmd.exe", "/k DISM /Online /Cleanup-Image /ScanHealth", true),
                Tool("Repair Windows image (DISM)", "Repair the Windows component store.",
                    "cmd.exe", "/k DISM /Online /Cleanup-Image /RestoreHealth", true),
                Tool("Check system drive", "Run a scan without scheduling a repair.",
                    "cmd.exe", "/k chkdsk %SystemDrive% /scan", true),
                Tool("Power efficiency report", "Create a power and sleep report on Desktop.",
                    "cmd.exe", "/k \"cd /d %USERPROFILE%\\Desktop && powercfg /energy\"", true),
                Tool("System diagnostics report", "Collect a full health report in 60 seconds.",
                    "perfmon.exe", "/report", true),
                Tool("Last wake source", "Show what device or timer last woke the PC.",
                    "cmd.exe", "/k powercfg /lastwake", true),
                Tool("Available sleep states", "Show supported sleep and hibernate states.",
                    "cmd.exe", "/k powercfg /a", true),
                Tool("Sleep blockers", "Show what is preventing sleep.",
                    "cmd.exe", "/k powercfg /requests", true),
                Tool("Active wake timers", "List timers that can wake the PC.",
                    "cmd.exe", "/k powercfg /waketimers", true),
                Tool("Wake-capable devices", "List devices allowed to wake the PC.",
                    "cmd.exe", "/k powercfg /devicequery wake_armed", true),
                Tool("Battery report", "Save a laptop battery health report.",
                    "cmd.exe", "/k powercfg /batteryreport", false),
                Tool("Sleep study", "Run a laptop sleep and wake study.",
                    "cmd.exe", "/k powercfg /sleepstudy", true),
                Tool("List installed drivers", "Show driver names, versions, and paths.",
                    "cmd.exe", "/k driverquery /v", false),
                Tool("List driver packages", "List third-party and OEM driver packages.",
                    "cmd.exe", "/k pnputil /enum-drivers", true),
                Tool("Problem devices only", "List devices with warnings or errors.",
                    "powershell.exe",
                    "-NoExit -Command \"Get-PnpDevice | Where-Object { $_.Status -ne 'OK' } | Format-Table Status,Class,FriendlyName,InstanceId -Auto\"",
                    false),
                Tool("Drive health (SMART/NVMe)", "Show drive wear, temperature, and errors.",
                    "powershell.exe",
                    "-NoExit -Command \"Get-PhysicalDisk | Get-StorageReliabilityCounter | Format-List *\"",
                    true),
                Tool("Boot configuration", "Show boot settings and Safe Mode flags.",
                    "cmd.exe", "/k bcdedit /enum {current}", true),
                Tool("Installed updates", "List installed hotfixes, newest first.",
                    "powershell.exe",
                    "-NoExit -Command \"Get-HotFix | Sort-Object InstalledOn -Descending | Format-Table -Auto\"",
                    false),
                Tool("Component store size", "Check if component cleanup is recommended.",
                    "cmd.exe", "/k DISM /Online /Cleanup-Image /AnalyzeComponentStore", true),
                Tool("Dirty-bit check", "Check if the system drive needs repair.",
                    "cmd.exe", "/k fsutil dirty query %SystemDrive%", true),
                Tool("Memory test results", "Read latest Memory Diagnostic results.",
                    "powershell.exe",
                    "-NoExit -Command \"$e=Get-WinEvent -FilterHashtable @{LogName='System'; ProviderName='Microsoft-Windows-MemoryDiagnostics-Results'} -MaxEvents 5 -ErrorAction SilentlyContinue; if($e){$e | Format-List TimeCreated,Id,Message}else{'No Windows Memory Diagnostic results were found in the System log.'}\"",
                    false),
                Tool("Recovery environment status", "Check if Windows Recovery is enabled.",
                    "cmd.exe", "/k reagentc /info", true)
            ),
            Group("CRASH DUMPS & ANALYSIS", 2,
                Tool("Restart as administrator", "Relaunch with access to crash dumps and MEMORY.DMP.",
                    "admin", "", false),
                Tool("Open minidump folder", "Browse C:\\Windows\\Minidump, if it exists.",
                    "explorer.exe", @"C:\Windows\Minidump", false),
                Tool("Open MEMORY.DMP location", "Browse for the configured dump file.",
                    "explorer.exe", @"/select,C:\Windows\MEMORY.DMP", false),
                Tool("Open CrashDumps folder", "Browse application crash dumps for this user.",
                    "explorer.exe", @"%LOCALAPPDATA%\CrashDumps", false),
                Tool("Open LiveKernelReports", "Browse Windows live kernel and hardware reports.",
                    "explorer.exe", @"C:\Windows\LiveKernelReports", false),
                Tool("Open WER report archive", "Browse archived Windows Error Reporting crash reports.",
                    "explorer.exe", @"%ProgramData%\Microsoft\Windows\WER\ReportArchive", false),
                Tool("Open WER report queue", "Browse pending Windows Error Reporting crash reports.",
                    "explorer.exe", @"%ProgramData%\Microsoft\Windows\WER\ReportQueue", false),
                Tool("Open user WER archive", "Browse per-user archived crash reports.",
                    "explorer.exe", @"%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive", false),
                Tool("Open current user Startup folder", "Browse shortcuts launched at sign-in for this user.",
                    "explorer.exe", @"%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup", false),
                Tool("Open all users Startup folder", "Browse machine-wide startup shortcuts.",
                    "explorer.exe", @"%ProgramData%\Microsoft\Windows\Start Menu\Programs\StartUp", false),
                Tool("Startup and Recovery settings", "Configure dumps and automatic restart.",
                    "SystemPropertiesAdvanced.exe", "", true),
                Tool("WinDbg dump-analysis guide", "Open Microsoft\u2019s dump-analysis guide.",
                    "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/analyzing-a-kernel-mode-dump-file-with-windbg",
                    "", false),
                Tool("BlueScreenView (NirSoft)", "Open the publisher\u2019s page for this optional utility.",
                    "https://www.nirsoft.net/utils/blue_screen_view.html", "", false)
            ),
            Group("THIRD-PARTY UTILITIES", 2,
                Tool("WhoCrashed (Resplendence)",
                    "Reads crash dumps and gives a plain-English driver suspect list; complements BlueScreenView.",
                    "https://www.resplendence.com/whocrashed", "", false),
                Tool("MemTest86 (PassMark)",
                    "Deeper bootable RAM test than Windows Memory Diagnostic; run from a USB stick before replacing hardware.",
                    "https://www.memtest86.com/", "", false),
                Tool("CrystalDiskInfo",
                    "Readable SMART/NVMe drive health, temperature, and wear.",
                    "https://crystalmark.info/en/software/crystaldiskinfo/", "", false),
                Tool("HWiNFO",
                    "Temperatures, voltages, fan speeds, and power sensors.",
                    "https://www.hwinfo.com/", "", false),
                Tool("GPU-Z",
                    "GPU temperatures, clocks, power draw, BIOS, and driver details.",
                    "https://www.techpowerup.com/gpuz/", "", false),
                Tool("LatencyMon",
                    "Identifies drivers causing DPC latency, stutter, or audio dropouts.",
                    "https://www.resplendence.com/latencymon", "", false),
                Tool("Display Driver Uninstaller (DDU)",
                    "Advanced: clean GPU driver removal. Use Safe Mode and have the driver installer ready first.",
                    "https://www.wagnardsoft.com/", "", false),
                Tool("OCCT",
                    "Advanced stress test for CPU, GPU, RAM, and power; monitor temperatures and back up important files first.",
                    "https://www.ocbase.com/", "", false),
                Tool("Prime95",
                    "Advanced CPU/RAM torture test; can overheat hardware, so monitor temperatures and stop if unstable.",
                    "https://www.mersenne.org/download/", "", false),
                Tool("FurMark",
                    "Advanced GPU stress test; heats the GPU quickly, so check cooling and stop if artifacts appear.",
                    "https://geeks3d.com/furmark/", "", false)
            )
        };

        static ToolDefinition Tool(string label, string description, string target, string args, bool admin)
        {
            return new ToolDefinition(label, description, target, args, admin);
        }

        static ToolGroupDefinition Group(string title, int columns, params ToolDefinition[] tools)
        {
            return new ToolGroupDefinition(title, columns, tools);
        }
    }
}
