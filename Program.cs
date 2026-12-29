using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Nias Workshop Diagnostic Tool")]
[assembly: AssemblyDescription("Windows crash and restart diagnostics")]
[assembly: AssemblyCompany("Nias Workshop")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Nias Workshop")]
[assembly: AssemblyProduct("Nias Workshop Diagnostic Tool")]
[assembly: AssemblyVersion("1.4.35.0")]
[assembly: AssemblyFileVersion("1.4.35.0")]
[assembly: AssemblyInformationalVersion("1.4.35")]

namespace NiasDiagnostic
{
    internal static class Program
    {
        const int AttachParentProcess = -1;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AttachConsole(int processId);

        [STAThread]
        private static int Main(string[] args)
        {
            bool reportMode = false;
            bool json = false;
            bool broad = false;
            bool help = false;
            bool applyUpdate = false;
            bool skipUpdateCheck = false;
            int days = 30;
            int applyPid = 0;
            string applyTarget = null;
            string reportPath = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string argument = args[i] ?? "";
                    if (argument.Equals("--report", StringComparison.OrdinalIgnoreCase) ||
                        argument.Equals("/report", StringComparison.OrdinalIgnoreCase))
                    {
                        reportMode = true;
                        if (i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal))
                        {
                            reportPath = args[i + 1];
                            i++;
                        }
                    }
                    else if (argument.Equals("--days", StringComparison.OrdinalIgnoreCase) ||
                        argument.Equals("/days", StringComparison.OrdinalIgnoreCase))
                    {
                        if (i + 1 < args.Length)
                        {
                            int parsed;
                            if (int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture,
                                out parsed) && parsed > 0)
                                days = parsed;
                            i++;
                        }
                    }
                    else if (argument.Equals("--json", StringComparison.OrdinalIgnoreCase) ||
                        argument.Equals("/json", StringComparison.OrdinalIgnoreCase))
                    {
                        json = true;
                        reportMode = true;
                    }
                    else if (argument.Equals("--apply-update", StringComparison.OrdinalIgnoreCase))
                    {
                        applyUpdate = true;
                        if (i + 2 < args.Length)
                        {
                            applyTarget = args[i + 1];
                            int.TryParse(args[i + 2], NumberStyles.Integer,
                                CultureInfo.InvariantCulture, out applyPid);
                            i += 2;
                        }
                    }
                    else if (argument.Equals("--broad", StringComparison.OrdinalIgnoreCase) ||
                        argument.Equals("/broad", StringComparison.OrdinalIgnoreCase))
                    {
                        broad = true;
                    }
                    else if (argument.Equals("--no-update-check", StringComparison.OrdinalIgnoreCase))
                    {
                        skipUpdateCheck = true;
                    }
                    else if (argument.Equals("--help", StringComparison.OrdinalIgnoreCase) ||
                        argument.Equals("/?", StringComparison.OrdinalIgnoreCase) ||
                        argument.Equals("-h", StringComparison.OrdinalIgnoreCase))
                    {
                        help = true;
                    }
                }
            }

            if (applyUpdate)
            {
                bool applied = UpdateInstaller.ApplyUpdate(applyTarget, applyPid);
                if (!applied)
                {
                    MessageBox.Show("The update could not be installed automatically.\r\n\r\n" +
                        "Download the latest version from the GitHub releases page and replace " +
                        "this file manually.",
                        "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return 1;
                }
                return 0;
            }

            if (reportMode || help)
            {
                if (days < 1) days = 1;
                if (days > 3650) days = 3650;
                TryAttachConsole();
                if (help)
                {
                    PrintHelp();
                    return 0;
                }
                return RunReport(reportPath, days, json, broad);
            }

            InstallExceptionLogging();
            EnsurePublisherTrust();
            UpdateInstaller.CleanupOldDownloads();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(skipUpdateCheck));
            return 0;
        }

        static void EnsurePublisherTrust()
        {
            try
            {
                byte[] certificateBytes;
                using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream(
                    "NiasDiagnostic.signing.cer"))
                {
                    if (stream == null) return;
                    certificateBytes = new byte[stream.Length];
                    int offset = 0;
                    while (offset < certificateBytes.Length)
                    {
                        int read = stream.Read(certificateBytes, offset, certificateBytes.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }
                }

                using (X509Certificate2 certificate = new X509Certificate2(certificateBytes))
                {
                    bool rootMissing = !StoreHasCertificate("Root", certificate.Thumbprint);
                    bool publisherMissing = !StoreHasCertificate("TrustedPublisher", certificate.Thumbprint);
                    if (!rootMissing && !publisherMissing) return;

                    string path = Path.Combine(Path.GetTempPath(),
                        "NiasWorkshop-CodeSigning-" + certificate.Thumbprint + ".cer");
                    try
                    {
                        File.WriteAllBytes(path, certificateBytes);
                        if (rootMissing) InstallCertificate("Root", path);
                        if (publisherMissing) InstallCertificate("TrustedPublisher", path);
                    }
                    finally
                    {
                        try { if (File.Exists(path)) File.Delete(path); }
                        catch { }
                    }
                }
            }
            catch
            {
                // Best effort: trust-store setup must never prevent the app from starting.
            }
        }

        static bool StoreHasCertificate(string storeName, string thumbprint)
        {
            try
            {
                using (X509Store store = new X509Store(storeName, StoreLocation.CurrentUser))
                {
                    store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                    foreach (X509Certificate2 item in store.Certificates)
                    {
                        if (string.Equals(item.Thumbprint, thumbprint,
                            StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
            }
            catch { }
            return false;
        }

        static void InstallCertificate(string storeName, string certificatePath)
        {
            ProcessStartInfo info = new ProcessStartInfo {
                FileName = "certutil.exe",
                Arguments = "-user -f -addstore " + storeName + " \"" + certificatePath + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using (Process process = Process.Start(info))
            {
                if (process == null) return;
                if (process.WaitForExit(10000)) return;
                try { process.Kill(); }
                catch { }
            }
        }

        static int RunReport(string path, int days, bool json, bool broad)
        {
            try
            {
                string extension = json ? ".json" : ".txt";
                if (string.IsNullOrEmpty(path))
                {
                    string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (string.IsNullOrEmpty(documents)) documents = Directory.GetCurrentDirectory();
                    path = Path.Combine(documents, "Nias Workshop Diagnostic Tool",
                        "Nias-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + extension);
                }
                else if (Directory.Exists(path))
                {
                    path = Path.Combine(path,
                        "Nias-report-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + extension);
                }

                string fullPath = Path.GetFullPath(path);
                string directory = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                Console.WriteLine("Nias Workshop Diagnostic Tool: " + (broad ? "broad scanning" : "scanning") +
                    " the last " + days.ToString(CultureInfo.InvariantCulture) + " days...");
                string scanNote;
                EventScanResult scanResult = Scanner.ReadEventsDetailed(days * 1440, broad, null, out scanNote);
                scanResult.Coverage.RequestedRange = "last " + days.ToString(CultureInfo.InvariantCulture) + " days";
                string dumpNote = "";
                try
                {
                    List<DiagnosticEvent> dumps = DumpProbe.CollectEvents(scanResult.Events, out dumpNote);
                    Scanner.RecordDumpProbe(scanResult.Coverage, dumps.Count, dumpNote);
                    scanResult.Events.AddRange(dumps);
                }
                catch
                {
                    // Dump findings are optional; the report still covers the event logs.
                }
                if (!string.IsNullOrEmpty(dumpNote))
                    scanNote = string.IsNullOrEmpty(scanNote) ? dumpNote : scanNote + " " + dumpNote;
                scanResult.Note = scanNote;
                List<DiagnosticEvent> events = scanResult.Events.OrderByDescending(e => EventFacts.LocalTime(e)).ToList();

                Dictionary<string, string> specifications = SystemInfoProbe.ReadAll();
                bool elevated = AdminHelper.IsElevated();
                string rangeName = "last " + days.ToString(CultureInfo.InvariantCulture) + " days";
                ReportContext context = new ReportContext {
                    Coverage = scanResult.Coverage,
                    FilteredEvents = scanResult.Filtered,
                    Source = scanResult.Coverage.Source,
                    AppVersion = typeof(Program).Assembly.GetName().Version.ToString(3),
                    BroadScan = broad
                };
                string content = json
                    ? ReportBuilder.BuildJson(events, specifications, rangeName, elevated, scanNote, context)
                    : ReportBuilder.Build(events, specifications, rangeName, elevated, scanNote, context);

                File.WriteAllText(fullPath, content, new UTF8Encoding(true));
                Console.WriteLine();
                Console.WriteLine("Report written to: " + fullPath);
                Console.WriteLine("Findings: " + Scanner.Group(events).Count +
                    " group(s) from " + events.Count + " event(s)" + (json ? " (JSON)" : ""));
                IncidentBuildResult incidents = IncidentBuilder.Build(events);
                Console.WriteLine("Incidents: " + incidents.Incidents.Count + " reconstructed" +
                    " (overall confidence " + IncidentBuilder.ConfidenceDisplay(incidents.OverallConfidence) + ")");
                Console.WriteLine("Coverage: " + scanResult.Coverage.RawEventsExamined + " raw event-log record(s), " +
                    scanResult.Coverage.DiagnosticEventsKept + " diagnostic event(s) kept, " +
                    scanResult.Coverage.RoutineEventsFiltered + " routine/non-diagnostic event(s) filtered" +
                    (scanResult.Coverage.Truncated ? " (TRUNCATED)" : ""));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Nias Workshop Diagnostic Tool report failed: " + ex.Message);
                LogException(ex);
                return 1;
            }
        }

        static void PrintHelp()
        {
            Console.WriteLine("Nias Workshop Diagnostic Tool - Windows crash and restart diagnostics");
            Console.WriteLine();
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\"                     Start the graphical app");
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\" --report [path]     Scan and write a text report");
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\" --days 90 --report  Scan a wider time window");
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\" --broad --report     Broad scan (levels + optional channels)");
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\" --json [--report path]  Write a JSON report");
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\" --no-update-check   Start without checking GitHub");
            Console.WriteLine("  \"Nias Workshop Diagnostic Tool.exe\" --help              Show this help");
            Console.WriteLine();
            Console.WriteLine("If path is a folder (or omitted), the report goes to that folder (or");
            Console.WriteLine("Documents\\Nias Workshop Diagnostic Tool) with a timestamped name.");
        }

        static void TryAttachConsole()
        {
            try
            {
                AttachConsole(AttachParentProcess);
                StreamWriter writer = new StreamWriter(Console.OpenStandardOutput());
                writer.AutoFlush = true;
                Console.SetOut(writer);
                StreamWriter error = new StreamWriter(Console.OpenStandardError());
                error.AutoFlush = true;
                Console.SetError(error);
            }
            catch { }
        }

        static void InstallExceptionLogging()
        {
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                LogException(e.Exception);
                MessageBox.Show("Nias Workshop Diagnostic Tool hit an unexpected error.\r\n\r\n" +
                    e.Exception.Message + "\r\n\r\nA log was written to:\r\n" + LogPath(),
                    "Nias Workshop Diagnostic Tool", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                LogException(e.ExceptionObject as Exception);
            };
            TaskScheduler.UnobservedTaskException += delegate(object sender, UnobservedTaskExceptionEventArgs e)
            {
                LogException(e.Exception);
                e.SetObserved();
            };
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        }

        static void LogException(Exception exception)
        {
            try
            {
                string path = LogPath();
                string folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " +
                    (exception == null ? "Unknown error" : exception.ToString()) + Environment.NewLine +
                    new string('-', 74) + Environment.NewLine);
            }
            catch { }
        }

        static string LogPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Nias Workshop Diagnostic Tool", "error.log");
        }
    }
}
