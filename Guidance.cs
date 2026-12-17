using System;
using System.Drawing;
using System.Globalization;

namespace NiasDiagnostic
{
    public static class Guidance
    {
        public static void Explain(DiagnosticEvent item, out string cause, out string fixes)
        {
            string message = item.Message ?? "";
            string lower = ((item.Provider ?? "") + " " + message).ToLowerInvariant();
            string stopCode = item.BugCheck == 0 ? "" : Scanner.FormatCode(item.BugCheck);

            if (item.Category == "Unexpected Restarts")
            {
                bool crashed = item.BugCheck != 0;
                cause = crashed
                    ? "Most likely: Windows recorded stop code " + stopCode +
                      " before the restart, which points to a blue-screen crash. Event 41 confirms the unclean restart but does not identify the faulty component; the stop code or minidump is needed to narrow that down."
                    : "Most likely: Windows lost power or reset unexpectedly, or crashed too abruptly to save a stop code. Event 41/6008 records the unclean shutdown - it is not proof that the power supply is faulty. Nearby WHEA, disk, or blue-screen events can narrow down the cause.";
                fixes = crashed
                    ? "1. Open Reliability Monitor: press Win+R, type perfmon /rel, and press Enter. Select the red X at this time and note the blue-screen stop code.\r\n\r\n" +
                      "2. Check C:\\Windows\\Minidump for a file created at the same time. If a driver is named, update it from the PC/device maker; if the issue began after an update, use Device Manager \u2192 device \u2192 Properties \u2192 Driver \u2192 Roll Back Driver.\r\n\r\n" +
                      "3. Undo recent BIOS, memory (XMP/EXPO), CPU, or GPU overclock changes. Test one change at a time.\r\n\r\n" +
                      "4. If crashes continue or stop codes vary, run Windows Memory Diagnostic (Win+R \u2192 mdsched.exe) and check drive health. Back up important files first."
                    : "1. Open Reliability Monitor (Win+R \u2192 perfmon /rel) and inspect the red X at the restart time. Check the few minutes before it for blue-screen, WHEA, disk, or driver errors.\r\n\r\n" +
                      "2. If there is a blue-screen/bug check event, follow the Blue Screens guidance. If not, check the power cable/outlet and whether the PC or GPU is overheating under load.\r\n\r\n" +
                      "3. Return CPU, GPU, and memory overclocks/XMP/EXPO to default settings; temporarily disconnect recently added USB devices.\r\n\r\n" +
                      "4. If it happens during gaming/load, test with a known-good outlet and have the PSU, GPU power cables, and cooling checked. Event 41 alone cannot confirm which part is faulty.";
            }
            else if (item.Category == "Blue Screens")
            {
                cause = "Most likely: Windows stopped because of a driver, hardware fault, or low-level system error." +
                    (stopCode.Length == 0 ? "" : " Windows recorded stop code " + stopCode + ".") +
                    " The stop code and any named driver in this event/minidump are the strongest clues; this event alone may not identify the failing part.";
                fixes = "1. In Reliability Monitor (Win+R \u2192 perfmon /rel), open the failure at this time and write down the stop code and any driver filename shown.\r\n\r\n" +
                    "2. If it began after a driver/app update or new hardware, undo that change first. Otherwise install the latest stable driver from the PC/device manufacturer.\r\n\r\n" +
                    "3. Install pending Windows updates and restart. Check C:\\Windows\\Minidump for a dump from this crash; keep it available for a technician if the cause is unclear.\r\n\r\n" +
                    "4. If different stop codes keep appearing, back up files, then test memory (Win+R \u2192 mdsched.exe) and check drive health. Avoid repair commands on a drive that may be failing.";
            }
            else if (item.Category == "Application Errors")
            {
                cause = "Most likely: a desktop application crashed, hung, or hit a .NET runtime error. This is usually an application or its add-on/driver problem, not evidence that Windows itself blue-screened; compare the time with restarts before treating it as a cause.";
                fixes = "1. Read the event message for the application and faulting module name, then update or repair that application.\r\n\r\n" +
                    "2. If it began after an update, roll the application back or reinstall it. Remove recently added plug-ins.\r\n\r\n" +
                    "3. Install the latest stable graphics and chipset drivers from the PC/device maker; many crashing apps depend on them.\r\n\r\n" +
                    "4. If the app is not important, a single crash can be ignored. Repeated crashes on different apps can point to memory or storage problems, so test those next.";
            }
            else if (item.Category == "Hardware")
            {
                bool corrected = item.Id == 47 || lower.Contains("corrected");
                cause = corrected
                    ? "Most likely: Windows corrected a hardware-level error (WHEA) without crashing. Corrected warnings can be harmless, but repeated ones - especially on memory or PCIe - deserve attention."
                    : "Most likely: Windows detected a hardware-level error. The event message may identify a processor/cache, memory, or PCIe device; repeated errors, especially near crashes, need investigation.";
                fixes = "1. Copy the full event details and look in the message for the error source (processor/cache, memory, or PCI Express) to focus testing.\r\n\r\n" +
                    "2. If this started after BIOS tuning, restore default BIOS settings and temporarily disable CPU/GPU/RAM overclocks or XMP/EXPO.\r\n\r\n" +
                    "3. Install stable BIOS, chipset, and device updates from the motherboard/PC manufacturer. Do not flash BIOS during unstable power or if unsure of the correct model.\r\n\r\n" +
                    "4. For recurring errors, test memory and have the named device/CPU/board checked. Back up important files before further stress tests.";
            }
            else if (item.Category == "Storage")
            {
                cause = "Most likely: Windows had trouble communicating with a drive or storage controller. Repeated errors can mean a loose connection, controller/driver issue, or a failing drive. This event alone cannot tell which.";
                fixes = "1. Back up important files from the affected drive now. If it is clicking, disappearing, or extremely slow, stop using it and get help recovering the data.\r\n\r\n" +
                    "2. Note the drive/controller named in the event details. For a desktop, power off before reseating SATA data/power cables; never remove an NVMe drive while powered on.\r\n\r\n" +
                    "3. Check drive health with the drive maker's utility or Windows drive status. Install storage/chipset drivers from the PC or motherboard maker.\r\n\r\n" +
                    "4. After the backup and health check, run Windows Error Checking on the affected drive. Avoid repeated intensive scans if the drive may be failing.";
            }
            else if (item.Category == "System Activity")
            {
                cause = "Context event: Windows logged sleep, resume, boot, shutdown, or a requested restart. On its own this is usually normal activity; its value is showing what happened around a crash.";
                fixes = "1. Compare this time with any nearby unexpected restart or blue screen. A clean shutdown followed by a start is normal; an unexpected restart with no clean shutdown event is the one to investigate.\r\n\r\n" +
                    "2. If the PC sleeps or resumes right before a crash, update the chipset and storage drivers and check the Windows power settings.\r\n\r\n" +
                    "3. If a restart was requested just before a crash, note whether Windows Update or an installer initiated it.\r\n\r\n" +
                    "4. No action is needed for ordinary boot, sleep, and shutdown records.";
            }
            else if (item.Id == 4101 || (lower.Contains("display") && lower.Contains("driver")))
            {
                cause = "Most likely: the graphics driver timed out and Windows reset it. A recent driver change, GPU instability, overheating, or insufficient power can cause this; one isolated reset does not prove the GPU is damaged.";
                fixes = "1. If this began after a graphics-driver update, roll back the driver in Device Manager \u2192 Display adapters \u2192 your GPU \u2192 Properties \u2192 Driver \u2192 Roll Back Driver.\r\n\r\n" +
                    "2. Otherwise install a stable driver from NVIDIA, AMD, Intel, or your PC maker. Restart after installation; avoid third-party driver updater tools.\r\n\r\n" +
                    "3. Return GPU/CPU overclocks to default. Check GPU temperatures and fans during the workload that triggers the reset.\r\n\r\n" +
                    "4. If the PC also restarts or shuts off under load, stop stress testing and have GPU power cables and cooling checked.";
            }
            else if (item.Id == 161)
            {
                cause = "Most likely: Windows crashed but could not write the diagnostic dump, so the blue-screen cause may be missing. Low disk space or dump/paging-file settings are common reasons.";
                fixes = "1. Free several GB on the Windows drive and restart.\r\n\r\n" +
                    "2. Open System Properties \u2192 Advanced \u2192 Startup and Recovery \u2192 Settings. Set \"Write debugging information\" to Automatic memory dump.\r\n\r\n" +
                    "3. In Advanced System Settings \u2192 Performance \u2192 Advanced \u2192 Virtual memory, enable \"Automatically manage paging file size for all drives\".\r\n\r\n" +
                    "4. After the next blue screen, check C:\\Windows\\Minidump. This event explains missing crash evidence; it does not identify the original crash cause.";
            }
            else if (item.Id == 7000 || item.Id == 7001 || item.Id == 7026)
            {
                cause = "Most likely: a Windows service or driver could not start. This is often caused by an update, removed device, or software dependency; it is not automatically the cause of a blue screen or restart.";
                fixes = "1. Read the event message for the exact service/driver name and error code. If Windows otherwise works normally, note it but avoid disabling core Windows services.\r\n\r\n" +
                    "2. If it began after installing software or a device, update or repair that specific vendor app/driver. If it began after an update, roll back that driver in Device Manager.\r\n\r\n" +
                    "3. Check Windows Update and the PC/device manufacturer's support app for a corrected driver.\r\n\r\n" +
                    "4. If the same driver failure appears just before each crash, use its name as the lead; do not remove unrelated drivers.";
            }
            else
            {
                cause = "This Windows warning may be related, but a single event does not prove the root cause. Timing and the provider/message matter; warnings with no related symptoms are often harmless.";
                fixes = "1. Compare this event's time with the unexpected restart or blue screen. Prioritize errors in the minutes before it; events after a forced restart may be consequences, not causes.\r\n\r\n" +
                    "2. Review the provider, event ID, and full message using Copy guide & event details. Check whether it repeats at every crash.\r\n\r\n" +
                    "3. If the message names a device or driver and the problem began recently, update or roll back that specific item. Avoid changing BIOS settings based on one warning.\r\n\r\n" +
                    "4. If there are no symptoms and it appears once, monitor rather than making risky changes. Back up important files if crashes continue.";
            }
        }

        public static string FormatDate(DateTime time, bool detailed)
        {
            if (time == DateTime.MinValue) return "Date and time unavailable";
            return detailed
                ? time.ToString("MMMM d, yyyy 'at' h:mm:ss tt", CultureInfo.InvariantCulture)
                : time.ToString("MMM d, yyyy 'at' h:mm tt", CultureInfo.InvariantCulture);
        }

        public static Color SeverityColor(string level)
        {
            if (level == null) return Color.FromArgb(89, 226, 189);
            if (level.IndexOf("critical", StringComparison.OrdinalIgnoreCase) >= 0 ||
                level.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(255, 119, 119);
            if (level.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0)
                return Color.FromArgb(245, 189, 88);
            return Color.FromArgb(89, 226, 189);
        }
    }
}
