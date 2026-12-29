using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace NiasDiagnostic
{
    // Lightweight dependency-free checks for the parsers and classification rules.
    // Run with test.ps1; exits with the number of failures.
    public static class ParserTests
    {
        static int failures;

        public static int Main()
        {
            TestNumbers();
            TestEventBugChecks();
            TestCategoriesAndTitles();
            TestGrouping();
            TestDumpHeaders();
            TestGuidanceAndReport();
            TestDiagnosisText();
            TestTimeRanges();
            TestEventDetailsAndImport();
            TestServiceEnrichment();
            TestWheaDetails();
            TestPowerAndShutdownDetails();
            TestApplicationDetails();
            TestWerAndSystemDetails();
            TestBootFirmwareDetails();
            TestStorageDeviceDetails();
            TestGenericDetails();
            TestToolCatalog();
            TestAboutInfo();
            TestUpdateChecker();
            TestSpecMonitors();
            TestEvidenceFoundation();
            TestEvidenceXmlImport();
            TestIncidentBuilder();
            TestReportUpgrade();
            TestEventSearch();
            TestDiagnosisUpgrade();
            Console.WriteLine();
            Console.WriteLine(failures == 0 ? "All tests passed." : failures + " test(s) failed.");
            return failures;
        }

        static void TestNumbers()
        {
            uint value;
            Check("hex 0x9C", CrashParser.TryParseHex("0x9C", out value) && value == 0x9C, Format(value));
            Check("decimal 156", CrashParser.TryParseNumber("156", out value) && value == 0x9C, Format(value));
            Check("code formatting", Scanner.FormatCode(0x9C) == "0x0000009C", Scanner.FormatCode(0x9C));
        }

        static void TestEventBugChecks()
        {
            DiagnosticEvent kernelPower = new DiagnosticEvent {
                Id = 41, Log = "System", Provider = "Microsoft-Windows-Kernel-Power",
                Level = "Critical", Message = "The system has rebooted without cleanly shutting down."
            };
            kernelPower.Data.Add("156");
            uint code;
            Check("event 41 data", Scanner.TryGetBugCheck(kernelPower, out code) && code == 0x9C, Format(code));
            Check("event 41 title", Scanner.Title(kernelPower) == "Unexpected restart / power loss", Scanner.Title(kernelPower));

            DiagnosticEvent wer = new DiagnosticEvent {
                Id = 1001, Log = "System", Provider = "Microsoft-Windows-WER-SystemErrorReporting",
                Level = "Error",
                Message = "The computer has rebooted from a bugcheck. The bugcheck was: 0x0000009c (0x0000000000000000)."
            };
            Check("WER bugcheck", Scanner.TryGetBugCheck(wer, out code) && code == 0x9C, Format(code));

            DiagnosticEvent named = new DiagnosticEvent {
                Id = 1001, Log = "System", Provider = "Microsoft-Windows-WER-SystemErrorReporting",
                Level = "Error", Message = "BugCheckCode: 0x00000124"
            };
            Check("named bugcheck", Scanner.TryGetBugCheck(named, out code) && code == 0x124, Format(code));

            DiagnosticEvent app = new DiagnosticEvent {
                Id = 1001, Log = "Application", Provider = "Windows Error Reporting",
                Level = "Information", Message = "Fault bucket, bugcheck was: 0x0000009c"
            };
            Check("application 1001 ignored", !Scanner.TryGetBugCheck(app, out code), Format(code));
        }

        static void TestCategoriesAndTitles()
        {
            DiagnosticEvent crash = new DiagnosticEvent {
                Id = 1001, Log = "System", Provider = "WER", Level = "Error", BugCheck = 0x9C,
                Message = "bugcheck"
            };
            Check("bugcheck category", Scanner.Category(crash) == "Blue Screens", Scanner.Category(crash));
            Check("bugcheck title", Scanner.Title(crash) == "Blue screen 0x0000009C", Scanner.Title(crash));

            DiagnosticEvent app = new DiagnosticEvent { Id = 1000, Log = "Application", Provider = "Application Error" };
            Check("application category", Scanner.Category(app) == "Application Errors", Scanner.Category(app));
            Check("application title", Scanner.Title(app) == "Application crash", Scanner.Title(app));

            DiagnosticEvent storage = new DiagnosticEvent { Id = 51, Log = "System", Provider = "Disk" };
            Check("storage category", Scanner.Category(storage) == "Storage", Scanner.Category(storage));

            DiagnosticEvent hardware = new DiagnosticEvent { Id = 47, Log = "System", Provider = "Microsoft-Windows-WHEA-Logger" };
            Check("hardware category", Scanner.Category(hardware) == "Hardware", Scanner.Category(hardware));
            Check("hardware title", Scanner.Title(hardware) == "Corrected hardware error (WHEA)", Scanner.Title(hardware));

            DiagnosticEvent display = new DiagnosticEvent { Id = 4101, Log = "System", Provider = "Display" };
            Check("driver category", Scanner.Category(display) == "Drivers & Services", Scanner.Category(display));
            Check("driver title", Scanner.Title(display) == "Display driver reset", Scanner.Title(display));

            DiagnosticEvent update = new DiagnosticEvent {
                Id = 19, Log = "System", Provider = "Microsoft-Windows-WindowsUpdateClient",
                Message = "Installation Successful: Windows successfully installed an update."
            };
            Check("update 19 is not hardware", Scanner.Category(update) != "Hardware", Scanner.Category(update));

            DiagnosticEvent ntfs = new DiagnosticEvent {
                Id = 98, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Information",
                Message = "Volume Boot is healthy. No action is needed."
            };
            Check("NTFS 98 category", Scanner.Category(ntfs) == "Storage", Scanner.Category(ntfs));
            Check("NTFS 98 title", Scanner.Title(ntfs) == "NTFS volume health check", Scanner.Title(ntfs));

            DiagnosticEvent cpuPower = new DiagnosticEvent {
                Id = 55, Log = "System", Provider = "Microsoft-Windows-Kernel-Processor-Power",
                Level = "Information", Message = "Processor 27 exposes power management capabilities."
            };
            Check("CPU power 55 not storage", Scanner.Category(cpuPower) != "Storage", Scanner.Category(cpuPower));
            Check("CPU power 55 not corruption", Scanner.Title(cpuPower) != "NTFS corruption detected", Scanner.Title(cpuPower));

            DiagnosticEvent tpm = new DiagnosticEvent {
                Id = 18, Log = "System", Provider = "TPM", Level = "Information",
                Message = "The TPM provisioning/status check will run."
            };
            Check("TPM 18 not storage", Scanner.Category(tpm) != "Storage", Scanner.Category(tpm));

            DiagnosticEvent winlogon = new DiagnosticEvent {
                Id = 7001, Log = "System", Provider = "Microsoft-Windows-Winlogon", Level = "Information",
                Message = "User Logon Notification for Customer Experience Improvement Program"
            };
            Check("Winlogon 7001 not service failure",
                Scanner.Title(winlogon) != "Service or driver failed to start", Scanner.Title(winlogon));

            DiagnosticEvent hyperV = new DiagnosticEvent {
                Id = 41, Log = "System", Provider = "Microsoft-Windows-Hyper-V-Hypervisor",
                Level = "Error", Message = "Hypervisor launch failed; Either VMX not present or not enabled in BIOS."
            };
            Check("Hyper-V 41 is not a restart", Scanner.Category(hyperV) != "Unexpected Restarts", Scanner.Category(hyperV));
            Check("Hyper-V 41 title", Scanner.Title(hyperV) != "Unexpected restart / power loss", Scanner.Title(hyperV));

            DiagnosticEvent kernelPower = new DiagnosticEvent {
                Id = 41, Log = "System", Provider = "Microsoft-Windows-Kernel-Power",
                Level = "Critical", Message = "The system has rebooted without cleanly shutting down."
            };
            Check("Kernel-Power 41 is a restart", Scanner.Category(kernelPower) == "Unexpected Restarts", Scanner.Category(kernelPower));
        }

        static void TestGrouping()
        {
            DiagnosticEvent first = new DiagnosticEvent {
                Id = 41, Log = "System", Provider = "Kernel-Power", Level = "Critical",
                Message = "restart", Time = new DateTime(2026, 1, 1, 10, 0, 0),
                Category = "Unexpected Restarts", Title = "Unexpected restart / power loss"
            };
            DiagnosticEvent second = new DiagnosticEvent {
                Id = 41, Log = "System", Provider = "Kernel-Power", Level = "Critical",
                Message = "restart", Time = new DateTime(2026, 1, 2, 10, 0, 0),
                Category = "Unexpected Restarts", Title = "Unexpected restart / power loss"
            };
            List<EventGroup> groups = Scanner.Group(new[] { first, second });
            Check("group count", groups.Count == 1, groups.Count.ToString(CultureInfo.InvariantCulture));
            Check("group occurrences", groups[0].Events.Count == 2, groups[0].Events.Count.ToString(CultureInfo.InvariantCulture));
            Check("group latest", groups[0].Latest == second, groups[0].Latest.Time.ToString("s"));
        }

        static void TestDumpHeaders()
        {
            string folder = Path.Combine(Path.GetTempPath(), "NiasDiagnosticTests");
            Directory.CreateDirectory(folder);
            string page = Path.Combine(folder, "PAGE64.dmp");
            string mdmp = Path.Combine(folder, "MDMP.dmp");
            try
            {
                byte[] header = new byte[0x100];
                Put(header, 0, Encoding.ASCII.GetBytes("PAGE"));
                Put(header, 4, Encoding.ASCII.GetBytes("DU64"));
                Put(header, 0x38, BitConverter.GetBytes(0x3Bu));
                Put(header, 0x40, BitConverter.GetBytes((ulong)1));
                File.WriteAllBytes(page, header);
                DumpInfo pageDump = CrashParser.AnalyzeDump(page);
                Check("PAGE bugcheck", pageDump.BugCheck == 0x3B, pageDump.Note);
                Check("PAGE kind", pageDump.Kind.Contains("64-bit"), pageDump.Kind);

                byte[] dump = new byte[0x200];
                Put(dump, 0, Encoding.ASCII.GetBytes("MDMP"));
                Put(dump, 8, BitConverter.GetBytes(2));
                Put(dump, 12, BitConverter.GetBytes((uint)0x20));
                Put(dump, 0x20, BitConverter.GetBytes((uint)7));
                Put(dump, 0x24, BitConverter.GetBytes((uint)2));
                Put(dump, 0x28, BitConverter.GetBytes((uint)0x100));
                Put(dump, 0x2C, BitConverter.GetBytes((uint)26));
                Put(dump, 0x30, BitConverter.GetBytes((uint)36));
                Put(dump, 0x34, BitConverter.GetBytes((uint)0x120));
                Put(dump, 0x100, BitConverter.GetBytes((ushort)9));
                Put(dump, 0x120, BitConverter.GetBytes(0x7Eu));
                Put(dump, 0x124, BitConverter.GetBytes((ulong)0x1234));
                File.WriteAllBytes(mdmp, dump);
                DumpInfo mini = CrashParser.AnalyzeDump(mdmp);
                Check("MDMP bugcheck", mini.BugCheck == 0x7E, mini.Note);
                Check("MDMP parameters", mini.Params.Length == 1 && mini.Params[0] == "0x1234",
                    string.Join(", ", mini.Params));
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
            }
        }

        static void TestGuidanceAndReport()
        {
            DiagnosticEvent item = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error",
                Message = "Faulting application demo.exe", Time = new DateTime(2026, 1, 1, 9, 30, 0),
                Category = "Application Errors", Title = "Application crash"
            };
            string cause, fixes;
            Guidance.Explain(item, out cause, out fixes);
            Check("guidance cause", cause.Length > 40, cause);
            Check("guidance fixes", fixes.StartsWith("1."), fixes);

            List<DiagnosticEvent> events = new List<DiagnosticEvent> { item };
            Dictionary<string, string> info = new Dictionary<string, string>();
            info["Processor"] = "Test CPU";
            string json = ReportBuilder.BuildJson(events, info, "last 7 days", false, "");
            Check("json finding", json.Contains("\"eventId\": 1000"), json.Length.ToString(CultureInfo.InvariantCulture));
            Check("json spec", json.Contains("\"Processor\": \"Test CPU\""), "missing specification");
            string text = ReportBuilder.Build(events, info, "last 7 days", false, "");
            Check("text report", text.Contains("PC SPECIFICATIONS") && text.Contains("Likely cause:"), "missing sections");
            Check("json escapes", ReportBuilder.BuildJson(events, info, "last \"7\" days", false, "").Contains("last \\\"7\\\" days"), "quote not escaped");
        }

        static void TestDiagnosisText()
        {
            DiagnosticEvent item = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error",
                Message = "Faulting application demo.exe", Time = new DateTime(2026, 1, 1, 9, 30, 0),
                Category = "Application Errors", Title = "Application crash",
                Details = "App Name: demo.exe\r\nException Code: c0000005 (Access violation)"
            };
            string details = DiagnosisText.FormatEventDetails(item);
            Check("diagnosis details", details.Contains("Provider: Application Error") &&
                details.Contains("Event ID: 1000") && details.Contains("App Name: demo.exe"), details);
            EventGroup group = new EventGroup();
            group.Events.Add(item);
            string clipboard = DiagnosisText.BuildClipboard(group);
            Check("clipboard diagnosis", clipboard.Contains("Event: Application crash") &&
                clipboard.Contains("LIKELY CAUSE") && clipboard.Contains("RECOMMENDED FIXES") &&
                clipboard.Contains("STRUCTURED EVENT FIELDS"), clipboard);
        }

        static void TestTimeRanges()
        {
            Check("time ranges count", TimeRanges.All.Length == 13,
                TimeRanges.All.Length.ToString(CultureInfo.InvariantCulture));
            Check("time range default",
                TimeRanges.DefaultIndex >= 0 && TimeRanges.DefaultIndex < TimeRanges.All.Length &&
                TimeRanges.At(TimeRanges.DefaultIndex).Name == "7 days",
                TimeRanges.At(TimeRanges.DefaultIndex).Name);
            bool valid = true;
            for (int i = 0; i < TimeRanges.All.Length; i++)
            {
                TimeRangeOption option = TimeRanges.All[i];
                if (option.Minutes <= 0 || string.IsNullOrEmpty(option.Name)) valid = false;
                if (i > 0 && option.Minutes <= TimeRanges.All[i - 1].Minutes) valid = false;
            }
            Check("time ranges ordered", valid, "invalid range table");
            Check("time range clamp", TimeRanges.At(-5) == TimeRanges.All[0] &&
                TimeRanges.At(999) == TimeRanges.All[TimeRanges.All.Length - 1], "clamp failed");
        }

        static void TestEventDetailsAndImport()
        {
            string folder = Path.Combine(Path.GetTempPath(), "NiasDiagnosticImportTests");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "System.xml");
            string xml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<Events xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\">" +
                "<Event><System><Provider Name=\"Application Error\"/><EventID>1000</EventID>" +
                "<Level>2</Level><TimeCreated SystemTime=\"2026-12-16T09:04:31.0000000Z\"/>" +
                "<Channel>Application</Channel></System><EventData>" +
                "<Data Name=\"AppName\">demo.exe</Data><Data Name=\"ExceptionCode\">c0000005</Data>" +
                "<Data Name=\"FaultingOffset\">000011f0</Data></EventData></Event>" +
                "<Event><System><Provider Name=\"Microsoft-Windows-WHEA-Logger\"/><EventID>17</EventID>" +
                "<Level>3</Level><TimeCreated SystemTime=\"2026-12-01T09:54:22.0000000Z\"/>" +
                "<Channel>System</Channel></System><EventData>" +
                "<Data Name=\"ErrorSource\">4</Data><Data Name=\"Bus\">0x0</Data>" +
                "<Data Name=\"VendorID\">0x8086</Data></EventData></Event>" +
                "<Event><System><Provider Name=\"Microsoft-Windows-WindowsUpdateClient\"/><EventID>19</EventID>" +
                "<Level>4</Level><TimeCreated SystemTime=\"2026-12-01T09:54:22.0000000Z\"/>" +
                "<Channel>System</Channel></System><EventData><Data Name=\"UpdateTitle\">Routine update</Data></EventData></Event>" +
                "</Events>";
            try
            {
                File.WriteAllText(file, xml, Encoding.UTF8);
                string note;
                List<DiagnosticEvent> loaded = EventLogImporter.ReadFile(file, out note);
                Check("xml import count", loaded.Count == 2, loaded.Count + " / " + note);
                Check("xml import app category", loaded.Any(e => e.Id == 1000 && e.Category == "Application Errors"), note);
                Check("xml import details", loaded.Any(e => e.Id == 1000 &&
                    e.Details.Contains("App Name: demo.exe") &&
                    e.Details.Contains("Exception Code: c0000005 (Access violation)")), "missing labelled fields");
                Check("xml import whea", loaded.Any(e => e.Id == 17 && e.Category == "Hardware" &&
                    e.Details.Contains("Vendor ID: 0x8086")), note);
                Check("xml import noise skipped", !loaded.Any(e => e.Id == 19), note);
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
            }

            DiagnosticEvent live = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error"
            };
            live.Data.Add("demo.exe");
            live.Data.Add("1.0.0.0");
            live.Data.Add("66bb1e92");
            live.Data.Add("demo.exe");
            live.Data.Add("1.0.0.0");
            live.Data.Add("66bb1e92");
            live.Data.Add("c0000409");
            string fallback = EventLogImporter.BuildDetails(live, "");
            Check("positional details", fallback.Contains("Application: demo.exe") &&
                fallback.Contains("Exception Code: c0000409") && fallback.Contains("fast fail"), fallback);
            string fields = "Driver Name Length: 51\r\nDriver Name: HID\\VID_B58E&PID_9E84\r\n" +
                "Failure Name: \\Driver\\WUDFRd";
            Check("detail field driver", EventLogImporter.FindField(fields, "Driver Name") ==
                "HID\\VID_B58E&PID_9E84", EventLogImporter.FindField(fields, "Driver Name"));
            Check("detail field failure", EventLogImporter.FindField(fields, "Failure Name") ==
                "\\Driver\\WUDFRd", EventLogImporter.FindField(fields, "Failure Name"));
            Check("detail field missing", EventLogImporter.FindField(fields, "Vendor") == "", "expected empty");
        }

        static void TestServiceEnrichment()
        {
            ServiceLookup.ServiceInfo udf = ServiceLookup.Find("WUDFRd");
            Check("service lookup driver", udf.Found && udf.DisplayName.Length > 0 &&
                udf.Type.Contains("driver") && udf.StartMode.Length > 0 &&
                udf.ImagePath.IndexOf("WUDFRd.sys", StringComparison.OrdinalIgnoreCase) >= 0 &&
                udf.ImagePath.IndexOf("%SystemRoot%\\%SystemRoot%",
                    StringComparison.OrdinalIgnoreCase) < 0,
                ServiceLookup.Describe(udf));
            ServiceLookup.ServiceInfo missing = ServiceLookup.Find("NiasWorkshopMissingService");
            Check("service lookup missing", !missing.Found &&
                ServiceLookup.Describe(missing).Contains("not found"),
                ServiceLookup.Describe(missing));
            ServiceLookup.ServiceInfo sample = new ServiceLookup.ServiceInfo {
                Name = "demo", DisplayName = "Demo Driver", Type = "kernel driver",
                StartMode = "system start", ImagePath = @"%SystemRoot%\System32\drivers\demo.sys",
                Found = true
            };
            Check("service describe", ServiceLookup.Describe(sample) ==
                "Demo Driver (kernel driver, system start, %SystemRoot%\\System32\\drivers\\demo.sys)",
                ServiceLookup.Describe(sample));
            string[] split = ServiceLookup.SplitNames("\r\ndam\r\nWUDFRd");
            Check("service split names", split.Length == 2 && split[0] == "dam" && split[1] == "WUDFRd",
                string.Join(",", split));
            Check("service clean driver path", ServiceLookup.CleanName(@"\Driver\WUDFRd") == "WUDFRd",
                ServiceLookup.CleanName(@"\Driver\WUDFRd"));

            DiagnosticEvent scm = new DiagnosticEvent {
                Id = 7026, Log = "System", Provider = "Service Control Manager", Level = "Information"
            };
            string xml = "<Event xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\">" +
                "<System><Provider Name=\"Service Control Manager\"/><EventID>7026</EventID>" +
                "<Level>4</Level><Channel>System</Channel></System><EventData>" +
                "<Data Name=\"param1\">dam</Data></EventData></Event>";
            string details = EventLogImporter.BuildDetails(scm, xml);
            Check("scm 7026 details", details.Contains("Failed service/driver: dam") &&
                details.Contains("Service/driver details:") &&
                !details.Contains("param 1"), details);
            Check("scm 7026 search field",
                EventLogImporter.FindField(details, "Failed service/driver") == "dam", details);
            scm.Data.Add("\r\ndam");
            string positional = EventLogImporter.BuildDetails(scm, "");
            Check("scm 7026 positional", positional.Contains("Failed service/driver: dam"),
                positional);

            DiagnosticEvent failed = new DiagnosticEvent {
                Id = 7000, Log = "System", Provider = "Service Control Manager"
            };
            failed.Data.Add("NiasWorkshopMissingService");
            failed.Data.Add("%%2147942402");
            string serviceDetails = EventLogImporter.BuildDetails(failed, "");
            Check("scm 7000 details", serviceDetails.Contains("Failed service: NiasWorkshopMissingService") &&
                serviceDetails.Contains("Service details: not found") &&
                serviceDetails.Contains("Error: 0x80070002"), serviceDetails);

            DiagnosticEvent dependency = new DiagnosticEvent {
                Id = 7001, Log = "System", Provider = "Service Control Manager"
            };
            dependency.Data.Add("AffectedSvc");
            dependency.Data.Add("MissingDep");
            dependency.Data.Add("The dependency service or group failed to start.");
            string depDetails = EventLogImporter.BuildDetails(dependency, "");
            Check("scm 7001 details", depDetails.Contains("Affected service: AffectedSvc") &&
                depDetails.Contains("Failed dependency service: MissingDep") &&
                depDetails.Contains("Error: The dependency service or group failed to start."),
                depDetails);

            DiagnosticEvent pnp = new DiagnosticEvent {
                Id = 219, Log = "System", Provider = "Microsoft-Windows-Kernel-PnP", Level = "Warning"
            };
            string pnpXml = "<Event xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\">" +
                "<System><Provider Name=\"Microsoft-Windows-Kernel-PnP\"/><EventID>219</EventID>" +
                "<Level>3</Level><Channel>System</Channel></System><EventData>" +
                "<Data Name=\"DriverNameLength\">51</Data>" +
                "<Data Name=\"DriverName\">HID\\VID_B58E&amp;PID_9E84</Data>" +
                "<Data Name=\"Status\">3221226341</Data>" +
                "<Data Name=\"FailureNameLength\">14</Data>" +
                "<Data Name=\"FailureName\">\\Driver\\WUDFRd</Data>" +
                "<Data Name=\"Version\">0</Data></EventData></Event>";
            string pnpDetails = EventLogImporter.BuildDetails(pnp, pnpXml);
            Check("pnp 219 details", pnpDetails.Contains("Failed driver: WUDFRd") &&
                pnpDetails.Contains("Driver details:") &&
                pnpDetails.Contains("Device: HID\\VID_B58E&PID_9E84") &&
                pnpDetails.Contains("Status: 0xC0000365 (STATUS_FAILED_DRIVER_ENTRY") &&
                !pnpDetails.Contains("Driver Name Length") &&
                !pnpDetails.Contains("Failure Name Length"), pnpDetails);
        }

        static void TestWheaDetails()
        {
            DiagnosticEvent whea = new DiagnosticEvent {
                Id = 17, Log = "System", Provider = "Microsoft-Windows-WHEA-Logger", Level = "Warning"
            };
            string data =
                D("ErrorSource", "4") +
                D("FRUId", "{00000000-0000-0000-0000-000000000000}") +
                D("FRUText", "") +
                D("ValidBits", "0xdf") +
                D("PortType", "4") +
                D("Version", "0x101") +
                D("Command", "0x406") +
                D("Status", "0x10") +
                D("Bus", "0x0") +
                D("Device", "0x1c") +
                D("Function", "0x3") +
                D("Segment", "0x0") +
                D("SecondaryBus", "0x0") +
                D("SecondaryDevice", "0x0") +
                D("SecondaryFunction", "0x0") +
                D("VendorID", "0x8086") +
                D("DeviceID", "0x7a3b") +
                D("ClassCode", "0x30400") +
                D("DeviceSerialNumber", "0x0") +
                D("BridgeControl", "0x0") +
                D("BridgeStatus", "0x0") +
                D("UncorrectableErrorStatus", "0x2021") +
                D("CorrectableErrorStatus", "0x1041") +
                D("HeaderLog", "00000000000000000000000000000000") +
                D("PrimaryDeviceName", "PCI\\VEN_8086&DEV_7A3B&SUBSYS_88821043&REV_11") +
                D("SecondaryDeviceName", "");
            string details = EventLogImporter.BuildDetails(whea,
                EventXml("Microsoft-Windows-WHEA-Logger", 17, "System", data));
            Check("whea 17 severity/component", details.Contains("Severity: Corrected hardware error") &&
                details.Contains("Component: PCI Express Root Port") &&
                details.Contains("Error Source: Advanced Error Reporting (PCI Express) [value 4]"), details);
            Check("whea 17 valid bits", details.Contains(
                "Valid Bits: 0x000000DF (Port Type, Version, Command/Status, Device ID, Device Serial Number, PCI Express Capability, AER Information)"), details);
            Check("whea 17 command/status", details.Contains(
                "Command: 0x00000406 (Memory Space, Bus Master, Interrupt Disable)") &&
                details.Contains("Status: 0x00000010 (Capabilities List)"), details);
            Check("whea 17 vendor/class", details.Contains("Vendor ID: 0x8086 (Intel Corporation)") &&
                details.Contains("Class Code: 0x030400 (Display controller / subclass 0x04)"), details);
            Check("whea 17 aer decode", details.Contains(
                "Uncorrectable Error Status: 0x00002021 (Data Link Protocol Error, Completion Timeout, ACS Violation)") &&
                details.Contains(
                "Correctable Error Status: 0x00001041 (Receiver Error, Bad TLP, Replay Timer Timeout)"), details);
            Check("whea 17 hides zero blobs", !details.Contains("Header Log") &&
                !details.Contains("Bridge Control") && !details.Contains("Secondary Bus"), details);
            Check("whea 17 baseline context", details.Contains("Event Record ID: 123") &&
                details.Contains("Process ID: 4, Thread ID: 8") &&
                details.Contains("S-1-5-18") && details.Contains("Computer: TESTPC"), details);

            DiagnosticEvent memory = new DiagnosticEvent {
                Id = 48, Log = "System", Provider = "Microsoft-Windows-WHEA-Logger", Level = "Error"
            };
            string memData =
                D("ErrorSource", "0") +
                D("ErrorBank", "5") +
                D("MCi_STATUS", "0xAC0000000000000F") +
                D("PhysicalAddress", "0x0000000123456000") +
                D("MCi_MISC", "0x0000000000000086") +
                D("FRUText", "Memory Bank 3");
            string memDetails = EventLogImporter.BuildDetails(memory,
                EventXml("Microsoft-Windows-WHEA-Logger", 48, "System", memData));
            Check("whea 48 fatal memory", memDetails.Contains("Severity: Fatal hardware error") &&
                memDetails.Contains("Component: Memory (machine check record)") &&
                memDetails.Contains("Error Source: Machine Check Exception (MCE) [value 0]"), memDetails);
            Check("whea 48 machine check record", memDetails.Contains("Error Bank: 5") &&
                memDetails.Contains("MCA Status: 0xAC0000000000000F (Valid, Uncorrected, Misc Valid, Address Valid) MCA error code 0x000F") &&
                memDetails.Contains("Physical Address: 0x0000000123456000") &&
                memDetails.Contains("MCA Misc: 0x0000000000000086") &&
                memDetails.Contains("FRU Text: Memory Bank 3"), memDetails);

            DiagnosticEvent corrected = new DiagnosticEvent {
                Id = 49, Log = "System", Provider = "Microsoft-Windows-WHEA-Logger", Level = "Warning"
            };
            string correctedDetails = EventLogImporter.BuildDetails(corrected,
                EventXml("Microsoft-Windows-WHEA-Logger", 49, "System",
                    D("ErrorSource", "0") + D("ErrorBank", "2") + D("MCi_STATUS", "0") +
                    D("PhysicalAddress", "0") + D("MCi_MISC", "0") + D("FRUText", "")));
            Check("whea 49 corrected memory", correctedDetails.Contains("Severity: Corrected hardware error") &&
                correctedDetails.Contains("Component: Memory (machine check record)") &&
                correctedDetails.Contains("Error Bank: 2"), correctedDetails);

            DiagnosticEvent bridge = new DiagnosticEvent {
                Id = 17, Log = "System", Provider = "Microsoft-Windows-WHEA-Logger"
            };
            string bridgeDetails = EventLogImporter.BuildDetails(bridge,
                EventXml("Microsoft-Windows-WHEA-Logger", 17, "System",
                    D("ErrorSource", "4") + D("ClassCode", "0x60400")));
            Check("whea class bridge", bridgeDetails.Contains(
                "Class Code: 0x060400 (Bridge / PCI-to-PCI bridge)"), bridgeDetails);
        }

        static void TestPowerAndShutdownDetails()
        {
            DiagnosticEvent power41 = new DiagnosticEvent {
                Id = 41, Log = "System", Provider = "Microsoft-Windows-Kernel-Power", Level = "Critical"
            };
            string p41 =
                D("BugcheckCode", "156") +
                D("BugcheckParameter1", "0x0000000000000004") +
                D("BugcheckParameter2", "0xFFFFF80012345678") +
                D("BugcheckParameter3", "0x0000000000000000") +
                D("BugcheckParameter4", "0x0000000000000000") +
                D("SleepInProgress", "0") +
                D("PowerButtonTimestamp", "0") +
                D("BootAppStatus", "0") +
                D("ConnectedStandbyInProgress", "0") +
                D("BugcheckInfoFromEFI", "0") +
                D("LidState", "1") +
                D("WHEABootErrorCount", "2");
            string power41Details = EventLogImporter.BuildDetails(power41,
                EventXml("Microsoft-Windows-Kernel-Power", 41, "System", p41));
            Check("power 41 bugcheck", power41Details.Contains(
                "Bugcheck Code: 0x0000009C (MACHINE_CHECK_EXCEPTION") &&
                power41Details.Contains("Bugcheck Parameter 1: 0x0000000000000004") &&
                power41Details.Contains("Bugcheck Parameter 2: 0xFFFFF80012345678"), power41Details);
            Check("power 41 fields", power41Details.Contains("Sleep In Progress: false") &&
                power41Details.Contains("Power Button Timestamp: 0 (not set)") &&
                power41Details.Contains("Connected Standby In Progress: false") &&
                power41Details.Contains("Lid State: 1 (closed)") &&
                power41Details.Contains("WHEA Boot Error Count: 2"), power41Details);

            DiagnosticEvent power42 = new DiagnosticEvent {
                Id = 42, Log = "System", Provider = "Microsoft-Windows-Kernel-Power"
            };
            power42.Data.Add("4");
            power42.Data.Add("4");
            power42.Data.Add("0x0");
            power42.Data.Add("0x0");
            power42.Data.Add("1");
            string power42Details = EventLogImporter.BuildDetails(power42,
                EventXml("Microsoft-Windows-Kernel-Power", 42, "System", ""));
            Check("power 42 sleep states", power42Details.Contains("Target State: S3 sleep (4)") &&
                power42Details.Contains("Effective State: S3 sleep (4)") &&
                power42Details.Contains("Transitions To On: 1") &&
                !power42Details.Contains("Reason: "), power42Details);

            DiagnosticEvent power107 = new DiagnosticEvent {
                Id = 107, Log = "System", Provider = "Microsoft-Windows-Kernel-Power"
            };
            string power107Details = EventLogImporter.BuildDetails(power107,
                EventXml("Microsoft-Windows-Kernel-Power", 107, "System",
                    D("TargetState", "5") + D("EffectiveState", "5") + D("Reason", "0x0") +
                    D("Flags", "0x0") + D("TransitionsToOn", "1")));
            Check("power 107 resume", power107Details.Contains("Target State: S4 hibernate (5)") &&
                power107Details.Contains("Effective State: S4 hibernate (5)"), power107Details);

            DiagnosticEvent shutdown = new DiagnosticEvent {
                Id = 1074, Log = "System", Provider = "User32", Level = "Information"
            };
            string shutdownData =
                D("param1", "C:\\Windows\\System32\\shutdown.exe (TESTPC)") +
                D("param2", "TESTPC") +
                D("param3", "Application: Hung") +
                D("param4", "0x80040005") +
                D("param5", "power off") +
                D("param6", "Installing updates") +
                D("param7", "TESTPC\\user");
            string shutdownDetails = EventLogImporter.BuildDetails(shutdown,
                EventXml("User32", 1074, "System", shutdownData));
            Check("user32 1074 details", shutdownDetails.Contains(
                "Initiating Process: C:\\Windows\\System32\\shutdown.exe (TESTPC)") &&
                shutdownDetails.Contains("Initiating Process Name: shutdown.exe") &&
                shutdownDetails.Contains("Computer Name: TESTPC") &&
                shutdownDetails.Contains("Shutdown Reason: Application: Hung") &&
                shutdownDetails.Contains("Shutdown Type: power off") &&
                shutdownDetails.Contains("Comment: Installing updates") &&
                shutdownDetails.Contains("Requested By User: TESTPC\\user"), shutdownDetails);
            Check("user32 1074 reason decode", shutdownDetails.Contains(
                "Reason Code: 0x80040005 (Major: Application; Minor: Hung; Flags: Planned)"), shutdownDetails);

            DiagnosticEvent start6005 = new DiagnosticEvent { Id = 6005, Log = "System", Provider = "EventLog" };
            DiagnosticEvent stop6006 = new DiagnosticEvent { Id = 6006, Log = "System", Provider = "EventLog" };
            Check("eventlog 6005", EventLogImporter.BuildDetails(start6005,
                EventXml("EventLog", 6005, "System", "")).Contains("Event Log Service: Started"), "missing 6005");
            Check("eventlog 6006", EventLogImporter.BuildDetails(stop6006,
                EventXml("EventLog", 6006, "System", "")).Contains("Event Log Service: Stopped cleanly"), "missing 6006");

            DiagnosticEvent event6008 = new DiagnosticEvent {
                Id = 6008, Log = "System", Provider = "EventLog", Level = "Error"
            };
            event6008.Data.Add("11:51:25 \u03C0\u03BC");
            event6008.Data.Add("\u200E1/\u200E12/\u200E2026");
            event6008.Data.Add("");
            event6008.Data.Add("");
            event6008.Data.Add("12");
            event6008.Data.Add("");
            event6008.Data.Add("");
            string data6008 = P("11:51:25 \u03C0\u03BC") + P("\u200E1/\u200E12/\u200E2026") +
                P("") + P("") + P("12") + P("") + P("") +
                "<Binary>EA070C00020001000B00330019009801EA070C000200010009003300190098013C0000003C000000000000000000000000000000000000000000000000000000</Binary>";
            string details6008 = EventLogImporter.BuildDetails(event6008,
                EventXml("EventLog", 6008, "System", data6008));
            Check("eventlog 6008 shutdown", details6008.Contains("Reported Shutdown Time: 11:51:25") &&
                details6008.Contains("Reported Shutdown Date: 1/12/2026") &&
                details6008.Contains("Additional Shutdown Data (Data 5): 12"), details6008);
            Check("eventlog 6008 binary time", details6008.Contains(
                "Last Shutdown Time (local, from event binary): 2026-12-01 11:51:25.408") &&
                details6008.Contains(
                "Last Shutdown Time (UTC, from event binary): 2026-12-01 09:51:25.408"), details6008);

            DiagnosticEvent event6013 = new DiagnosticEvent {
                Id = 6013, Log = "System", Provider = "EventLog", Level = "Information"
            };
            event6013.Data.Add(""); event6013.Data.Add(""); event6013.Data.Add(""); event6013.Data.Add("");
            event6013.Data.Add("176086");
            event6013.Data.Add("60");
            event6013.Data.Add("-120 GTB Standard Time");
            string data6013 = P("") + P("") + P("") + P("") + P("176086") + P("60") +
                P("-120 GTB Standard Time") +
                "<Binary>31002E003100000030000000570069006E0064006F00770073002000310030002000500072006F000000310030002E0030002E003200360031003000300020004200750069006C0064002000320036003100300030002000200000004D0075006C0074006900700072006F0063006500730073006F007200200046007200650065000000320036003100300030002E00670065005F00720065006C0065006100730065002E003200340030003300330031002D00310034003300350000003600370031006200380032006500650000004E006F007400200041007600610069006C00610062006C00650000004E006F007400200041007600610069006C00610062006C00650000003900000032003800000036003500320035003400000034003000380000004B0072006F006E006F00730000000000</Binary>";
            string details6013 = EventLogImporter.BuildDetails(event6013,
                EventXml("EventLog", 6013, "System", data6013));
            Check("eventlog 6013 uptime", details6013.Contains(
                "System Uptime: 176086 seconds (2 days, 54 minutes, 46 seconds)") &&
                details6013.Contains("Daylight Saving Bias (minutes): 60") &&
                details6013.Contains("Time Zone: -120 GTB Standard Time"), details6013);
            Check("eventlog 6013 binary strings", details6013.Contains(
                "Embedded System Strings: Windows 10 Pro | 10.0.26100 Build 26100 | Multiprocessor Free"), details6013);
        }

        static void TestApplicationDetails()
        {
            DiagnosticEvent appError = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error"
            };
            string errorData =
                D("AppName", "ArmourySocketServer.exe") +
                D("AppVersion", "0.1.20.13") +
                D("AppTimeStamp", "66bb1e92") +
                D("ModuleName", "ArmourySocketServer.exe") +
                D("ModuleVersion", "0.1.20.13") +
                D("ModuleTimeStamp", "66bb1e92") +
                D("ExceptionCode", "c0000409") +
                D("FaultingOffset", "000000000011f0c1") +
                D("ProcessId", "0x3310") +
                D("ProcessCreationTime", "0x1dd89a7244987ee") +
                D("AppPath", "C:\\Program Files (x86)\\ASUS\\ArmourySocketServer.exe") +
                D("ModulePath", "C:\\Program Files (x86)\\ASUS\\ArmourySocketServer.exe") +
                D("IntegratorReportId", "83b01111-5f55-488d-9454-d8a942255555") +
                D("ExtraContext", "extra-value");
            string errorDetails = EventLogImporter.BuildDetails(appError,
                EventXml("Application Error", 1000, "Application", errorData));
            Check("app error 1000 details", errorDetails.Contains("App Name: ArmourySocketServer.exe") &&
                errorDetails.Contains("App Version: 0.1.20.13") &&
                errorDetails.Contains("App Timestamp: 66bb1e92 (2024-08-13 08:51:30 UTC)") &&
                errorDetails.Contains("Module Timestamp: 66bb1e92 (2024-08-13 08:51:30 UTC)"), errorDetails);
            Check("app error 1000 process/exception", errorDetails.Contains(
                "Exception Code: c0000409 (Stack buffer overrun / fast fail)") &&
                errorDetails.Contains("Faulting Offset: 000000000011f0c1") &&
                errorDetails.Contains("Process ID: 0x3310 (13072)") &&
                errorDetails.Contains("Process Creation Time: 0x1dd89a7244987ee (2026-12-11 19:38:05.232 UTC)") &&
                errorDetails.Contains("Report ID: 83b01111-5f55-488d-9454-d8a942255555"), errorDetails);
            Check("app error 1000 extra fields", errorDetails.Contains("Extra Context: extra-value"), errorDetails);

            DiagnosticEvent hang = new DiagnosticEvent {
                Id = 1002, Log = "Application", Provider = "Application Hang", Level = "Error"
            };
            string hangData =
                D("AppName", "qbittorrent_5.3.1_x64_setup.exe") +
                D("AppVersion", "5.3.1.0") +
                D("ProcessId", "0xdf24") +
                D("StartTime", "0x1dd899d2f913b2c") +
                D("TerminationTime", "4294967295") +
                D("ExeFileName", "C:\\Users\\Giampanos\\Desktop\\qbittorrent_5.3.1_x64_setup.exe") +
                D("ReportId", "a0e07056-1d82-48fb-828e-9550b8177326") +
                D("PackageFullName", "") +
                D("PackageRelativeAppId", "") +
                D("HangType", "Top level window is idle");
            string hangDetails = EventLogImporter.BuildDetails(hang,
                EventXml("Application Hang", 1002, "Application", hangData));
            Check("app hang 1002 details", hangDetails.Contains("Application: qbittorrent_5.3.1_x64_setup.exe") &&
                hangDetails.Contains("Application Version: 5.3.1.0") &&
                hangDetails.Contains("Process ID: 0xDF24 (57124)") &&
                hangDetails.Contains("Start Time: 0x1dd899d2f913b2c (2026-12-11 18:26:49.190 UTC)") &&
                hangDetails.Contains("Termination Time: 4294967295 (not set / no termination time recorded)") &&
                hangDetails.Contains("Hang Type: Top level window is idle"), hangDetails);

            DiagnosticEvent dotnet = new DiagnosticEvent {
                Id = 1026, Log = "Application", Provider = ".NET Runtime", Level = "Error"
            };
            string blob = "Application: Test.exe\n" +
                "Framework Version: v4.0.30319\n" +
                "Description: The process was terminated due to an unhandled exception.\n" +
                "Exception Info: System.Runtime.Serialization.InvalidDataContractException\n" +
                "   at NiasWorkshop.EmbeddedStore.Save(NiasWorkshop.InventoryData)\n" +
                "   at NiasWorkshop.TestProgram.Main()\n";
            dotnet.Data.Add(blob);
            string dotnetDetails = EventLogImporter.BuildDetails(dotnet,
                EventXml(".NET Runtime", 1026, "Application", P(blob)));
            Check("dotnet 1026 details", dotnetDetails.Contains("Application: Test.exe") &&
                dotnetDetails.Contains("Framework Version: v4.0.30319") &&
                dotnetDetails.Contains("Exception Type: System.Runtime.Serialization.InvalidDataContractException") &&
                !dotnetDetails.Contains("Exception Info:"), dotnetDetails);
            Check("dotnet 1026 stack trace", dotnetDetails.Contains("Stack Trace:") &&
                dotnetDetails.Contains("  at NiasWorkshop.EmbeddedStore.Save(NiasWorkshop.InventoryData)") &&
                dotnetDetails.Contains("  at NiasWorkshop.TestProgram.Main()"), dotnetDetails);

            DiagnosticEvent shell = new DiagnosticEvent {
                Id = 1002, Log = "Application", Provider = "Microsoft-Windows-Winlogon", Level = "Information"
            };
            shell.Data.Add("C:\\Windows\\system32\\userinit.exe");
            string shellDetails = EventLogImporter.BuildDetails(shell,
                EventXml("Microsoft-Windows-Winlogon", 1002, "Application",
                    P("C:\\Windows\\system32\\userinit.exe")));
            Check("winlogon 1002 shell restart", shellDetails.Contains(
                "Shell Executable Restarted: C:\\Windows\\system32\\userinit.exe") &&
                shellDetails.Contains("Shell Process: userinit.exe"), shellDetails);

            DiagnosticEvent logon = new DiagnosticEvent {
                Id = 7001, Log = "System", Provider = "Microsoft-Windows-Winlogon", Level = "Information"
            };
            string logonDetails = EventLogImporter.BuildDetails(logon,
                EventXml("Microsoft-Windows-Winlogon", 7001, "System",
                    D("TSId", "1") + D("UserSid", "S-1-5-18")));
            Check("winlogon 7001 logon", logonDetails.Contains(
                "Notification Session ID (TSId): 1 (console session)") &&
                logonDetails.Contains("Notification User: ") &&
                logonDetails.Contains("S-1-5-18"), logonDetails);
        }

        static void TestWerAndSystemDetails()
        {
            DiagnosticEvent werStore = new DiagnosticEvent {
                Id = 1001, Log = "Application", Provider = "Windows Error Reporting", Level = "Information"
            };
            string attached = "\n\\\\?\\C:\\ProgramData\\Microsoft\\Windows\\WER\\Temp\\WER.f3e68f9c-a583-4790-8d6c-7a1870fd4e06.tmp.WERInternalMetadata.xml";
            string storeData =
                D("Bucket", "1712786699654536539") +
                D("BucketType", "5") +
                D("EventName", "StoreAgentInstallFailure1") +
                D("Response", "Not available") +
                D("CabId", "0") +
                D("P1", "Update;MoUpdateOrchestratorUserScan-MoUsoCoreWorker-SearchForAllUpdatesWithUpdateOptionsAsync") +
                D("P2", "80073d02") +
                D("P3", "26100") +
                D("P4", "9711") +
                D("P5", "Windows.Desktop") +
                D("P6", "B") +
                D("P7", "") + D("P8", "") + D("P9", "") + D("P10", "") +
                D("AttachedFiles", attached) +
                D("StorePath", "\\\\?\\C:\\ProgramData\\Microsoft\\Windows\\WER\\ReportArchive\\NonCritical_Update;MoUpdateO") +
                D("AnalysisSymbol", "") +
                D("Rechecking", "0") +
                D("ReportId", "38f1c78e-ee3d-4bcb-a88c-08ec851237a5") +
                D("ReportStatus", "268435456") +
                D("HashedBucket", "706c3a81c213ccf277c50a6db8ec1d5b") +
                D("CabGuid", "0");
            string storeDetails = EventLogImporter.BuildDetails(werStore,
                EventXml("Windows Error Reporting", 1001, "Application", storeData));
            Check("wer storeagent labels", storeDetails.Contains("Event Name: StoreAgentInstallFailure1") &&
                storeDetails.Contains("Operation (P1): Update;MoUpdateOrchestratorUserScan") &&
                storeDetails.Contains("Build (P3): 26100") &&
                storeDetails.Contains("Revision (P4): 9711") &&
                storeDetails.Contains("Platform (P5): Windows.Desktop") &&
                storeDetails.Contains("Stage (P6): B"), storeDetails);
            Check("wer storeagent error", storeDetails.Contains(
                "Error Code (P2): 80073d02 -> 0x80073D02 ("), storeDetails);
            Check("wer storeagent files", storeDetails.Contains("Attached Files:") &&
                storeDetails.Contains("WERInternalMetadata.xml") &&
                storeDetails.Contains("Report Archive Path: ") &&
                storeDetails.Contains("Rechecking for Solution: false") &&
                storeDetails.Contains("Report Status: 268435456 (0x10000000)") &&
                storeDetails.Contains("Hashed Bucket: 706c3a81c213ccf277c50a6db8ec1d5b") &&
                !storeDetails.Contains("Cab ID:") && !storeDetails.Contains("Cab GUID:"), storeDetails);

            DiagnosticEvent werCrash = new DiagnosticEvent {
                Id = 1001, Log = "Application", Provider = "Windows Error Reporting"
            };
            string crashData =
                D("Bucket", "1234") + D("BucketType", "5") + D("EventName", "APPCRASH") +
                D("Response", "Not available") + D("CabId", "0") +
                D("P1", "demo.exe") + D("P2", "1.0.0.0") + D("P3", "66bb1e92") +
                D("P4", "module.dll") + D("P5", "2.0.0.0") + D("P6", "66bb1e92") +
                D("P7", "c0000005") + D("P8", "00007ff61234abcd") + D("P9", "") + D("P10", "") +
                D("ReportId", "abc") + D("ReportStatus", "2049") + D("HashedBucket", "deadbeef");
            string crashDetails = EventLogImporter.BuildDetails(werCrash,
                EventXml("Windows Error Reporting", 1001, "Application", crashData));
            Check("wer appcrash labels", crashDetails.Contains("Application Name (P1): demo.exe") &&
                crashDetails.Contains("Module Name (P4): module.dll") &&
                crashDetails.Contains("Application Timestamp (P3): 66bb1e92 (2024-08-13 08:51:30 UTC)") &&
                crashDetails.Contains("Module Timestamp (P6): 66bb1e92 (2024-08-13 08:51:30 UTC)") &&
                crashDetails.Contains("Exception Code (P7): c0000005 (Access violation)") &&
                crashDetails.Contains("Fault Offset (P8): 00007ff61234abcd"), crashDetails);
            Check("wer report status hex", crashDetails.Contains("Report Status: 2049 (0x00000801)") &&
                crashDetails.Contains("Hashed Bucket: deadbeef"), crashDetails);

            DiagnosticEvent werKernel = new DiagnosticEvent {
                Id = 1001, Log = "Application", Provider = "Windows Error Reporting"
            };
            string kernelDetails = EventLogImporter.BuildDetails(werKernel,
                EventXml("Windows Error Reporting", 1001, "Application",
                    D("EventName", "LiveKernelEvent") + D("P1", "141") + D("P2", "ffffc00012345678")));
            Check("wer livekernelevent", kernelDetails.Contains(
                "Bug Check Code (P1): 141 -> 0x00000141 (VIDEO_ENGINE_TIMEOUT_DETECTED") &&
                kernelDetails.Contains("Bug Check Parameter 1 (P2): ffffc00012345678"), kernelDetails);

            DiagnosticEvent werBlue = new DiagnosticEvent {
                Id = 1001, Log = "Application", Provider = "Windows Error Reporting"
            };
            string blueDetails = EventLogImporter.BuildDetails(werBlue,
                EventXml("Windows Error Reporting", 1001, "Application",
                    D("EventName", "BlueScreen") + D("P1", "9c")));
            Check("wer bluescreen", blueDetails.Contains(
                "Bug Check Code (P1): 9c -> 0x0000009C (MACHINE_CHECK_EXCEPTION"), blueDetails);

            DiagnosticEvent werSystem = new DiagnosticEvent {
                Id = 1001, Log = "System", Provider = "Microsoft-Windows-WER-SystemErrorReporting", Level = "Error"
            };
            string sysData =
                D("param1", "0x00000124 (0x0000000000000000, 0xFFFFF80012345678, 0x0000000000000000, 0x0000000000000000)") +
                D("param2", "C:\\Windows\\MEMORY.DMP") +
                D("param3", "11111111-2222-3333-4444-555555555555");
            string sysDetails = EventLogImporter.BuildDetails(werSystem,
                EventXml("Microsoft-Windows-WER-SystemErrorReporting", 1001, "System", sysData));
            Check("wer system 1001", sysDetails.Contains(
                "Bug Check Code: 0x00000124 (WHEA_UNCORRECTABLE_ERROR") &&
                sysDetails.Contains("Bug Check Parameters: 0x0000000000000000, 0xFFFFF80012345678") &&
                sysDetails.Contains("Crash Dump File: C:\\Windows\\MEMORY.DMP") &&
                sysDetails.Contains("Report ID: 11111111-2222-3333-4444-555555555555"), sysDetails);

            DiagnosticEvent werSystemPos = new DiagnosticEvent {
                Id = 1001, Log = "System", Provider = "Microsoft-Windows-WER-SystemErrorReporting", Level = "Error"
            };
            werSystemPos.Data.Add("0x0000009c (0x0000000000000004)");
            werSystemPos.Data.Add("C:\\Windows\\Minidump\\010126-01.dmp");
            werSystemPos.Data.Add("report-id");
            string sysPosDetails = EventLogImporter.BuildDetails(werSystemPos,
                EventXml("Microsoft-Windows-WER-SystemErrorReporting", 1001, "System", ""));
            Check("wer system 1001 positional", sysPosDetails.Contains(
                "Bug Check Code: 0x0000009C (MACHINE_CHECK_EXCEPTION") &&
                sysPosDetails.Contains("Crash Dump File: C:\\Windows\\Minidump\\010126-01.dmp"), sysPosDetails);
        }

        static void TestBootFirmwareDetails()
        {
            DiagnosticEvent boot153 = new DiagnosticEvent {
                Id = 153, Log = "System", Provider = "Microsoft-Windows-Kernel-Boot", Level = "Information"
            };
            string vbs = D("Status", "0") + D("EnableDisableReason", "5") + D("VsmPolicy", "515");
            string vbsDetails = EventLogImporter.BuildDetails(boot153,
                EventXml("Microsoft-Windows-Kernel-Boot", 153, "System", vbs));
            Check("kernel-boot 153 vbs", vbsDetails.Contains("Status: 0 (no error)") &&
                vbsDetails.Contains("Enable/Disable Reason: 5 (VBS is disabled because the hypervisor is unavailable)") &&
                vbsDetails.Contains("VBS Policy: 0x00000203 (VBS Enabled, VSM Required, Boot Chain Signer Soft Enforced)"), vbsDetails);

            DiagnosticEvent boot156 = new DiagnosticEvent {
                Id = 156, Log = "System", Provider = "Microsoft-Windows-Kernel-Boot", Level = "Information"
            };
            string vbs156 = EventLogImporter.BuildDetails(boot156,
                EventXml("Microsoft-Windows-Kernel-Boot", 156, "System", vbs));
            Check("kernel-boot 156 vbs", vbs156.Contains(
                "VBS Policy: 0x00000203 (VBS Enabled, VSM Required, Boot Chain Signer Soft Enforced)"), vbs156);

            DiagnosticEvent boot18 = new DiagnosticEvent {
                Id = 18, Log = "System", Provider = "Microsoft-Windows-Kernel-Boot"
            };
            Check("kernel-boot 18", EventLogImporter.BuildDetails(boot18,
                EventXml("Microsoft-Windows-Kernel-Boot", 18, "System", D("EntryCount", "1")))
                .Contains("Boot Options Count: 1"), "missing 18");

            DiagnosticEvent tpm = new DiagnosticEvent { Id = 18, Log = "System", Provider = "TPM" };
            string tpmDetails = EventLogImporter.BuildDetails(tpm,
                EventXml("TPM", 18, "System", D("driverFile", "0x14") + D("lineNumber", "217") + D("Data", "0")));
            Check("tpm 18", tpmDetails.Contains("TPM Driver File: 0x14 (20)") &&
                tpmDetails.Contains("TPM Driver Line Number: 217") &&
                tpmDetails.Contains("TPM Data: 0"), tpmDetails);

            StringBuilder hex = new StringBuilder();
            for (int i = 0; i < 48; i++) hex.Append("AB");
            DiagnosticEvent bt = new DiagnosticEvent { Id = 18, Log = "System", Provider = "BTHUSB" };
            string btDetails = EventLogImporter.BuildDetails(bt,
                EventXml("BTHUSB", 18, "System", "<Binary>" + hex.ToString() + "</Binary>"));
            Check("bthusb 18 binary", btDetails.Contains(
                "Bluetooth Event Data: 48 bytes of binary data (not shown)") &&
                !btDetails.Contains("ABABABAB") && btDetails.Contains("Event Record ID: 123"), btDetails);

            DiagnosticEvent cpu = new DiagnosticEvent {
                Id = 55, Log = "System", Provider = "Microsoft-Windows-Kernel-Processor-Power"
            };
            string cpuData =
                D("Group", "0") + D("Number", "27") + D("IdleStateCount", "3") +
                D("IdleImplementation", "1") + D("NominalFrequency", "3400") +
                D("MaximumPerformancePercent", "980") + D("MinimumPerformancePercent", "100") +
                D("MinimumThrottlePercent", "3") + D("PerformanceImplementation", "3");
            string cpuDetails = EventLogImporter.BuildDetails(cpu,
                EventXml("Microsoft-Windows-Kernel-Processor-Power", 55, "System", cpuData));
            Check("processor power 55", cpuDetails.Contains("Processor: 27 (group 0)") &&
                cpuDetails.Contains("Idle State Count: 3") &&
                cpuDetails.Contains("Idle State Type: ACPI Idle (C) States (1)") &&
                cpuDetails.Contains("Nominal Frequency: 3400 MHz") &&
                cpuDetails.Contains("Maximum Performance: 980% (9.80x nominal)") &&
                cpuDetails.Contains("Minimum Performance: 100% (1.00x nominal)") &&
                cpuDetails.Contains("Minimum Throttle: 3%") &&
                cpuDetails.Contains("Performance State Type: ACPI Collaborative Processor Performance Control (3)"), cpuDetails);

            DiagnosticEvent kg11 = new DiagnosticEvent {
                Id = 11, Log = "System", Provider = "Microsoft-Windows-Kernel-General"
            };
            string kg11Data =
                D("ExtraStringLength", "68") +
                D("ExtraString", "\\??\\GLOBALROOT\\Device\\HarddiskVolumeShadowCopy6\\WINDOWS\\System32\\config\\SOFTWARE") +
                D("TmId", "{3f6a477e-f87e-11f1-9718-94bb43408961}") +
                D("RmId", "{3f6a477d-f87e-11f1-9718-94bb43408961}") +
                D("Status", "0xc00000a2") +
                D("InternalCode", "7");
            string kg11Details = EventLogImporter.BuildDetails(kg11,
                EventXml("Microsoft-Windows-Kernel-General", 11, "System", kg11Data));
            Check("kernel-general 11", kg11Details.Contains(
                "Hive Path: \\??\\GLOBALROOT\\Device\\HarddiskVolumeShadowCopy6\\WINDOWS\\System32\\config\\SOFTWARE") &&
                kg11Details.Contains("Transaction Manager ID: {3f6a477e-f87e-11f1-9718-94bb43408961}") &&
                kg11Details.Contains("Status: 0xC00000A2 (STATUS_MEDIA_WRITE_PROTECTED") &&
                kg11Details.Contains("Internal Code: 7"), kg11Details);

            DiagnosticEvent kg15 = new DiagnosticEvent {
                Id = 15, Log = "System", Provider = "Microsoft-Windows-Kernel-General"
            };
            string kg15Data =
                D("HiveNameLength", "44") +
                D("HiveName", "\\??\\C:\\WINDOWS\\AppCompat\\Programs\\Amcache.hve") +
                D("OriginalSize", "9375744") +
                D("NewSize", "9375744");
            string kg15Details = EventLogImporter.BuildDetails(kg15,
                EventXml("Microsoft-Windows-Kernel-General", 15, "System", kg15Data));
            Check("kernel-general 15", kg15Details.Contains(
                "Hive Path: \\??\\C:\\WINDOWS\\AppCompat\\Programs\\Amcache.hve") &&
                kg15Details.Contains("Original Size: 9,375,744 bytes (8.94 MB)") &&
                kg15Details.Contains("New Size: 9,375,744 bytes (8.94 MB)"), kg15Details);
        }

        static void TestStorageDeviceDetails()
        {
            DiagnosticEvent ntfs98 = new DiagnosticEvent {
                Id = 98, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Information"
            };
            string ntfs98Data = D("DriveName", "Boot") +
                D("DeviceName", "\\Device\\HarddiskVolumeShadowCopy5") +
                D("CorruptionActionState", "0");
            string ntfs98Details = EventLogImporter.BuildDetails(ntfs98,
                EventXml("Microsoft-Windows-Ntfs", 98, "System", ntfs98Data));
            Check("ntfs 98", ntfs98Details.Contains(
                "Volume: Boot (\\Device\\HarddiskVolumeShadowCopy5)") &&
                ntfs98Details.Contains("Corruption Action State: 0 (healthy / no action currently needed)"), ntfs98Details);

            DiagnosticEvent ntfs140 = new DiagnosticEvent {
                Id = 140, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Warning"
            };
            string ntfs140Data =
                D("VolumeId", "{11111111-2222-3333-4444-555555555555}") +
                D("VolumeNameLength", "10") +
                D("DeviceName", "\\Device\\HarddiskVolume3") +
                D("DeviceNameLength", "24") +
                D("FailureStatus", "3221225534") +
                D("DeviceGuid", "{66666666-7777-8888-9999-000000000000}") +
                D("DeviceGuidLength", "38") +
                D("DeviceManufacturer", "Samsung") +
                D("DeviceManufacturerLength", "8") +
                D("DeviceModel", "990 PRO") +
                D("DeviceModelLength", "8") +
                D("DeviceRevision", "1B2QJXD7") +
                D("DeviceRevisionLength", "8") +
                D("DeviceSerialNumber", "S6Z1NJ0T123456") +
                D("DeviceSerialNumberLength", "14") +
                D("BusType", "17") +
                D("AdapterSerialNumber", "ADAPTER123") +
                D("AdapterSerialNumberLength", "10");
            string ntfs140Details = EventLogImporter.BuildDetails(ntfs140,
                EventXml("Microsoft-Windows-Ntfs", 140, "System", ntfs140Data));
            Check("ntfs 140 volume/device", ntfs140Details.Contains(
                "Volume ID: {11111111-2222-3333-4444-555555555555}") &&
                ntfs140Details.Contains("Device: \\Device\\HarddiskVolume3") &&
                ntfs140Details.Contains("Failure Status: 0xC000003E (STATUS_DATA_ERROR") &&
                ntfs140Details.Contains("Device GUID: {66666666-7777-8888-9999-000000000000}"), ntfs140Details);
            Check("ntfs 140 hardware fields", ntfs140Details.Contains("Device Manufacturer: Samsung") &&
                ntfs140Details.Contains("Device Model: 990 PRO") &&
                ntfs140Details.Contains("Device Revision: 1B2QJXD7") &&
                ntfs140Details.Contains("Device Serial Number: S6Z1NJ0T123456") &&
                ntfs140Details.Contains("Bus Type: NVMe (17)") &&
                ntfs140Details.Contains("Adapter Serial Number: ADAPTER123") &&
                !ntfs140Details.Contains("Length"), ntfs140Details);

            DiagnosticEvent ntfs55 = new DiagnosticEvent {
                Id = 55, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Error",
                Message = "The file system structure on the disk is corrupt and unusable."
            };
            ntfs55.Data.Add("\\Device\\HarddiskVolume2");
            ntfs55.Data.Add("0");
            string ntfs55Details = EventLogImporter.BuildDetails(ntfs55,
                EventXml("Microsoft-Windows-Ntfs", 55, "System", ""));
            Check("ntfs 55 positional", ntfs55Details.Contains(
                "Volume / Device: \\Device\\HarddiskVolume2") &&
                !ntfs55Details.Contains("Data 1: 0"), ntfs55Details);

            DiagnosticEvent nv = new DiagnosticEvent {
                Id = 153, Log = "System", Provider = "nvlddmkm", Level = "Error"
            };
            nv.Data.Add("\\Device\\Video8");
            nv.Data.Add("Error occurred on GPUID: 100");
            string nvDetails = EventLogImporter.BuildDetails(nv,
                EventXml("nvlddmkm", 153, "System",
                    P("\\Device\\Video8") + P("Error occurred on GPUID: 100")));
            Check("nvidia 153", nvDetails.Contains("Graphics Device: \\Device\\Video8") &&
                nvDetails.Contains("Driver Error: Error occurred on GPUID: 100") &&
                nvDetails.Contains("GPU ID: 100 (0x64)"), nvDetails);

            DiagnosticEvent display = new DiagnosticEvent {
                Id = 4101, Log = "System", Provider = "Display", Level = "Warning",
                Message = "Display driver nvlddmkm stopped responding and has successfully recovered."
            };
            display.Data.Add("\\Device\\Video8");
            string displayDetails = EventLogImporter.BuildDetails(display,
                EventXml("Display", 4101, "System", P("\\Device\\Video8")));
            Check("display 4101", displayDetails.Contains("Display Driver: nvlddmkm") &&
                displayDetails.Contains("Display Device: \\Device\\Video8"), displayDetails);

            DiagnosticEvent storageNamed = new DiagnosticEvent {
                Id = 129, Log = "System", Provider = "stornvme", Level = "Warning"
            };
            string storageData =
                D("DeviceName", "\\Device\\RaidPort0") +
                D("DriverNameLength", "12") +
                D("Status", "3221225534") +
                D("BusType", "17");
            string storageDetails = EventLogImporter.BuildDetails(storageNamed,
                EventXml("stornvme", 129, "System", storageData));
            Check("storage named", storageDetails.Contains("Device: \\Device\\RaidPort0") &&
                storageDetails.Contains("Status: 0xC000003E (STATUS_DATA_ERROR") &&
                storageDetails.Contains("Bus Type: NVMe (17)") &&
                !storageDetails.Contains("Driver Name Length"), storageDetails);

            DiagnosticEvent disk = new DiagnosticEvent {
                Id = 7, Log = "System", Provider = "disk", Level = "Error"
            };
            disk.Data.Add("\\Device\\Harddisk0\\DR0");
            disk.Data.Add("0");
            disk.Data.Add("3221225534");
            string diskDetails = EventLogImporter.BuildDetails(disk,
                EventXml("disk", 7, "System", ""));
            Check("storage positional", diskDetails.Contains("Device: \\Device\\Harddisk0\\DR0") &&
                diskDetails.Contains("Status / Error Code: 0xC000003E (STATUS_DATA_ERROR"), diskDetails);
        }

        static void TestGenericDetails()
        {
            DiagnosticEvent generic = new DiagnosticEvent {
                Id = 9999, Log = "Application", Provider = "Contoso-Provider", Level = "Information"
            };
            string hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            string blob = "FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210";
            string data =
                D("Item", "first") + D("Item", "second") +
                D("Notes", "line one\nline two") +
                D("Hash", hash) + D("Blob", blob) + D("Zero", "0") +
                D("Status", "0xc0000005") + D("BugcheckCode", "0x124") +
                D("ExceptionCode", "c0000005") +
                D("Guid", "12345678-1234-1234-1234-123456789abc");
            string details = EventLogImporter.BuildDetails(generic,
                EventXml("Contoso-Provider", 9999, "Application", data));
            Check("generic duplicate fields", details.Contains("Item: first") &&
                details.Contains("Item (2): second"), details);
            Check("generic multiline fields", details.Contains("Notes: line one") &&
                details.Contains("  line two"), details);
            Check("generic hash kept blob hidden", details.Contains("Hash: " + hash) &&
                !details.Contains("Blob:") && !details.Contains("FEDCBA") &&
                details.Contains("Guid: 12345678-1234-1234-1234-123456789abc") &&
                !details.Contains("Zero:"), details);
            Check("generic decoded fields", details.Contains(
                "Status: 0xC0000005 (STATUS_ACCESS_VIOLATION") &&
                details.Contains("Bugcheck Code: 0x124 (WHEA_UNCORRECTABLE_ERROR") &&
                details.Contains("Exception Code: c0000005 (Access violation)"), details);
            Check("generic system context", details.Contains("Event Record ID: 123") &&
                details.Contains("Process ID: 4, Thread ID: 8") &&
                details.Contains("S-1-5-18") && details.Contains("Computer: TESTPC") &&
                details.Contains("Event Metadata: Version 1, Task 2, Opcode 0, Keywords 0x8000000000000000"), details);

            DiagnosticEvent positional = new DiagnosticEvent {
                Id = 9998, Log = "System", Provider = "Unknown-Provider"
            };
            positional.Data.Add(new string('B', 64));
            positional.Data.Add("12345678-1234-1234-1234-123456789abc");
            string positionalDetails = EventLogImporter.BuildDetails(positional,
                EventXml("Unknown-Provider", 9998, "System", ""));
            Check("generic positional binary hidden", !positionalDetails.Contains("BBBBBBBB") &&
                positionalDetails.Contains("Data 2: 12345678-1234-1234-1234-123456789abc"), positionalDetails);

            DiagnosticEvent noData = new DiagnosticEvent {
                Id = 17, Log = "System", Provider = "Microsoft-Windows-Subsys-SMSS", Level = "Error"
            };
            string noDataDetails = EventLogImporter.BuildDetails(noData,
                EventXml("Microsoft-Windows-Subsys-SMSS", 17, "System", ""));
            Check("generic baseline context only", noDataDetails.Contains("Event Record ID: 123") &&
                noDataDetails.Contains("Process ID: 4, Thread ID: 8") &&
                noDataDetails.Contains("S-1-5-18"), noDataDetails);

            string err1053 = EventDetails.FormatErrorText("%%1053");
            string errWin32 = EventDetails.FormatErrorText("%%2147942402");
            Check("error text decode", err1053.StartsWith("0x0000041D (") && err1053.EndsWith(")") &&
                errWin32.StartsWith("0x80070002 (") && errWin32.EndsWith(")"), err1053 + " / " + errWin32);
        }

        static void TestToolCatalog()
        {
            Dictionary<string, ToolDefinition> tools =
                new Dictionary<string, ToolDefinition>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> groupTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> problems = new List<string>();
            int total = 0;
            foreach (ToolGroupDefinition group in ToolCatalog.Groups)
            {
                if (group == null || string.IsNullOrEmpty(group.Title))
                {
                    problems.Add("empty group title");
                    continue;
                }
                if (!groupTitles.Add(group.Title)) problems.Add("duplicate group " + group.Title);
                if (group.Tools == null || group.Tools.Length == 0)
                {
                    problems.Add("empty group " + group.Title);
                    continue;
                }
                foreach (ToolDefinition tool in group.Tools)
                {
                    total++;
                    if (tool == null)
                    {
                        problems.Add("null tool in " + group.Title);
                        continue;
                    }
                    if (string.IsNullOrEmpty(tool.Label)) problems.Add("empty label in " + group.Title);
                    else if (tools.ContainsKey(tool.Label)) problems.Add("duplicate label " + tool.Label);
                    else tools[tool.Label] = tool;
                    if (string.IsNullOrEmpty(tool.Description)) problems.Add("empty description " + tool.Label);
                    if (string.IsNullOrEmpty(tool.Target)) problems.Add("empty target " + tool.Label);
                    if (tool.Args == null) problems.Add("null args " + tool.Label);
                    string target = tool.Target ?? "";
                    if (target.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                        problems.Add("non-https external link " + tool.Label);
                    bool external = target.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        target.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                        target.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase);
                    if (external && !string.IsNullOrEmpty(tool.Args))
                        problems.Add("external target has arguments " + tool.Label);
                }
            }
            Check("catalog structure", problems.Count == 0 && total >= 170,
                "total=" + total.ToString(CultureInfo.InvariantCulture) + "; " +
                string.Join("; ", problems.ToArray()));
            Check("catalog new groups", groupTitles.Contains("TROUBLESHOOTING & PERFORMANCE") &&
                groupTitles.Contains("SYSTEM & SECURITY TOOLS") &&
                groupTitles.Contains("NETWORK & CONNECTIVITY") &&
                groupTitles.Contains("SECURITY & BOOT") &&
                groupTitles.Contains("PERFORMANCE & LOGS") &&
                groupTitles.Contains("ONE-CLICK CHECKS (READ-ONLY)") &&
                groupTitles.Contains("ADVANCED / EXPERT"),
                string.Join(", ", groupTitles.ToArray()));
            Check("catalog portable and reference groups",
                groupTitles.Contains("SYSINTERNALS & PORTABLE TOOLS") &&
                groupTitles.Contains("STORAGE, NETWORK & HARDWARE TOOLS") &&
                groupTitles.Contains("VENDOR SSD TOOLS") &&
                groupTitles.Contains("CPU / GPU / RAM DIAGNOSTICS") &&
                groupTitles.Contains("NIROSOFT PORTABLE UTILITIES") &&
                groupTitles.Contains("CRASH / DEBUG DEVELOPMENT") &&
                groupTitles.Contains("REFERENCE LINKS"),
                string.Join(", ", groupTitles.ToArray()));

            List<string> missing = new List<string>();
            RequireTool(tools, missing, "Performance Monitor", "perfmon.msc", "", false);
            RequireTool(tools, missing, "Troubleshooters hub", "ms-settings:troubleshoot", "", false);
            RequireTool(tools, missing, "Hardware and Devices troubleshooter", "msdt.exe", "/id DeviceDiagnostic", false);
            RequireTool(tools, missing, "Power troubleshooter", "msdt.exe", "/id PowerDiagnostic", false);
            RequireTool(tools, missing, "Windows Update troubleshooter", "msdt.exe", "/id WindowsUpdateDiagnostic", false);
            RequireTool(tools, missing, "Program Compatibility troubleshooter", "msdt.exe", "/id PCWDiagnostic", false);
            RequireTool(tools, missing, "Network Adapter troubleshooter", "msdt.exe", "/id NetworkDiagnosticsNetworkAdapter", false);
            RequireTool(tools, missing, "Windows Features", "optionalfeatures.exe", "", false);
            RequireTool(tools, missing, "Installed apps", "ms-settings:appsfeatures", "", false);
            RequireTool(tools, missing, "TPM Management", "tpm.msc", "", false);
            RequireTool(tools, missing, "BitLocker Drive Encryption", "control.exe", "/name Microsoft.BitLockerDriveEncryption", false);
            RequireTool(tools, missing, "Windows Firewall", "wf.msc", "", false);
            RequireTool(tools, missing, "Certificate Manager (Local Computer)", "certlm.msc", "", false);
            RequireTool(tools, missing, "Local Users and Groups", "lusrmgr.msc", "", false);
            RequireTool(tools, missing, "Shared Folders", "fsmgmt.msc", "", false);
            RequireTool(tools, missing, "Print Management", "printmanagement.msc", "", false);
            RequireTool(tools, missing, "Component Services", "comexp.msc", "", false);
            RequireTool(tools, missing, "Group Policy Results", "cmd.exe",
                "/k gpresult /h \"%USERPROFILE%\\Desktop\\gpresult.html\"", false);
            RequireTool(tools, missing, "Windows Security", "ms-settings:windowsdefender", "", false);
            RequireTool(tools, missing, "Steps Recorder", "psr.exe", "", false);
            RequireTool(tools, missing, "Windows Performance Recorder", "cmd.exe", "/k wpr -help", false);
            RequireTool(tools, missing, "Driver Verifier status", "cmd.exe", "/k verifier /query", true);
            RequireTool(tools, missing, "Driver Verifier enable", "cmd.exe", "/k verifier /standard /all", true);
            RequireTool(tools, missing, "Driver Verifier reset", "cmd.exe", "/k verifier /reset", true);
            RequireTool(tools, missing, "Start WPR CPU trace", "cmd.exe", "/k wpr -start CPU -filemode", true);
            RequireTool(tools, missing, "Stop WPR trace", "cmd.exe",
                "/k wpr -stop \"%USERPROFILE%\\Desktop\\WPR-Trace.etl\" \"Nias Workshop diagnostic trace\"", true);
            RequireTool(tools, missing, "Network reset (Winsock/IP)", "cmd.exe",
                "/k netsh winsock reset & netsh int ip reset & ipconfig /flushdns", true);
            RequireTool(tools, missing, "chkdsk /f (repair system drive)", "cmd.exe",
                "/k chkdsk %SystemDrive% /f", true);
            Check("catalog windows tools", missing.Count == 0, string.Join("; ", missing.ToArray()));

            List<string> checkProblems = new List<string>();
            RequireCheck(tools, checkProblems, "Recent critical/error events", false,
                "Get-WinEvent -FilterHashtable @{LogName='System','Application'; Level=1,2");
            RequireCheck(tools, checkProblems, "Failed automatic services", false,
                "Win32_Service");
            RequireCheck(tools, checkProblems, "Problem devices (PnPUtil)", false,
                "pnputil /enum-devices /problem");
            RequireCheck(tools, checkProblems, "Reliability history", false,
                "Win32_ReliabilityRecords");
            RequireCheck(tools, checkProblems, "Boot events", false,
                "Microsoft-Windows-Kernel-Boot/Operational");
            RequireCheck(tools, checkProblems, "Boot performance", true,
                "Microsoft-Windows-Diagnostics-Performance/Operational");
            RequireCheck(tools, checkProblems, "Windows Update failures", false,
                "Microsoft-Windows-WindowsUpdateClient/Operational");
            RequireCheck(tools, checkProblems, "Windows Update log", true,
                "Get-WindowsUpdateLog");
            RequireCheck(tools, checkProblems, "Top CPU processes", false,
                "Sort-Object CPU -Descending");
            RequireCheck(tools, checkProblems, "Top memory processes", false,
                "Sort-Object WS -Descending");
            RequireCheck(tools, checkProblems, "Network configuration", false,
                "Get-NetIPConfiguration; Get-NetAdapter; Get-NetRoute; Get-DnsClientCache");
            RequireCheck(tools, checkProblems, "Connectivity / DNS", false,
                "Test-NetConnection 8.8.8.8 -InformationLevel Detailed; Resolve-DnsName microsoft.com");
            RequireCheck(tools, checkProblems, "Active TCP connections", false,
                "Get-NetTCPConnection");
            RequireCheck(tools, checkProblems, "Wi-Fi report", true,
                "netsh wlan show wlanreport");
            RequireCheck(tools, checkProblems, "Defender status and threats", false,
                "Get-MpComputerStatus");
            RequireCheck(tools, checkProblems, "Defender status and threats", false,
                "Get-MpThreatDetection");
            RequireCheck(tools, checkProblems, "Security & boot integrity", true,
                "Get-BitLockerVolume");
            RequireCheck(tools, checkProblems, "Security & boot integrity", true,
                "Get-Tpm");
            RequireCheck(tools, checkProblems, "Security & boot integrity", true,
                "Confirm-SecureBootUEFI");
            RequireCheck(tools, checkProblems, "Security & boot integrity", true,
                "Win32_DeviceGuard");
            RequireCheck(tools, checkProblems, "Code Integrity events", false,
                "Microsoft-Windows-CodeIntegrity/Operational");
            RequireCheck(tools, checkProblems, "Time sync", false,
                "w32tm /query /status");
            RequireCheck(tools, checkProblems, "Startup items", false,
                "Win32_StartupCommand");
            RequireCheck(tools, checkProblems, "Storage / Ntfs events", true,
                "Microsoft-Windows-Ntfs/Operational");
            RequireCheck(tools, checkProblems, "Storage / Ntfs events", true,
                "Microsoft-Windows-Storage-Storport/Operational");
            Check("catalog one-click checks", checkProblems.Count == 0,
                string.Join("; ", checkProblems.ToArray()));

            List<string> externalProblems = new List<string>();
            RequireExternal(tools, externalProblems, "Process Explorer",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer");
            RequireExternal(tools, externalProblems, "Process Monitor",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/procmon");
            RequireExternal(tools, externalProblems, "Autoruns",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/autoruns");
            RequireExternal(tools, externalProblems, "TCPView",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/tcpview");
            RequireExternal(tools, externalProblems, "RAMMap",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/rammap");
            RequireExternal(tools, externalProblems, "VMMap",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/vmmap");
            RequireExternal(tools, externalProblems, "Handle",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/handle");
            RequireExternal(tools, externalProblems, "ProcDump",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/procdump");
            RequireExternal(tools, externalProblems, "DebugView",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/debugview");
            RequireExternal(tools, externalProblems, "Sigcheck",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/sigcheck");
            RequireExternal(tools, externalProblems, "Sysinternals Suite",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/sysinternals-suite");
            RequireExternal(tools, externalProblems, "Sysmon",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/sysmon");
            RequireExternal(tools, externalProblems, "LiveKD",
                "https://learn.microsoft.com/en-us/sysinternals/downloads/livekd");
            RequireExternal(tools, externalProblems, "Smartmontools",
                "https://www.smartmontools.org/");
            RequireExternal(tools, externalProblems, "GSmartControl",
                "https://gsmartcontrol.shaduri.dev/");
            RequireExternal(tools, externalProblems, "Hard Disk Sentinel",
                "https://www.hdsentinel.com/");
            RequireExternal(tools, externalProblems, "Victoria",
                "https://hdd.by/victoria/");
            RequireExternal(tools, externalProblems, "Wireshark",
                "https://www.wireshark.org/download.html");
            RequireExternal(tools, externalProblems, "Npcap",
                "https://npcap.com/");
            RequireExternal(tools, externalProblems, "PingPlotter",
                "https://www.pingplotter.com/");
            RequireExternal(tools, externalProblems, "iperf3",
                "https://software.es.net/iperf/");
            RequireExternal(tools, externalProblems, "Speedtest CLI",
                "https://www.speedtest.net/apps/cli");
            RequireExternal(tools, externalProblems, "Samsung Magician",
                "https://semiconductor.samsung.com/consumer-storage/support/tools/");
            RequireExternal(tools, externalProblems, "Crucial Storage Executive",
                "https://www.crucial.com/support/storage-executive");
            RequireExternal(tools, externalProblems, "WD Dashboard",
                "https://support.wdc.com/downloads.aspx?p=279");
            RequireExternal(tools, externalProblems, "Seagate SeaTools",
                "https://www.seagate.com/support/downloads/seatools/");
            RequireExternal(tools, externalProblems, "Kingston SSD Manager",
                "https://www.kingston.com/en/support/technical/ssdmanager");
            RequireExternal(tools, externalProblems, "SK hynix Drive Manager",
                "https://ssd.skhynix.com/download/");
            RequireExternal(tools, externalProblems, "Solidigm Storage Tool",
                "https://www.solidigm.com/us/en/support-page/drivers-downloads/ka-00085.html");
            RequireExternal(tools, externalProblems, "Intel Memory and Storage Tool",
                "https://www.intel.com/content/www/us/en/download/19520/intel-memory-and-storage-tool-cli-command-line-interface.html");
            RequireExternal(tools, externalProblems, "Intel Processor Diagnostic Tool",
                "https://www.intel.com/content/www/us/en/download/15951/intel-processor-diagnostic-tool.html");
            RequireExternal(tools, externalProblems, "Core Temp",
                "https://www.alcpu.com/CoreTemp/");
            RequireExternal(tools, externalProblems, "HWMonitor",
                "https://www.cpuid.com/softwares/hwmonitor.html");
            RequireExternal(tools, externalProblems, "AIDA64",
                "https://www.aida64.com/downloads");
            RequireExternal(tools, externalProblems, "Cinebench",
                "https://www.maxon.net/en/cinebench");
            RequireExternal(tools, externalProblems, "3DMark",
                "https://benchmarks.ul.com/3dmark/download");
            RequireExternal(tools, externalProblems, "Unigine",
                "https://benchmark.unigine.com/");
            RequireExternal(tools, externalProblems, "Display Driver Uninstaller (DDU)",
                "https://www.wagnardsoft.com/");
            RequireExternal(tools, externalProblems, "OCCT",
                "https://www.ocbase.com/");
            RequireExternal(tools, externalProblems, "Prime95",
                "https://www.mersenne.org/download/");
            RequireExternal(tools, externalProblems, "FurMark",
                "https://geeks3d.com/furmark/");
            RequireExternal(tools, externalProblems, "Karhu RAM Test",
                "https://www.karhusoftware.com/ramtest/");
            RequireExternal(tools, externalProblems, "HCI MemTest",
                "https://hcidesign.com/memtest/");
            RequireExternal(tools, externalProblems, "y-cruncher",
                "https://www.numberworld.org/y-cruncher/");
            RequireExternal(tools, externalProblems, "AppCrashView",
                "https://www.nirsoft.net/utils/app_crash_view.html");
            RequireExternal(tools, externalProblems, "LastActivityView",
                "https://www.nirsoft.net/utils/computer_activity_view.html");
            RequireExternal(tools, externalProblems, "FullEventLogView",
                "https://www.nirsoft.net/utils/full_event_log_view.html");
            RequireExternal(tools, externalProblems, "USBDeview",
                "https://www.nirsoft.net/utils/usb_devices_view.html");
            RequireExternal(tools, externalProblems, "DevManView",
                "https://www.nirsoft.net/utils/device_manager_view.html");
            RequireExternal(tools, externalProblems, "DriverView",
                "https://www.nirsoft.net/utils/driverview.html");
            RequireExternal(tools, externalProblems, "ServiWin",
                "https://www.nirsoft.net/utils/serviwin.html");
            RequireExternal(tools, externalProblems, "WinDbg / Debugging Tools for Windows",
                "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/");
            RequireExternal(tools, externalProblems, "Windows Performance Analyzer / Windows ADK",
                "https://learn.microsoft.com/en-us/windows-hardware/get-started/adk-install");
            RequireExternal(tools, externalProblems, "Dependencies",
                "https://github.com/lucasg/Dependencies");
            RequireExternal(tools, externalProblems, "Application Verifier",
                "https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/application-verifier");
            RequireExternal(tools, externalProblems, "Microsoft bug check code reference",
                "https://learn.microsoft.com/en-us/windows-hardware/drivers/debugger/bug-check-code-reference2");
            RequireExternal(tools, externalProblems, "Windows release health / known issues",
                "https://learn.microsoft.com/en-us/windows/release-health/");
            RequireExternal(tools, externalProblems, "Microsoft Update Catalog",
                "https://www.catalog.update.microsoft.com/");
            RequireExternal(tools, externalProblems, "Powercfg command-line options",
                "https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/powercfg-command-line-options");
            RequireExternal(tools, externalProblems, "DISM documentation",
                "https://learn.microsoft.com/en-us/windows-hardware/manufacture/desktop/deployment-image-servicing-and-management--dism--command-line-options");
            RequireExternal(tools, externalProblems, "SFC documentation",
                "https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/sfc");
            RequireExternal(tools, externalProblems, "chkdsk documentation",
                "https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/chkdsk");
            RequireExternal(tools, externalProblems, "PnPUtil documentation",
                "https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil");
            RequireExternal(tools, externalProblems, "WHEA documentation",
                "https://learn.microsoft.com/en-us/windows-hardware/drivers/whea/");
            RequireExternal(tools, externalProblems, "Driver Verifier documentation",
                "https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/driver-verifier");
            RequireExternal(tools, externalProblems, "Windows Performance Recorder/Analyzer documentation",
                "https://learn.microsoft.com/en-us/windows-hardware/test/wpt/");
            RequireExternal(tools, externalProblems, "Sysinternals documentation",
                "https://learn.microsoft.com/en-us/sysinternals/resources/");
            Check("catalog portable and reference links", externalProblems.Count == 0,
                string.Join("; ", externalProblems.ToArray()));
        }

        static void TestAboutInfo()
        {
            string version = AboutInfo.FormatVersion("1.2.3", "1.2.3.0");
            Check("about version text", version == "Version 1.2.3 (build 1.2.3.0)", version);
            Check("about author", AboutInfo.Author.Contains("Nias Workshop") &&
                AboutInfo.Author.Contains("Giampanos"), AboutInfo.Author);
            Check("about repository link",
                AboutInfo.RepositoryUrl == "https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool" &&
                AboutInfo.ReleasesUrl == AboutInfo.RepositoryUrl + "/releases/latest" &&
                AboutInfo.SigningPolicyUrl == AboutInfo.RepositoryUrl + "/blob/main/CODE_SIGNING_POLICY.md" &&
                AboutInfo.LicenseUrl == AboutInfo.RepositoryUrl + "/blob/main/LICENSE",
                AboutInfo.RepositoryUrl);
            Check("about signed text", AboutInfo.FormatSigning("CN=Nias Workshop").Contains("CN=Nias Workshop"),
                AboutInfo.FormatSigning("CN=Nias Workshop"));
            Check("about unsigned text", AboutInfo.FormatSigning(null).Contains("Unsigned build"),
                AboutInfo.FormatSigning(null));
            string clipboard = AboutInfo.BuildClipboardText("1.2.3", "1.2.3.0", "Signed with CN=Nias Workshop");
            Check("about clipboard text", clipboard.Contains(AboutInfo.ProductName) &&
                clipboard.Contains("Version: 1.2.3 (build 1.2.3.0)") &&
                clipboard.Contains("Author: " + AboutInfo.Author) &&
                clipboard.Contains("License: " + AboutInfo.LicenseName) &&
                clipboard.Contains("Repository: " + AboutInfo.RepositoryUrl), clipboard);
        }

        static void TestUpdateChecker()
        {
            Check("update url", AboutInfo.LatestReleaseApiUrl ==
                "https://api.github.com/repos/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/latest" &&
                AboutInfo.LatestDownloadUrl == AboutInfo.RepositoryUrl +
                    "/releases/latest/download/Nias.Workshop.Diagnostic.Tool.exe",
                AboutInfo.LatestDownloadUrl);
            Check("update parses tag",
                UpdateChecker.ParseLatestTag("{\"tag_name\":\"v1.4.27\",\"name\":\"Release\"}") == "1.4.27",
                UpdateChecker.ParseLatestTag("{\"tag_name\":\"v1.4.27\"}"));
            Check("update compares versions",
                UpdateChecker.IsNewer("v1.4.28", "1.4.27") &&
                !UpdateChecker.IsNewer("1.4.27", "1.4.27") &&
                !UpdateChecker.IsNewer("1.4.26", "1.4.27") &&
                !UpdateChecker.IsNewer("1.4.27", "1.4.27.0") &&
                UpdateChecker.IsNewer("1.4.27.1", "1.4.27") &&
                UpdateChecker.CompareVersions("1.4.10", "1.4.9") > 0,
                "version compare failed");
            Check("update missing tag rejected", ThrowsFormat(delegate {
                UpdateChecker.ParseLatestTag("{}");
            }), "missing tag not rejected");
            Check("update redirect tag",
                UpdateChecker.ParseTagFromLocation(
                    "https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/tag/v1.4.30") == "1.4.30" &&
                UpdateChecker.ParseTagFromLocation(
                    "/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/tag/v1.4.31?x=1") == "1.4.31" &&
                UpdateChecker.ParseTagFromLocation(
                    "https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases") == null,
                "redirect tag parse failed");
            string downloadPath = UpdateInstaller.BuildDownloadPath("v1.2.3");
            Check("update download path",
                Path.GetFileName(downloadPath) == "NiasWorkshopDiagnosticTool-1.2.3.exe" &&
                Path.GetDirectoryName(downloadPath).EndsWith("NiasWorkshopUpdate"),
                downloadPath);
            Check("update publisher check",
                UpdateInstaller.IsTrustedPublisher("CN=Nias Workshop") &&
                !UpdateInstaller.IsTrustedPublisher("CN=Someone Else") &&
                !UpdateInstaller.IsTrustedPublisher(null), "publisher check failed");
        }

        static void TestSpecMonitors()
        {
            Check("monitor code parse",
                SpecProbe.ParseMonitorCode(
                    "MONITOR\\AUS3206\\{4d36e96e-e325-11ce-bfc1-08002be10318}\\0000") == "AUS3206" &&
                SpecProbe.ParseMonitorCode(
                    "DISPLAY\\GSM59C6\\5&2cf3062c&2&UID4352_0") == "GSM59C6" &&
                SpecProbe.ParseMonitorCode("") == "" &&
                SpecProbe.ParseMonitorCode("no-backslash") == "",
                "monitor code parse failed");
            Check("monitor edid text",
                SpecProbe.DecodeEdidText(new ushort[] { (ushort)'X', (ushort)'G', (ushort)'3', (ushort)'2', 0, 0 }) == "XG32" &&
                SpecProbe.DecodeEdidText(null) == "" &&
                SpecProbe.DecodeEdidText("  Name  ") == "Name",
                "edid text decode failed");
            Check("monitor connection map",
                SpecProbe.MapVideoOutput(5) == "HDMI" &&
                SpecProbe.MapVideoOutput(10) == "DisplayPort" &&
                SpecProbe.MapVideoOutput(0) == "VGA" &&
                SpecProbe.MapVideoOutput(4) == "DVI" &&
                SpecProbe.MapVideoOutput(-1) == "",
                "connection map failed");
            Check("monitor format",
                SpecProbe.FormatMonitorLine("XG32UCDS", "AUS3206", "AUS",
                    70, 39, 3840, 2160, 144, 10, true) ==
                    "ASUS XG32UCDS \u00B7 31.5 in \u00B7 3840 x 2160 @ 144 Hz \u00B7 DisplayPort \u00B7 Primary" &&
                SpecProbe.FormatMonitorLine("2D FHD LG TV", "GSM59C6", "GSM",
                    51, 29, 1920, 1080, 60, 5, false) ==
                    "2D FHD LG TV \u00B7 23.1 in \u00B7 1920 x 1080 @ 60 Hz \u00B7 HDMI" &&
                SpecProbe.FormatMonitorLine("Generic PnP Monitor", "DELA1B5", "DEL",
                    0, 0, 0, 0, 0, -1, false) == "Dell DELA1B5" &&
                SpecProbe.FormatMonitorLine("Some Monitor", "XYZ1234", "XYZ",
                    0, 0, 0, 0, 0, -1, false) == "Some Monitor",
                "monitor format failed");
        }

        static bool ThrowsFormat(Action action)
        {
            try { action(); return false; }
            catch (FormatException) { return true; }
        }

        static void RequireTool(Dictionary<string, ToolDefinition> tools, List<string> missing,
            string label, string target, string args, bool admin)
        {
            ToolDefinition tool;
            if (!tools.TryGetValue(label, out tool))
            {
                missing.Add("missing " + label);
                return;
            }
            if (!string.Equals(tool.Target, target, StringComparison.OrdinalIgnoreCase))
                missing.Add(label + " target=" + tool.Target);
            if (!string.Equals(tool.Args ?? "", args ?? "", StringComparison.Ordinal))
                missing.Add(label + " args=" + tool.Args);
            if (tool.Admin != admin) missing.Add(label + " admin=" + tool.Admin);
        }

        static void RequireCheck(Dictionary<string, ToolDefinition> tools, List<string> problems,
            string label, bool admin, string fragment)
        {
            ToolDefinition tool;
            if (!tools.TryGetValue(label, out tool))
            {
                problems.Add("missing " + label);
                return;
            }
            bool isCommand = string.Equals(tool.Target, "powershell.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(tool.Target, "cmd.exe", StringComparison.OrdinalIgnoreCase);
            if (!isCommand) problems.Add(label + " target=" + tool.Target);
            if (tool.Admin != admin) problems.Add(label + " admin=" + tool.Admin);
            if ((tool.Args ?? "").IndexOf(fragment, StringComparison.OrdinalIgnoreCase) < 0)
                problems.Add(label + " missing command fragment: " + fragment);
        }

        static void RequireExternal(Dictionary<string, ToolDefinition> tools, List<string> problems,
            string label, string target)
        {
            ToolDefinition tool;
            if (!tools.TryGetValue(label, out tool))
            {
                problems.Add("missing " + label);
                return;
            }
            if (!string.Equals(tool.Target, target, StringComparison.OrdinalIgnoreCase))
                problems.Add(label + " target=" + tool.Target);
            if (!string.IsNullOrEmpty(tool.Args))
                problems.Add(label + " args=" + tool.Args);
            if (tool.Admin) problems.Add(label + " admin=true");
            if (!tool.Target.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                problems.Add(label + " is not https");
        }

        static DiagnosticEvent NewTestEvent(int id, string log, string provider, string level,
            DateTime localTime, string message)
        {
            DiagnosticEvent item = new DiagnosticEvent {
                Id = id, Log = log, Provider = provider, Level = level, Message = message,
                Time = localTime,
                TimeUtc = DateTime.SpecifyKind(localTime.ToUniversalTime(), DateTimeKind.Utc),
                Severity = EventSeverity.Normalize(level)
            };
            item.Category = Scanner.Category(item);
            item.Title = Scanner.Title(item);
            return item;
        }

        static Dictionary<string, object> JsonObject(object value)
        {
            return value as Dictionary<string, object>;
        }

        static object[] JsonArray(object value)
        {
            object[] array = value as object[];
            if (array != null) return array;
            System.Collections.ArrayList list = value as System.Collections.ArrayList;
            if (list != null) return list.ToArray();
            return new object[0];
        }

        static object JsonField(Dictionary<string, object> obj, string key)
        {
            if (obj == null || !obj.ContainsKey(key)) return null;
            return obj[key];
        }

        static string JsonText(Dictionary<string, object> obj, string key)
        {
            object value = JsonField(obj, key);
            if (value == null) return "";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        static int JsonInt(Dictionary<string, object> obj, string key)
        {
            object value = JsonField(obj, key);
            if (value == null) return -999999;
            return Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        static bool JsonBool(Dictionary<string, object> obj, string key)
        {
            object value = JsonField(obj, key);
            if (value == null) return false;
            return Convert.ToBoolean(value, CultureInfo.InvariantCulture);
        }

        static void TestEvidenceFoundation()
        {
            Check("severity names", EventSeverity.Normalize("Critical") == "Critical" &&
                EventSeverity.Normalize("error") == "Error" &&
                EventSeverity.Normalize("warning") == "Warning" &&
                EventSeverity.Normalize("Information") == "Information" &&
                EventSeverity.Normalize("Verbose") == "Verbose", "name normalization failed");
            Check("severity numbers", EventSeverity.Normalize("1") == "Critical" &&
                EventSeverity.Normalize("2") == "Error" && EventSeverity.Normalize("3") == "Warning" &&
                EventSeverity.Normalize("4") == "Information" && EventSeverity.Normalize("5") == "Verbose" &&
                EventSeverity.Normalize("0") == "Information", "numeric normalization failed");
            Check("severity synonyms", EventSeverity.Normalize("Fatal") == "Critical" &&
                EventSeverity.Normalize("warn") == "Warning" && EventSeverity.Normalize("debug") == "Verbose" &&
                EventSeverity.Normalize("") == "Unknown" && EventSeverity.Normalize(null) == "Unknown" &&
                EventSeverity.Normalize("nonsense") == "Unknown", "synonym normalization failed");
            Check("severity from number", EventSeverity.FromLevelNumber(1) == "Critical" &&
                EventSeverity.FromLevelNumber(2) == "Error" && EventSeverity.FromLevelNumber(3) == "Warning" &&
                EventSeverity.FromLevelNumber(4) == "Information" && EventSeverity.FromLevelNumber(5) == "Verbose" &&
                EventSeverity.FromLevelNumber(99) == "Unknown", "FromLevelNumber failed");
            Check("severity effective", EventSeverity.Effective(new DiagnosticEvent { Severity = "fatal", Level = "Warning" }) == "Critical" &&
                EventSeverity.Effective(new DiagnosticEvent { Level = "error" }) == "Error" &&
                EventSeverity.Effective(new DiagnosticEvent { Severity = "Information", Level = "Error" }) == "Information" &&
                EventSeverity.Effective(null) == "Unknown", "effective severity failed");
            Check("severity level helpers", EventSeverity.IsErrorLevel("Critical") && EventSeverity.IsErrorLevel("error") &&
                !EventSeverity.IsErrorLevel("Warning") && EventSeverity.IsWarningLevel("warn") &&
                !EventSeverity.IsWarningLevel("Information") && EventSeverity.Rank("Critical") > EventSeverity.Rank("Warning") &&
                EventSeverity.Display("warn") == "Warning", "level helpers failed");

            DiagnosticEvent ntfsHealthy = new DiagnosticEvent {
                Id = 98, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Information",
                Message = "Volume Boot is healthy. No action is needed."
            };
            string code, reason;
            bool kept = Scanner.FinalizeEvent(ntfsHealthy, out code, out reason);
            Check("routine ntfs healthy filtered", !kept && code == "ntfs-healthy" &&
                ntfsHealthy.IsRoutine && ntfsHealthy.RoutineReason.Length > 10 &&
                ntfsHealthy.Severity == "Information", code + " / " + reason);

            DiagnosticEvent ntfsDamaged = new DiagnosticEvent {
                Id = 98, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Warning",
                Message = "Volume Boot has errors and may be damaged."
            };
            kept = Scanner.FinalizeEvent(ntfsDamaged, out code, out reason);
            Check("routine ntfs warning kept", kept && !ntfsDamaged.IsRoutine, code + " / " + reason);

            DiagnosticEvent whea = new DiagnosticEvent {
                Id = 17, Log = "System", Provider = "Microsoft-Windows-WHEA-Logger", Level = "Warning",
                Message = "A corrected hardware error has occurred."
            };
            kept = Scanner.FinalizeEvent(whea, out code, out reason);
            Check("routine whea 17 kept", kept && whea.Category == "Hardware", code + " / " + whea.Category);

            DiagnosticEvent nonWhea = new DiagnosticEvent {
                Id = 17, Log = "System", Provider = "Contoso-Updater", Level = "Warning",
                Message = "Update channel changed."
            };
            kept = Scanner.FinalizeEvent(nonWhea, out code, out reason);
            Check("routine non-whea 17 filtered", !kept && code == "non-whea-id" &&
                nonWhea.RoutineReason.Contains("WHEA") && nonWhea.RoutineReason.Contains("Contoso-Updater"),
                code + " / " + reason);

            DiagnosticEvent ntfs55 = new DiagnosticEvent {
                Id = 55, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Warning",
                Message = "The file system structure on the disk is corrupt and unusable."
            };
            kept = Scanner.FinalizeEvent(ntfs55, out code, out reason);
            Check("routine ntfs 55 kept", kept, code + " / " + reason);

            DiagnosticEvent other55 = new DiagnosticEvent {
                Id = 55, Log = "Application", Provider = "SomeApp", Level = "Warning",
                Message = "Application warning."
            };
            kept = Scanner.FinalizeEvent(other55, out code, out reason);
            Check("routine non-ntfs 55 filtered", !kept && code == "non-ntfs-id-55", code + " / " + reason);

            DiagnosticEvent scm = new DiagnosticEvent {
                Id = 7000, Log = "System", Provider = "Service Control Manager", Level = "Error",
                Message = "The DemoService service failed to start due to the following error: The service did not respond."
            };
            kept = Scanner.FinalizeEvent(scm, out code, out reason);
            Check("routine scm 7000 kept", kept, code + " / " + reason);

            DiagnosticEvent nonScm = new DiagnosticEvent {
                Id = 7000, Log = "Application", Provider = "Contoso-Installer", Level = "Error",
                Message = "The installer failed to start."
            };
            kept = Scanner.FinalizeEvent(nonScm, out code, out reason);
            Check("routine non-scm 7000 filtered", !kept && code == "non-scm-service-id", code + " / " + reason);

            DateTime g0 = new DateTime(2026, 3, 1, 12, 0, 0);
            DiagnosticEvent p1 = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error",
                Message = "Faulting application demo.exe", Time = g0, RecordId = 1
            };
            p1.StructuredFields.Add(new StructuredField("AppName", "demo.exe"));
            p1.StructuredFields.Add(new StructuredField("RecordId", "1"));
            p1.StructuredFields.Add(new StructuredField("TimeCreated", "2026-03-01T12:00:00Z"));
            DiagnosticEvent p2 = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error",
                Message = "Faulting application demo.exe", Time = g0.AddMinutes(5), RecordId = 2
            };
            p2.StructuredFields.Add(new StructuredField("AppName", "demo.exe"));
            p2.StructuredFields.Add(new StructuredField("RecordId", "2"));
            p2.StructuredFields.Add(new StructuredField("TimeCreated", "2026-03-01T12:05:00Z"));
            DiagnosticEvent p3 = new DiagnosticEvent {
                Id = 1000, Log = "Application", Provider = "Application Error", Level = "Error",
                Message = "Faulting application demo.exe", Time = g0.AddMinutes(10), RecordId = 3
            };
            p3.StructuredFields.Add(new StructuredField("AppName", "other.exe"));
            Check("payload grouping excludes volatile fields",
                EventSignature.GroupKey(p1) == EventSignature.GroupKey(p2) &&
                EventSignature.GroupKey(p1) != EventSignature.GroupKey(p3) &&
                !EventSignature.GroupKey(p1).Contains("recordid"),
                EventSignature.GroupKey(p1) + " / " + EventSignature.GroupKey(p3));
            List<EventGroup> payloadGroups = Scanner.Group(new[] { p1, p2, p3 });
            EventGroup demoGroup = payloadGroups.FirstOrDefault(g => g.Events.Count == 2);
            Check("payload grouping keeps different payloads apart", payloadGroups.Count == 2 &&
                demoGroup != null && demoGroup.Latest == p2 &&
                demoGroup.PayloadSummary == "AppName=demo.exe" &&
                demoGroup.Signature.Contains("Faulting application demo.exe") &&
                demoGroup.Signature.Contains("AppName=demo.exe"), payloadGroups.Count.ToString(CultureInfo.InvariantCulture));

            ScanCoverage cov = new ScanCoverage {
                Source = "Live Windows event logs", Mode = "Live scan", RequestedRange = "7 days",
                RequestedMinutes = 10080, RawEventsExamined = 100, DiagnosticEventsKept = 4
            };
            cov.CountFiltered("ntfs-healthy", "healthy NTFS");
            cov.CountFiltered("ntfs-healthy", "healthy NTFS");
            cov.CountFiltered("non-whea-id", "not WHEA");
            cov.AddAccessIssue("Access denied: Setup");
            cov.AddAccessIssue("Access denied: Setup");
            cov.AddNote("Broad scan");
            cov.AddNote("Broad scan");
            cov.Truncated = true;
            Scanner.RecordDumpProbe(cov, 2, "2 crash dumps found");
            Check("coverage filtered accounting", cov.RoutineEventsFiltered == 3 && cov.FilterReasons.Count == 2 &&
                cov.FilterReasons.First(r => r.Code == "ntfs-healthy").Count == 2 &&
                cov.FilterReasons.First(r => r.Code == "non-whea-id").Count == 1,
                cov.RoutineEventsFiltered.ToString(CultureInfo.InvariantCulture));
            Check("coverage dedupe and dump channel", cov.AccessIssues.Count == 1 && cov.Notes.Count == 2 &&
                cov.DumpEventsAdded() == 2 && cov.RawEventsExamined == 100 &&
                cov.DiagnosticEventsKept == 4 && cov.Channels.Count == 1 &&
                cov.Channels[0].Channel == "Crash dump folders" && cov.Channels[0].Kept == 2,
                cov.AccessIssues.Count + "/" + cov.Notes.Count + "/" + cov.DumpEventsAdded());
            string summary = cov.FormatSummary();
            Check("coverage summary text", summary.Contains("Coverage: 100 raw event-log record(s) examined, 4 diagnostic event(s) kept") &&
                summary.Contains("2 crash-dump event(s)") && summary.Contains("3 routine/non-diagnostic event(s) filtered") &&
                summary.Contains("TRUNCATED") && summary.Contains("ntfs-healthy x2") && summary.Contains("non-whea-id x1") &&
                summary.Contains("Broad scan") && summary.Contains("Mode: Live scan") &&
                summary.Contains("7 days (10080 minutes)"), summary);

            ScanCoverage denied = new ScanCoverage { Source = "Live Windows event logs" };
            Scanner.RecordDumpProbe(denied, 0, "Minidump folder access denied");
            Check("coverage dump access issue", denied.DumpEventsAdded() == 0 && denied.AccessIssues.Count == 1 &&
                denied.AccessIssues[0].Contains("denied") && denied.Notes.Count == 0 &&
                denied.ModeLabel() == "Scan", denied.ModeLabel() + "/" + denied.Notes.Count);
        }

        static void TestEvidenceXmlImport()
        {
            string folder = Path.Combine(Path.GetTempPath(), "NiasDiagnosticEvidenceTests");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "full.xml");
            string xml =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<Events xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\">" +
                "<Event><System>" +
                "<Provider Name=\"Application Error\" Guid=\"{A0E9B465-B939-57D7-B27D-95D8E140B700}\"/>" +
                "<EventID Qualifiers=\"0\">1000</EventID>" +
                "<Version>0</Version><Level>2</Level><Task>100</Task><Opcode>0</Opcode>" +
                "<Keywords>0x80000000000000</Keywords>" +
                "<TimeCreated SystemTime=\"2026-12-16T09:04:31.5000000Z\"/>" +
                "<EventRecordID>4242</EventRecordID>" +
                "<Correlation ActivityID=\"{11111111-2222-3333-4444-555555555555}\"/>" +
                "<Execution ProcessID=\"932\" ThreadID=\"1884\"/>" +
                "<Channel>Application</Channel><Computer>TESTPC</Computer>" +
                "<Security UserID=\"S-1-5-18\"/>" +
                "</System><EventData>" +
                "<Data Name=\"AppName\">demo.exe</Data>" +
                "<Data Name=\"ExceptionCode\">c0000005</Data>" +
                "<Data Name=\"FaultingOffset\">000011f0</Data>" +
                "</EventData>" +
                "<RenderingInfo Culture=\"en-US\"><Message>Faulting application demo.exe,   version 1.0.0.0\n" +
                "  Faulting module demo.dll, version 2.0.0.0</Message></RenderingInfo></Event>" +
                "<Event><System><Provider Name=\"Microsoft-Windows-Ntfs\"/><EventID>98</EventID>" +
                "<Level>4</Level><TimeCreated SystemTime=\"2026-12-16T09:05:00.0000000Z\"/>" +
                "<EventRecordID>4243</EventRecordID><Channel>System</Channel><Computer>TESTPC</Computer></System>" +
                "<EventData><Data Name=\"DriveName\">C:</Data></EventData>" +
                "<RenderingInfo Culture=\"en-US\"><Message>Volume C: is healthy. No action is needed.</Message></RenderingInfo></Event>" +
                "<Event><System><Provider Name=\"Contoso-Updater\"/><EventID>17</EventID>" +
                "<Level>3</Level><TimeCreated SystemTime=\"2026-12-16T09:06:00.0000000Z\"/>" +
                "<EventRecordID>4244</EventRecordID><Channel>Application</Channel><Computer>TESTPC</Computer></System>" +
                "<RenderingInfo Culture=\"en-US\"><Message>Update channel changed.</Message></RenderingInfo></Event>" +
                "<Event><System><Provider Name=\"Microsoft-Windows-Kernel-Power\"/><EventID>41</EventID>" +
                "<Level>1</Level><TimeCreated SystemTime=\"2026-12-15T22:00:00.0000000Z\"/>" +
                "<EventRecordID>4245</EventRecordID><Channel>System</Channel><Computer>TESTPC</Computer></System>" +
                "<EventData><Data Name=\"BugcheckCode\">0</Data></EventData>" +
                "<RenderingInfo Culture=\"en-US\"><Message>The system has rebooted without cleanly shutting down first.</Message></RenderingInfo></Event>" +
                "</Events>";
            try
            {
                File.WriteAllText(file, xml, Encoding.UTF8);
                string note;
                EventScanResult result = EventLogImporter.ReadFileDetailed(file, out note);
                Check("evidence xml counts", result.Events.Count == 2 && result.Filtered.Count == 2,
                    result.Events.Count + "/" + result.Filtered.Count + " " + note);
                DiagnosticEvent app = result.Events.FirstOrDefault(e => e.Id == 1000 && e.Log == "Application");
                Check("evidence xml app parsed", app != null, note);
                if (app != null)
                {
                    DateTime expectedUtc = new DateTime(2026, 12, 16, 9, 4, 31, 500, DateTimeKind.Utc);
                    Check("evidence xml system fields", app.RecordId == 4242 && app.ProcessId == 932 &&
                        app.ThreadId == 1884 && app.UserSid == "S-1-5-18" &&
                        app.ActivityId == "{11111111-2222-3333-4444-555555555555}" &&
                        app.Keywords == "0x80000000000000" && app.Task == "100" &&
                        app.Opcode == "0" && app.Version == "0" && app.Computer == "TESTPC",
                        app.RecordId + " " + app.ProcessId + " " + app.ActivityId);
                    Check("evidence xml utc time", app.TimeUtc == expectedUtc &&
                        app.TimeUtc.Kind == DateTimeKind.Utc && app.Time == expectedUtc.ToLocalTime(),
                        app.TimeUtc.ToString("o", CultureInfo.InvariantCulture) + " / " + app.Time.ToString("o", CultureInfo.InvariantCulture));
                    Check("evidence xml canonical severity", app.Level == "Error" && app.Severity == "Error" &&
                        app.Category == "Application Errors", app.Level + "/" + app.Severity + "/" + app.Category);
                    Check("evidence xml payload", app.Data.Count == 3 &&
                        app.FindStructuredField("AppName") == "demo.exe" &&
                        app.StructuredFields.Any(f => f.Name == "ExceptionCode" && f.Value == "c0000005"),
                        app.Data.Count.ToString(CultureInfo.InvariantCulture));
                    Check("evidence xml message lines", app.Message ==
                        "Faulting application demo.exe, version 1.0.0.0\nFaulting module demo.dll, version 2.0.0.0",
                        app.Message.Replace("\r", "\\r").Replace("\n", "\\n"));
                    Check("evidence xml raw and provenance", app.RawXml.Contains("<Event") && !app.RawXmlTruncated &&
                        app.Source.StartsWith("Imported file:", StringComparison.Ordinal) &&
                        app.Details.Contains("App Name: demo.exe"), app.Source);
                }
                DiagnosticEvent critical = result.Events.FirstOrDefault(e => e.Id == 41);
                Check("evidence xml critical level", critical != null && critical.Severity == "Critical" &&
                    critical.Level == "Critical" && critical.Category == "Unexpected Restarts",
                    critical == null ? "missing" : critical.Level + "/" + critical.Severity + "/" + critical.Category);
                Check("evidence xml routine reasons", result.Filtered.Any(f => f.RoutineReasonCode == "ntfs-healthy" && f.IsRoutine) &&
                    result.Filtered.Any(f => f.RoutineReasonCode == "non-whea-id" && f.RoutineReason.Contains("Contoso-Updater")),
                    string.Join(",", result.Filtered.Select(f => f.RoutineReasonCode).ToArray()));
                ScanCoverage cov = result.Coverage;
                Check("evidence xml coverage", cov.RawEventsExamined == 4 && cov.DiagnosticEventsKept == 2 &&
                    cov.RoutineEventsFiltered == 2 && !cov.Truncated && cov.Channels.Count == 1 &&
                    cov.Channels[0].Channel == "full.xml" &&
                    cov.Channels[0].RawEvents == 4 && cov.Channels[0].Kept == 2 && cov.Channels[0].RoutineFiltered == 2 &&
                    cov.FilterReasons.Any(r => r.Code == "ntfs-healthy" && r.Count == 1) &&
                    cov.FilterReasons.Any(r => r.Code == "non-whea-id" && r.Count == 1) &&
                    cov.Source == "Imported file: full.xml" && cov.Mode == "Imported XML export",
                    cov.RawEventsExamined + "/" + cov.DiagnosticEventsKept + "/" + cov.RoutineEventsFiltered);
            }
            finally
            {
                try { Directory.Delete(folder, true); } catch { }
            }

            string raw = "  alpha   beta \r\n\r\n gamma\t delta  ";
            Check("message normalization preserves breaks",
                EventLogImporter.NormalizeMessageText(raw) == "alpha beta\n\ngamma delta",
                EventLogImporter.NormalizeMessageText(raw).Replace("\n", "\\n"));
            string longXml = new string('x', 20000);
            string bounded = EventLogImporter.BoundRawXml(longXml);
            Check("raw xml bounded", bounded.Length == EventLogImporter.RawXmlLimit &&
                bounded.EndsWith("<!-- RawXml truncated -->", StringComparison.Ordinal) &&
                EventLogImporter.BoundRawXml("short") == "short",
                bounded.Length.ToString(CultureInfo.InvariantCulture));
        }

        static void TestIncidentBuilder()
        {
            DateTime t0 = new DateTime(2026, 2, 3, 18, 0, 0);
            DiagnosticEvent whea1 = NewTestEvent(17, "System", "Microsoft-Windows-WHEA-Logger", "Error",
                t0.AddMinutes(-8), "A fatal hardware error has occurred.");
            whea1.RecordId = 501; whea1.ActivityId = "act-incident"; whea1.Category = "Hardware";
            DiagnosticEvent whea2 = NewTestEvent(17, "System", "Microsoft-Windows-WHEA-Logger", "Error",
                t0.AddMinutes(-9), "A fatal hardware error has occurred.");
            whea2.RecordId = 502; whea2.ActivityId = "act-incident"; whea2.Category = "Hardware";
            DiagnosticEvent context = NewTestEvent(7036, "System", "Service Control Manager", "Information",
                t0.AddMinutes(-20), "The Demo service entered the running state.");
            context.RecordId = 500;
            DiagnosticEvent primary = NewTestEvent(1001, "System", "Microsoft-Windows-WER-SystemErrorReporting", "Error",
                t0, "The computer has rebooted from a bugcheck. The bugcheck was: 0x00000124 (0x0000000000000000).");
            primary.BugCheck = 0x124;
            primary.DumpPath = "C:\\Windows\\Minidump\\020326-01.dmp";
            primary.RecordId = 503; primary.ActivityId = "act-incident";
            primary.Category = Scanner.Category(primary); primary.Title = Scanner.Title(primary);
            DiagnosticEvent restart = NewTestEvent(41, "System", "Microsoft-Windows-Kernel-Power", "Critical",
                t0.AddMinutes(2), "The system has rebooted without cleanly shutting down first.");
            restart.RecordId = 504;
            DiagnosticEvent aftermath = NewTestEvent(7036, "System", "Service Control Manager", "Information",
                t0.AddMinutes(5), "The Demo service entered the running state.");
            aftermath.RecordId = 505;
            DiagnosticEvent late = NewTestEvent(51, "System", "Disk", "Warning",
                t0.AddMinutes(180), "An error was detected on device \\Device\\Harddisk0 during a paging operation.");
            late.RecordId = 506;
            List<DiagnosticEvent> list = new List<DiagnosticEvent> { whea1, whea2, context, primary, restart, aftermath, late };
            IncidentBuildResult result = IncidentBuilder.Build(list);
            Check("incident count", result.Incidents.Count == 1, result.Incidents.Count.ToString(CultureInfo.InvariantCulture));
            Check("incident method/coverage statements", result.MethodNote.Contains("correlation ID") &&
                result.UnassignedEventCount == 1 && result.UnassignedStatement.Contains("1 diagnostic event") &&
                result.OverallConfidence == "high", result.UnassignedStatement + " / " + result.OverallConfidence);
            if (result.Incidents.Count == 1)
            {
                Incident inc = result.Incidents[0];
                Check("incident identity", inc.Id == "INC-001" && inc.Kind == "blue-screen" &&
                    inc.Title == "Blue screen 0x00000124" && inc.Anchor == primary,
                    inc.Id + "/" + inc.Kind + "/" + inc.Title);
                Check("incident stop/dump", inc.StopCode == "0x00000124" && inc.StopCodeName.Length > 0 &&
                    inc.DumpPath == primary.DumpPath && inc.AnchorTime == t0 &&
                    inc.AnchorTimeUtc == EventFacts.UtcTime(primary),
                    inc.StopCode + "/" + inc.DumpPath + "/" + inc.StopCodeName);
                Check("incident high confidence", inc.Confidence == "high" && inc.ConfidenceReasons.Count >= 2 &&
                    inc.Limits.Count > 0 && inc.Interpretation.Contains("0x00000124"), inc.Confidence);
                IncidentTimelineEntry wheaEntry = inc.Timeline.FirstOrDefault(en => en.Event == whea1);
                IncidentTimelineEntry whea2Entry = inc.Timeline.FirstOrDefault(en => en.Event == whea2);
                IncidentTimelineEntry contextEntry = inc.Timeline.FirstOrDefault(en => en.Event == context);
                IncidentTimelineEntry primaryEntry = inc.Timeline.FirstOrDefault(en => en.Event == primary);
                IncidentTimelineEntry restartEntry = inc.Timeline.FirstOrDefault(en => en.Event == restart);
                IncidentTimelineEntry afterEntry = inc.Timeline.FirstOrDefault(en => en.Event == aftermath);
                Check("incident timeline relations", wheaEntry != null && wheaEntry.Relation == TimelineRelation.Precursor &&
                    wheaEntry.Correlation == "correlation ID" && wheaEntry.RecurrenceCount == 2 &&
                    whea2Entry != null && whea2Entry.Relation == TimelineRelation.Precursor &&
                    contextEntry != null && contextEntry.Relation == TimelineRelation.Context &&
                    primaryEntry != null && primaryEntry.Relation == TimelineRelation.CrashEvidence &&
                    restartEntry != null && restartEntry.Relation == TimelineRelation.CrashEvidence &&
                    afterEntry != null && afterEntry.Relation == TimelineRelation.Aftermath &&
                    afterEntry.Correlation == "nearest time",
                    (wheaEntry == null ? "whea missing" : wheaEntry.Relation + "/" + wheaEntry.Correlation + "/" + wheaEntry.RecurrenceCount) +
                    " / " + (restartEntry == null ? "restart missing" : restartEntry.Relation) +
                    " / " + (afterEntry == null ? "after missing" : afterEntry.Relation + "/" + afterEntry.Correlation));
                Check("incident timeline ordered", inc.Timeline.Count == 6 &&
                    inc.Timeline[0].Event == context && inc.Timeline[5].Event == aftermath,
                    inc.Timeline.Count.ToString(CultureInfo.InvariantCulture));
                Check("incident recurring precursors", inc.RecurringPrecursors.Count == 1 &&
                    inc.RecurringPrecursors[0].Contains("recurred 2x") &&
                    inc.RecurringPrecursors[0].Contains("WHEA-Logger"),
                    inc.RecurringPrecursors.Count == 0 ? "none" : inc.RecurringPrecursors[0]);
                Check("incident evidence", inc.Evidence.Count >= 3 &&
                    inc.Evidence[0].Relation == TimelineRelation.CrashEvidence,
                    inc.Evidence.Count.ToString(CultureInfo.InvariantCulture));
                EventGroup restartGroup = new EventGroup();
                restartGroup.Events.Add(restart);
                Check("incident find helpers", IncidentBuilder.FindForEvent(result, restart) == inc &&
                    IncidentBuilder.FindForEvent(result, late) == null &&
                    IncidentBuilder.FindForGroup(result, restartGroup) == inc &&
                    IncidentBuilder.FindForGroup(result, new EventGroup()) == null, "find helpers failed");
                string pane = IncidentBuilder.BuildPaneTimeline(inc, primary);
                Check("incident pane timeline", pane.Contains("Blue screen 0x00000124") && pane.Contains("Confidence: High") &&
                    pane.Contains("Stop code: 0x00000124") && pane.Contains(">> [crash evidence]") &&
                    pane.Contains("[precursor]") && pane.Contains("Limits / missing evidence:"), pane);
                string line = IncidentBuilder.FormatEntryLine(primaryEntry, true);
                Check("incident entry line", line.Contains("[crash evidence]") && line.Contains(" UTC") &&
                    line.Contains("Blue screen 0x00000124 | Microsoft-Windows-WER-SystemErrorReporting #1001"), line);
                Check("incident confidence display", IncidentBuilder.ConfidenceDisplay("high") == "High" &&
                    IncidentBuilder.ConfidenceDisplay("") == "Insufficient", IncidentBuilder.ConfidenceDisplay("high"));
            }

            DateTime t1 = new DateTime(2026, 2, 10, 9, 0, 0);
            DiagnosticEvent bugA = NewTestEvent(1001, "System", "Microsoft-Windows-WER-SystemErrorReporting", "Error",
                t1, "The computer has rebooted from a bugcheck. The bugcheck was: 0x0000009c.");
            bugA.BugCheck = 0x9C;
            DiagnosticEvent powerA = NewTestEvent(41, "System", "Microsoft-Windows-Kernel-Power", "Critical",
                t1.AddMinutes(3), "The system has rebooted without cleanly shutting down first.");
            DiagnosticEvent bugB = NewTestEvent(1001, "System", "Microsoft-Windows-WER-SystemErrorReporting", "Error",
                t1.AddDays(2), "The computer has rebooted from a bugcheck. The bugcheck was: 0x00000050.");
            bugB.BugCheck = 0x50;
            IncidentBuildResult separated = IncidentBuilder.Build(new List<DiagnosticEvent> { bugA, powerA, bugB });
            Check("incident merge within window", separated.Incidents.Count == 2 &&
                separated.Incidents[0].Anchor == bugB && separated.Incidents[0].Id == "INC-001" &&
                separated.Incidents[1].Anchor == bugA && separated.Incidents[1].Id == "INC-002" &&
                separated.Incidents[1].Timeline.Count == 2 && separated.Incidents[1].Timeline[1].Event == powerA &&
                separated.UnassignedEventCount == 0 && separated.OverallConfidence == "medium",
                separated.Incidents.Count + " incidents / " + separated.UnassignedStatement + " / " + separated.OverallConfidence);

            DiagnosticEvent restartOnly = NewTestEvent(41, "System", "Microsoft-Windows-Kernel-Power", "Critical",
                t1, "The system has rebooted without cleanly shutting down first.");
            IncidentBuildResult restartResult = IncidentBuilder.Build(new List<DiagnosticEvent> { restartOnly });
            Check("incident restart only", restartResult.Incidents.Count == 1 &&
                restartResult.Incidents[0].Kind == "unexpected-restart" &&
                restartResult.Incidents[0].Confidence == "low" &&
                restartResult.Incidents[0].StopCode == "" &&
                restartResult.Incidents[0].Limits.Any(l => l.Contains("No stop code")) &&
                restartResult.Incidents[0].Interpretation.Contains("Event 41/6008") &&
                restartResult.OverallConfidence == "low",
                restartResult.Incidents.Count == 0 ? "no incident" : restartResult.Incidents[0].Confidence + "/" + restartResult.Incidents[0].Kind);

            DateTime t2 = new DateTime(2026, 2, 12, 14, 0, 0);
            DiagnosticEvent app1 = NewTestEvent(1000, "Application", "Application Error", "Error",
                t2, "Faulting application demo.exe, version 1.0.0.0");
            DiagnosticEvent app2 = NewTestEvent(1000, "Application", "Application Error", "Error",
                t2.AddMinutes(2), "Faulting application demo.exe, version 1.0.0.0");
            DiagnosticEvent app3 = NewTestEvent(1000, "Application", "Application Error", "Error",
                t2.AddMinutes(4), "Faulting application demo.exe, version 1.0.0.0");
            app1.RecordId = 1; app2.RecordId = 2; app3.RecordId = 3;
            app1.Details = "App Name: demo.exe"; app2.Details = "App Name: demo.exe"; app3.Details = "App Name: demo.exe";
            IncidentBuildResult appResult = IncidentBuilder.Build(new List<DiagnosticEvent> { app1, app2, app3 });
            Check("incident app cluster", appResult.Incidents.Count == 1 &&
                appResult.Incidents[0].Kind == "application-crash" &&
                appResult.Incidents[0].Title == "Application crash cluster" &&
                appResult.Incidents[0].Anchor == app1 &&
                appResult.Incidents[0].Confidence == "high" &&
                appResult.Incidents[0].Timeline.Count == 3 &&
                appResult.Incidents[0].Timeline.All(en => en.Relation == TimelineRelation.CrashEvidence) &&
                appResult.Incidents[0].Interpretation.Contains("demo.exe") &&
                appResult.Incidents[0].Limits.Any(l => l.Contains("do not by themselves show")),
                appResult.Incidents.Count == 0 ? "no incident" :
                    appResult.Incidents[0].Title + "/" + appResult.Incidents[0].Confidence + "/" + appResult.Incidents[0].Timeline.Count);

            DiagnosticEvent lone = NewTestEvent(7, "System", "Microsoft-Windows-WHEA-Logger", "Warning",
                t2, "A corrected hardware error has occurred.");
            IncidentBuildResult none = IncidentBuilder.Build(new List<DiagnosticEvent> { lone });
            Check("incident no anchor", none.Incidents.Count == 0 && none.OverallConfidence == "insufficient" &&
                none.NoAnchorStatement.Contains("No crash anchor") && none.UnassignedEventCount == 1 &&
                none.UnassignedStatement.Length > 0, none.NoAnchorStatement);
            IncidentBuildResult empty = IncidentBuilder.Build(new List<DiagnosticEvent>());
            Check("incident empty input", empty.Incidents.Count == 0 && empty.NoAnchorStatement.Contains("No diagnostic events") &&
                empty.OverallConfidence == "insufficient", empty.NoAnchorStatement);
        }

        static void TestReportUpgrade()
        {
            DateTime t0 = new DateTime(2026, 2, 3, 18, 0, 0);
            DiagnosticEvent whea1 = NewTestEvent(17, "System", "Microsoft-Windows-WHEA-Logger", "Error",
                t0.AddMinutes(-8), "A fatal hardware error has occurred.");
            whea1.RecordId = 501; whea1.ActivityId = "act-report"; whea1.Title = "Hardware error (WHEA)";
            DiagnosticEvent whea2 = NewTestEvent(17, "System", "Microsoft-Windows-WHEA-Logger", "Error",
                t0.AddMinutes(-9), "A fatal hardware error has occurred.");
            whea2.RecordId = 502; whea2.ActivityId = "act-report"; whea2.Title = "Hardware error (WHEA)";
            DiagnosticEvent primary = NewTestEvent(1001, "System", "Microsoft-Windows-WER-SystemErrorReporting", "Error",
                t0, "The computer has rebooted from a bugcheck. The bugcheck was: 0x00000124 (0x0000000000000000).");
            primary.BugCheck = 0x124;
            primary.DumpPath = "C:\\Windows\\Minidump\\020326-01.dmp";
            primary.RecordId = 503; primary.ActivityId = "act-report";
            primary.Category = Scanner.Category(primary); primary.Title = Scanner.Title(primary);
            DiagnosticEvent restart = NewTestEvent(41, "System", "Microsoft-Windows-Kernel-Power", "Critical",
                t0.AddMinutes(2), "The system has rebooted without cleanly shutting down first.");
            restart.RecordId = 504;
            List<DiagnosticEvent> events = new List<DiagnosticEvent> { whea1, whea2, primary, restart };
            Dictionary<string, string> info = new Dictionary<string, string>();
            info["Processor"] = "Test CPU";
            info["Memory"] = "16 GB\r\nDDR5";
            ScanCoverage cov = new ScanCoverage {
                Source = "Live Windows event logs", Mode = "Live scan", RequestedRange = "7 days",
                RequestedMinutes = 10080,
                StartedUtc = new DateTime(2026, 2, 3, 17, 0, 0, DateTimeKind.Utc),
                CompletedUtc = new DateTime(2026, 2, 3, 17, 0, 5, DateTimeKind.Utc),
                BroadScan = true, RawEventsExamined = 1234, DiagnosticEventsKept = events.Count
            };
            cov.Channels.Add(new ChannelCoverage {
                Channel = "System", Scope = "high-signal IDs", RawEvents = 900, Kept = 4,
                RoutineFiltered = 1, Status = "Read"
            });
            cov.CountFiltered("ntfs-healthy", "NTFS volume health check at Information level.");
            cov.CountFiltered("ntfs-healthy", "NTFS volume health check at Information level.");
            cov.CountFiltered("non-whea-id", "Event ID 17 from a non-WHEA provider.");
            cov.Truncated = true;
            cov.AddAccessIssue("Setup channel: access denied");
            cov.AddNote("Broad scan added optional channels.");
            Scanner.RecordDumpProbe(cov, 1, "1 crash dump in C:\\Windows\\Minidump");
            DiagnosticEvent routine = new DiagnosticEvent {
                Id = 98, IsRoutine = true, RoutineReasonCode = "ntfs-healthy",
                RoutineReason = "Routine NTFS health", Level = "Information"
            };
            ReportContext context = new ReportContext {
                Coverage = cov, FilteredEvents = new List<DiagnosticEvent> { routine },
                Source = "", AppVersion = "1.4.35", BroadScan = true
            };

            string text = ReportBuilder.Build(events, info, "last 7 days", false, "test note", context);
            Check("report header", text.Contains("App version    : 1.4.35") &&
                text.Contains("Data source    : Live Windows event logs") &&
                text.Contains("Routine filter : 3 routine/non-diagnostic event(s) filtered; results TRUNCATED") &&
                text.Contains("Scan notes     : test note") && text.Contains("UTC"), "header missing");
            int what = text.IndexOf("WHAT HAPPENED");
            int timelines = text.IndexOf("CRASH INCIDENT TIMELINES");
            int signatures = text.IndexOf("RECURRING SIGNATURES (PAYLOAD-AWARE)");
            int findings = text.IndexOf("FINDINGS");
            int specs = text.IndexOf("PC SPECIFICATIONS");
            int cover = text.IndexOf("COVERAGE & METHOD");
            int notes = text.LastIndexOf("NOTES");
            Check("report text section order", what > 0 && timelines > what && signatures > timelines &&
                findings > signatures && specs > findings && cover > specs && notes > cover,
                what + "/" + timelines + "/" + signatures + "/" + findings + "/" + specs + "/" + cover + "/" + notes);
            Check("report what happened", text.Contains(
                "Examined 1234 raw event-log record(s): 4 diagnostic event(s) kept (including 1 crash-dump event(s)), " +
                "3 routine/non-diagnostic event(s) filtered; results were TRUNCATED by a per-query/import cap; " +
                "1 access/query issue(s) reported.") &&
                text.Contains("Reconstructed 1 crash/restart incident(s); overall incident confidence: High") &&
                text.Contains("Blue screen 0x00000124"), "what happened missing");
            Check("report timeline text", text.Contains("Confidence: High") &&
                text.Contains("Confidence basis:") && text.Contains("Stop code   : 0x00000124") &&
                text.Contains("Dump file   : C:\\Windows\\Minidump\\020326-01.dmp") &&
                text.Contains("[precursor]") && text.Contains("[crash evidence]") &&
                text.Contains("Limits / missing evidence:") && text.Contains("Recommended next steps:"),
                "timeline text missing");
            Check("report recurring text", text.Contains("x2 [Error]") &&
                text.Contains("Microsoft-Windows-WHEA-Logger #17") &&
                text.Contains("Payload: (no non-volatile payload fields)"), "recurring signature text missing");
            Check("report findings/specs text", text.Contains("Likely cause:") &&
                text.Contains("Recommended fixes:") && text.Contains("Processor: Test CPU") &&
                text.Contains("Memory:\r\n  16 GB\r\n  DDR5"), "findings/specs missing");
            Check("report coverage text", text.Contains("Raw event-log records examined: 1234") &&
                text.Contains("Diagnostic events kept: 4 (plus 1 crash-dump event(s) from the dump-folder probe; total 5)") &&
                text.Contains("Routine/non-diagnostic events filtered: 3") &&
                text.Contains("Truncated: YES") && text.Contains("Broad scan: yes") &&
                text.Contains("ntfs-healthy x2") && text.Contains("non-whea-id x1") &&
                text.Contains("Setup channel: access denied") && text.Contains("Crash dump folders") &&
                text.Contains("Broad scan added optional channels."), "coverage text missing");

            string json = ReportBuilder.BuildJson(events, info, "last 7 days", false, "test note", context);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            Dictionary<string, object> root = serializer.DeserializeObject(json) as Dictionary<string, object>;
            Check("report json parses", root != null, "invalid json");
            if (root != null)
            {
                Check("report json legacy keys", root.ContainsKey("generated") && root.ContainsKey("computer") &&
                    root.ContainsKey("scanWindow") && root.ContainsKey("administrator") &&
                    root.ContainsKey("scanNote") && root.ContainsKey("counts") &&
                    root.ContainsKey("specifications") && root.ContainsKey("findings") &&
                    JsonInt(root, "schemaVersion") == 2 && JsonText(root, "appVersion") == "1.4.35" &&
                    JsonText(root, "scanWindow") == "last 7 days" && JsonText(root, "scanNote") == "test note" &&
                    JsonText(root, "utcOffset").StartsWith("UTC", StringComparison.Ordinal) &&
                    JsonText(root, "generatedUtc").EndsWith("UTC", StringComparison.Ordinal),
                    "root keys missing");
                Dictionary<string, object> summaryObj = JsonObject(JsonField(root, "summary"));
                Check("report json summary", JsonInt(summaryObj, "diagnosticEvents") == 4 &&
                    JsonInt(summaryObj, "incidents") == 1 && JsonText(summaryObj, "overallConfidence") == "high" &&
                    JsonInt(summaryObj, "routineEventsFiltered") == 3 && JsonBool(summaryObj, "truncated") &&
                    JsonText(summaryObj, "whatHappened").Contains("Reconstructed 1 crash/restart incident(s)"),
                    JsonText(summaryObj, "whatHappened"));
                Dictionary<string, object> specsObj = JsonObject(JsonField(root, "specifications"));
                Check("report json specifications", JsonText(specsObj, "Processor") == "Test CPU" &&
                    JsonText(specsObj, "Memory") == "16 GB\r\nDDR5", JsonText(specsObj, "Processor"));
                object[] findingsArr = JsonArray(JsonField(root, "findings"));
                Dictionary<string, object> firstFinding = findingsArr.Length > 0 ? JsonObject(findingsArr[0]) : null;
                Check("report json findings preserved", findingsArr.Length == 3 &&
                    firstFinding != null && firstFinding.ContainsKey("eventId") &&
                    firstFinding.ContainsKey("title") && firstFinding.ContainsKey("likelyCause") &&
                    firstFinding.ContainsKey("recommendedFixes") && firstFinding.ContainsKey("occurrences") &&
                    JsonText(firstFinding, "severity").Length > 0,
                    findingsArr.Length.ToString(CultureInfo.InvariantCulture));
                object[] incidentArr = JsonArray(JsonField(root, "incidents"));
                Dictionary<string, object> incident = incidentArr.Length > 0 ? JsonObject(incidentArr[0]) : null;
                Dictionary<string, object> confidence = JsonObject(JsonField(incident, "confidence"));
                object[] timeline = JsonArray(JsonField(incident, "timeline"));
                Dictionary<string, object> anchorObj = JsonObject(JsonField(incident, "anchor"));
                Check("report json incident", incidentArr.Length == 1 && incident != null &&
                    JsonText(incident, "kind") == "blue-screen" && JsonText(incident, "stopCode") == "0x00000124" &&
                    JsonText(incident, "dumpFile") == primary.DumpPath &&
                    JsonText(incident, "anchorTimeUtc").EndsWith("UTC", StringComparison.Ordinal) &&
                    JsonText(incident, "recommendedFixes").Length > 0,
                    incidentArr.Length.ToString(CultureInfo.InvariantCulture));
                Check("report json incident confidence", confidence != null &&
                    JsonText(confidence, "level") == "high" && JsonText(confidence, "label") == "High" &&
                    JsonArray(JsonField(confidence, "reasons")).Length >= 2, JsonText(confidence, "level"));
                bool eventsComplete = true;
                bool hasPrecursor = false, hasCrash = false;
                for (int i = 0; i < timeline.Length; i++)
                {
                    Dictionary<string, object> entry = JsonObject(timeline[i]);
                    if (entry == null) { eventsComplete = false; continue; }
                    string relation = JsonText(entry, "relation");
                    if (relation == "precursor") hasPrecursor = true;
                    if (relation == "crash evidence") hasCrash = true;
                    Dictionary<string, object> ev = JsonObject(JsonField(entry, "event"));
                    if (ev == null || JsonInt(ev, "recordId") <= 0 || JsonText(ev, "timeUtc").Length == 0) eventsComplete = false;
                }
                Check("report json incident timeline", timeline.Length == 4 && hasPrecursor && hasCrash && eventsComplete &&
                    anchorObj != null && JsonInt(anchorObj, "recordId") == 503 &&
                    JsonText(anchorObj, "provider") == "Microsoft-Windows-WER-SystemErrorReporting" &&
                    JsonArray(JsonField(incident, "evidence")).Length > 0 &&
                    JsonArray(JsonField(incident, "limits")).Length > 0 &&
                    JsonArray(JsonField(incident, "recurringPrecursors")).Length == 1,
                    timeline.Length + "/" + hasPrecursor + "/" + hasCrash);
                object[] signatureArr = JsonArray(JsonField(root, "signatures"));
                Dictionary<string, object> sig = signatureArr.Length > 0 ? JsonObject(signatureArr[0]) : null;
                Check("report json signatures", signatureArr.Length == 1 && sig != null &&
                    JsonInt(sig, "occurrences") == 2 && JsonInt(sig, "latestRecordId") == 501 &&
                    JsonText(sig, "provider") == "Microsoft-Windows-WHEA-Logger" &&
                    JsonText(sig, "payloadSummary") == "" && JsonText(sig, "firstSeenUtc").Contains("UTC") &&
                    JsonText(sig, "latestMessage").Contains("A fatal hardware error"),
                    signatureArr.Length.ToString(CultureInfo.InvariantCulture));
                Dictionary<string, object> coverageObj = JsonObject(JsonField(root, "coverage"));
                object[] channels = JsonArray(JsonField(coverageObj, "channels"));
                object[] filterReasons = JsonArray(JsonField(coverageObj, "filterReasons"));
                Dictionary<string, object> firstReason = filterReasons.Length > 0 ? JsonObject(filterReasons[0]) : null;
                Check("report json coverage", JsonBool(coverageObj, "recorded") &&
                    JsonText(coverageObj, "source") == "Live Windows event logs" &&
                    JsonInt(coverageObj, "rawEventsExamined") == 1234 && JsonInt(coverageObj, "diagnosticEventsKept") == 4 &&
                    JsonInt(coverageObj, "dumpEventsAdded") == 1 && JsonInt(coverageObj, "routineEventsFiltered") == 3 &&
                    JsonBool(coverageObj, "truncated") && JsonBool(coverageObj, "broadScan") &&
                    channels.Length == 2 && filterReasons.Length == 2 &&
                    firstReason != null && JsonText(firstReason, "code") == "ntfs-healthy" && JsonInt(firstReason, "count") == 2 &&
                    JsonArray(JsonField(coverageObj, "accessIssues")).Length == 1 &&
                    JsonArray(JsonField(coverageObj, "notes")).Length == 2,
                    JsonText(coverageObj, "source") + "/" + channels.Length + "/" + filterReasons.Length);
            }

            string legacyJson = ReportBuilder.BuildJson(events, info, "last 7 days", false, "");
            Dictionary<string, object> legacyRoot = serializer.DeserializeObject(legacyJson) as Dictionary<string, object>;
            Dictionary<string, object> legacyCoverage = JsonObject(JsonField(legacyRoot, "coverage"));
            Check("report legacy json context", legacyRoot != null && JsonInt(legacyRoot, "schemaVersion") == 2 &&
                !JsonBool(legacyCoverage, "recorded") && JsonArray(JsonField(legacyRoot, "findings")).Length == 3 &&
                JsonArray(JsonField(legacyRoot, "incidents")).Length == 1,
                legacyJson.Length.ToString(CultureInfo.InvariantCulture));
            string legacyText = ReportBuilder.Build(events, info, "last 7 days", false, "");
            Check("report legacy text context", legacyText.Contains("PC SPECIFICATIONS") &&
                legacyText.Contains("Likely cause:") && legacyText.Contains("Coverage accounting was not recorded") &&
                legacyText.Contains("App version    : not recorded"), "legacy text missing");
        }

        static void TestEventSearch()
        {
            DiagnosticEvent item = NewTestEvent(4101, "System", "Display", "Warning",
                new DateTime(2026, 1, 1, 10, 0, 0),
                "Display driver nvlddmkm stopped responding and has successfully recovered.");
            item.Title = "Display driver reset";
            item.Details = "Driver Name: \\Driver\\WUDFRd\r\nFailure Name: \\Driver\\nvlddmkm";
            item.StructuredFields.Add(new StructuredField("ErrorSource", "4"));
            item.Data.Add("4");
            item.DumpPath = "C:\\Windows\\LiveKernelReports\\WD\\WD-20260101.dmp";
            item.RecordId = 9876;
            item.Computer = "WORKSHOP-PC";
            Check("search words whole words", EventSearch.Matches(item, "display nvlddmkm", EventSearchMode.Words) &&
                EventSearch.Matches(item, "nvlddmkm display", EventSearchMode.Words) &&
                !EventSearch.Matches(item, "kern nvlddmkm", EventSearchMode.Words) &&
                !EventSearch.Matches(item, "nvld", EventSearchMode.Words) &&
                !EventSearch.Matches(item, "display kern", EventSearchMode.Words), "whole-word failed");
            Check("search substring mode", EventSearch.Matches(item, "nvldd", EventSearchMode.Substring) &&
                EventSearch.Matches(item, "driver nvld", EventSearchMode.Substring) &&
                !EventSearch.Matches(item, "display nvld", EventSearchMode.Substring) &&
                !EventSearch.Matches(item, "display unknownword", EventSearchMode.Substring) &&
                EventSearch.Matches(item, "erv", true), "substring failed");
            Check("search modes differ on phrase", EventSearch.Matches(item, "driver nvld", EventSearchMode.Substring) &&
                !EventSearch.Matches(item, "driver nvld", EventSearchMode.Words), "mode difference failed");
            Check("search fields", EventSearch.Matches(item, "WUDFRd", EventSearchMode.Words) &&
                EventSearch.Matches(item, "WORKSHOP-PC", EventSearchMode.Substring) &&
                EventSearch.Matches(item, "9876", EventSearchMode.Words) &&
                EventSearch.Matches(item, "ErrorSource 4", EventSearchMode.Words) &&
                EventSearch.Matches(item, "LiveKernelReports", EventSearchMode.Substring) &&
                EventSearch.Matches(item, "Display driver reset", EventSearchMode.Substring), "field search failed");
            DiagnosticEvent routine = new DiagnosticEvent {
                Id = 98, Log = "System", Provider = "Microsoft-Windows-Ntfs", Level = "Information",
                Category = "Storage", Title = "NTFS volume health check",
                Message = "Volume C: is healthy.", IsRoutine = true,
                RoutineReasonCode = "ntfs-healthy", RoutineReason = "NTFS volume health check at Information level."
            };
            Check("search routine reason", EventSearch.Matches(routine, "ntfs-healthy", EventSearchMode.Words) &&
                EventSearch.Matches(routine, "health check", EventSearchMode.Words), "routine reason search failed");
            Check("search empty and null", EventSearch.Matches(item, "   ", EventSearchMode.Words) &&
                EventSearch.Matches(item, "", EventSearchMode.Substring) &&
                !EventSearch.Matches(null, "x", false), "empty/null search");
        }

        static void TestDiagnosisUpgrade()
        {
            DateTime local = new DateTime(2026, 2, 3, 18, 0, 0);
            DateTime utc = DateTime.SpecifyKind(local.ToUniversalTime(), DateTimeKind.Utc);
            DiagnosticEvent primary = NewTestEvent(1001, "System", "Microsoft-Windows-WER-SystemErrorReporting", "Error",
                local, "The computer has rebooted from a bugcheck.");
            primary.BugCheck = 0x124;
            primary.Category = Scanner.Category(primary); primary.Title = Scanner.Title(primary);
            primary.RecordId = 77; primary.TimeUtc = utc; primary.Source = "Live Windows event log";
            primary.ProcessId = 4; primary.ThreadId = 8; primary.UserSid = "S-1-5-18";
            primary.ActivityId = "{activity-77}"; primary.Keywords = "0x80000000000000";
            primary.Task = "100"; primary.Opcode = "0"; primary.Version = "0"; primary.Computer = "TESTPC";
            primary.RawXml = "<Event xmlns=\"test\"><System>raw</System></Event>";
            primary.RawXmlTruncated = true;
            primary.StructuredFields.Add(new StructuredField("Param1", "0x0"));
            primary.Details = "Bugcheck Code: 0x00000124";
            primary.DumpPath = "C:\\Windows\\Minidump\\020326-01.dmp";
            string details = DiagnosisText.FormatEventDetails(primary);
            Check("diagnosis enriched time/source", details.Contains("Source: Live Windows event log") &&
                details.Contains(local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " local") &&
                details.Contains(utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC"), details);
            Check("diagnosis enriched system fields", details.Contains("Record ID 77") &&
                details.Contains("Computer TESTPC") && details.Contains("Process 4") &&
                details.Contains("Thread 8") && details.Contains("User S-1-5-18") &&
                details.Contains("Activity {activity-77}") && details.Contains("Keywords 0x80000000000000") &&
                details.Contains("Task 100") && details.Contains("Opcode 0") && details.Contains("Version 0") &&
                details.Contains("(Error)"), details);
            Check("diagnosis enriched details/raw xml", details.Contains("Bugcheck Code: 0x00000124") &&
                details.Contains("RAW EVENT XML (bounded - truncated)") &&
                details.Contains("<System>raw</System>"), details);

            DiagnosticEvent restart = NewTestEvent(41, "System", "Microsoft-Windows-Kernel-Power", "Critical",
                local.AddMinutes(1), "The system has rebooted without cleanly shutting down first.");
            restart.RecordId = 78;
            List<DiagnosticEvent> list = new List<DiagnosticEvent> { primary, restart };
            IncidentBuildResult built = IncidentBuilder.Build(list);
            Incident incident = built.Incidents.Count > 0 ? built.Incidents[0] : null;
            EventGroup group = new EventGroup();
            group.Events.Add(primary);
            group.Events.Add(restart);
            string coverageSummary = "Coverage: 123 raw event-log record(s) examined; test summary line.";
            string rich = DiagnosisText.BuildClipboard(group, primary, incident, coverageSummary);
            Check("clipboard enriched sections", rich.Contains("Selected occurrence:") &&
                rich.Contains("record 77") && rich.Contains("Occurrences (2):") &&
                rich.Contains("< selected") && rich.Contains("INCIDENT TIMELINE") &&
                incident != null && rich.Contains(incident.Title) &&
                rich.Contains("COVERAGE & ROUTINE FILTER") && rich.Contains(coverageSummary) &&
                rich.Contains("LIKELY CAUSE") && rich.Contains("RECOMMENDED FIXES") &&
                rich.Contains("DUMP FILE") && rich.Contains(primary.DumpPath) &&
                rich.Contains("WINDOWS EVENT DETAILS") && rich.Contains("STRUCTURED EVENT FIELDS") &&
                rich.Contains("RAW EVENT XML (bounded - truncated)"), rich);
            string richNoIncident = DiagnosisText.BuildClipboard(group, null, null, "");
            Check("clipboard no incident fallback", richNoIncident.Contains("Selected occurrence:") &&
                richNoIncident.Contains("This event is not part of a reconstructed crash/restart incident timeline.") &&
                !richNoIncident.Contains("COVERAGE & ROUTINE FILTER"), richNoIncident);
            string legacy = DiagnosisText.BuildClipboard(group);
            Check("clipboard legacy format preserved", legacy.StartsWith("Event: ") &&
                legacy.Contains("Source: ") && legacy.Contains("Occurrences:") &&
                legacy.Contains("LIKELY CAUSE") && legacy.Contains("RECOMMENDED FIXES") &&
                legacy.Contains("DUMP FILE") && legacy.Contains("WINDOWS EVENT DETAILS") &&
                legacy.Contains("STRUCTURED EVENT FIELDS") && legacy.Contains(primary.Message), legacy);
        }

        static string Esc(string value)
        {
            if (value == null) return "";
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")
                .Replace("\"", "&quot;");
        }

        static string D(string name, string value)
        {
            return "<Data Name=\"" + Esc(name) + "\">" + Esc(value) + "</Data>";
        }

        static string P(string value)
        {
            return "<Data>" + Esc(value) + "</Data>";
        }

        static string EventXml(string provider, int id, string channel, string data)
        {
            return "<Event xmlns=\"http://schemas.microsoft.com/win/2004/08/events/event\">" +
                "<System><Provider Name=\"" + Esc(provider) + "\"/>" +
                "<EventID>" + id.ToString(CultureInfo.InvariantCulture) + "</EventID>" +
                "<Version>1</Version><Task>2</Task><Opcode>0</Opcode>" +
                "<Keywords>0x8000000000000000</Keywords>" +
                "<TimeCreated SystemTime=\"2026-12-16T09:04:31.0000000Z\"/>" +
                "<EventRecordID>123</EventRecordID>" +
                "<Execution ProcessID=\"4\" ThreadID=\"8\"/>" +
                "<Channel>" + Esc(channel) + "</Channel>" +
                "<Computer>TESTPC</Computer>" +
                "<Security UserID=\"S-1-5-18\"/>" +
                "</System><EventData>" + data + "</EventData></Event>";
        }

        static void Put(byte[] target, int offset, byte[] value)
        {
            Array.Copy(value, 0, target, offset, value.Length);
        }

        static string Format(uint value)
        {
            return "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
        }

        static void Check(string name, bool condition, string detail)
        {
            if (condition)
            {
                Console.WriteLine("PASS  " + name);
            }
            else
            {
                failures++;
                Console.WriteLine("FAIL  " + name + "  -> " + detail);
            }
        }
    }
}
