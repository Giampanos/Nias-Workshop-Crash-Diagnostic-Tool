using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Threading;

namespace NiasDiagnostic
{
    // Downloads and applies a newer release. Network access only happens when
    // the user accepts an update (or clicks Check for updates on the About page).
    public static class UpdateInstaller
    {
        public static string DownloadFolder
        {
            get { return Path.Combine(Path.GetTempPath(), "NiasWorkshopUpdate"); }
        }

        public static string BuildDownloadPath(string version)
        {
            string safeVersion = UpdateChecker.NormalizeVersion(version);
            if (safeVersion.Length == 0) safeVersion = "latest";
            foreach (char invalid in Path.GetInvalidFileNameChars())
                safeVersion = safeVersion.Replace(invalid, '_');
            return Path.Combine(DownloadFolder, "NiasWorkshopDiagnosticTool-" + safeVersion + ".exe");
        }

        public static string Download(string url, string destinationPath, Action<int> progress)
        {
            string partPath = destinationPath + ".part";
            try
            {
                string folder = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                if (File.Exists(partPath)) File.Delete(partPath);
                if (File.Exists(destinationPath)) File.Delete(destinationPath);

                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                catch { }

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.UserAgent = "NiasWorkshopDiagnosticTool/" +
                    UpdateChecker.NormalizeVersion(CurrentVersion());
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;

                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (Stream input = response.GetResponseStream())
                using (FileStream output = new FileStream(partPath, FileMode.Create, FileAccess.Write,
                    FileShare.None))
                {
                    long total = response.ContentLength;
                    long received = 0;
                    byte[] buffer = new byte[81920];
                    int lastPercent = -1;
                    int read;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        received += read;
                        if (progress != null)
                        {
                            int percent = total > 0
                                ? (int)Math.Min(100, received * 100 / total)
                                : 0;
                            if (percent != lastPercent)
                            {
                                lastPercent = percent;
                                progress(percent);
                            }
                        }
                    }
                }

                if (File.Exists(destinationPath)) File.Delete(destinationPath);
                File.Move(partPath, destinationPath);
                if (progress != null) progress(100);
                return destinationPath;
            }
            catch
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); }
                catch { }
                throw;
            }
        }

        public static string Validate(string path, string expectedVersion)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return "The downloaded update file is missing.";
            FileInfo info = new FileInfo(path);
            if (info.Length < 100000)
                return "The downloaded update file looks incomplete.";

            string fileVersion = "";
            try { fileVersion = FileVersionInfo.GetVersionInfo(path).FileVersion ?? ""; }
            catch { }
            if (fileVersion.Length == 0)
                return "The downloaded update file has no version information.";
            if (UpdateChecker.CompareVersions(fileVersion, expectedVersion) < 0)
                return "The downloaded update is older than the announced release.";

            string subject = SigningSubject(path);
            if (string.IsNullOrEmpty(subject))
                return "The downloaded update is not digitally signed.";
            if (!IsTrustedPublisher(subject))
                return "The downloaded update is signed by an unexpected publisher.";
            return null;
        }

        public static bool IsTrustedPublisher(string subject)
        {
            if (string.IsNullOrEmpty(subject)) return false;
            // Release builds currently use the project's self-signed development
            // certificate. Update this when SignPath Foundation signing is enabled.
            return subject.IndexOf("CN=Nias Workshop", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string SigningSubject(string path)
        {
            try
            {
                X509Certificate certificate = X509Certificate.CreateFromSignedFile(path);
                return certificate == null ? null : certificate.Subject;
            }
            catch
            {
                return null;
            }
        }

        public static void ApplyUpdateAndRestart(string downloadedPath, string targetPath)
        {
            ProcessStartInfo info = new ProcessStartInfo {
                FileName = downloadedPath,
                Arguments = "--apply-update \"" + targetPath + "\" " +
                    Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture),
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(downloadedPath)
            };
            Process.Start(info);
        }

        public static bool ApplyUpdate(string targetPath, int waitingProcessId)
        {
            if (string.IsNullOrEmpty(targetPath))
                return false;
            try
            {
                if (waitingProcessId > 0)
                {
                    try
                    {
                        using (Process running = Process.GetProcessById(waitingProcessId))
                        {
                            if (!running.WaitForExit(60000)) return false;
                        }
                    }
                    catch (ArgumentException)
                    {
                        // The old process already exited.
                    }
                }

                string self = Assembly.GetExecutingAssembly().Location;
                if (string.IsNullOrEmpty(self)) return false;
                bool copied = false;
                for (int attempt = 0; attempt < 30 && !copied; attempt++)
                {
                    try
                    {
                        File.Copy(self, targetPath, true);
                        copied = true;
                    }
                    catch (IOException)
                    {
                        Thread.Sleep(500);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        Thread.Sleep(500);
                    }
                }
                if (!copied) return false;

                ProcessStartInfo info = new ProcessStartInfo {
                    FileName = targetPath,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(targetPath)
                };
                Process.Start(info);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string CurrentVersion()
        {
            Version version = typeof(UpdateInstaller).Assembly.GetName().Version;
            return version == null ? "0.0.0" : version.ToString(3);
        }

        public static void CleanupOldDownloads()
        {
            try
            {
                if (!Directory.Exists(DownloadFolder)) return;
                string current = Assembly.GetExecutingAssembly().Location ?? "";
                foreach (string file in Directory.GetFiles(DownloadFolder, "*.exe"))
                {
                    if (string.Equals(file, current, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddDays(-1))
                            File.Delete(file);
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
