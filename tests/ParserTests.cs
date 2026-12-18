using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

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
