using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace NiasDiagnostic
{
    // Manual GitHub release check. Network access happens only when Check is called.
    public sealed class UpdateCheckResult
    {
        public string CurrentVersion = "";
        public string LatestVersion = "";
        public bool UpdateAvailable;
        public string DownloadUrl = "";
        public string Error = "";
    }

    public static class UpdateChecker
    {
        public static UpdateCheckResult Check(string currentVersion)
        {
            UpdateCheckResult result = new UpdateCheckResult {
                CurrentVersion = NormalizeVersion(currentVersion),
                DownloadUrl = AboutInfo.LatestDownloadUrl
            };
            try
            {
                // GitHub requires TLS 1.2; the numeric value keeps this compatible
                // with the in-box C# 5 compiler on older .NET Framework versions.
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                catch { }

                HttpWebRequest request = (HttpWebRequest)WebRequest.Create(AboutInfo.LatestReleaseApiUrl);
                request.Method = "GET";
                request.UserAgent = "NiasWorkshopDiagnosticTool/" + result.CurrentVersion;
                request.Accept = "application/vnd.github+json";
                request.Timeout = 10000;
                request.ReadWriteTimeout = 10000;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    result.LatestVersion = ParseLatestTag(reader.ReadToEnd());
                }
                result.UpdateAvailable = CompareVersions(result.LatestVersion, result.CurrentVersion) > 0;
                return result;
            }
            catch (WebException ex)
            {
                HttpWebResponse response = ex.Response as HttpWebResponse;
                if (response != null && response.StatusCode == HttpStatusCode.NotFound)
                    result.Error = "No published release was found. Try again later.";
                else
                    result.Error = "Could not check for updates. Check your internet connection and try again.";
            }
            catch (Exception)
            {
                result.Error = "Could not check for updates. Try again later.";
            }

            // The unauthenticated GitHub API is rate-limited per IP address.
            // Fall back to the public /releases/latest redirect, which returns
            // the latest tag in its Location header without using the API.
            try
            {
                string redirectedTag = FetchLatestTagFromRedirect(result.CurrentVersion);
                if (!string.IsNullOrEmpty(redirectedTag))
                {
                    result.LatestVersion = redirectedTag;
                    result.Error = "";
                    result.UpdateAvailable =
                        CompareVersions(redirectedTag, result.CurrentVersion) > 0;
                }
            }
            catch { }
            return result;
        }

        static string FetchLatestTagFromRedirect(string currentVersion)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(AboutInfo.ReleasesUrl);
            request.Method = "GET";
            request.AllowAutoRedirect = false;
            request.UserAgent = "NiasWorkshopDiagnosticTool/" + currentVersion;
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            {
                int status = (int)response.StatusCode;
                if (status < 300 || status > 399) return null;
                return ParseTagFromLocation(response.Headers["Location"]);
            }
        }

        public static string ParseTagFromLocation(string location)
        {
            Match match = Regex.Match(location ?? "", "/releases/tag/([^/?#\\s]+)");
            if (!match.Success) return null;
            return NormalizeVersion(Uri.UnescapeDataString(match.Groups[1].Value));
        }

        public static string ParseLatestTag(string json)
        {
            Match match = Regex.Match(json ?? "",
                "\"tag_name\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"");
            if (!match.Success)
                throw new FormatException("The GitHub response did not include a release tag.");
            return NormalizeVersion(match.Groups[1].Value);
        }

        public static bool IsNewer(string latestVersion, string currentVersion)
        {
            return CompareVersions(latestVersion, currentVersion) > 0;
        }

        public static int CompareVersions(string left, string right)
        {
            int[] leftParts = ParseVersionParts(left);
            int[] rightParts = ParseVersionParts(right);
            int count = Math.Max(leftParts.Length, rightParts.Length);
            for (int i = 0; i < count; i++)
            {
                int leftPart = i < leftParts.Length ? leftParts[i] : 0;
                int rightPart = i < rightParts.Length ? rightParts[i] : 0;
                if (leftPart != rightPart) return leftPart.CompareTo(rightPart);
            }
            return 0;
        }

        public static string NormalizeVersion(string version)
        {
            string value = (version ?? "").Trim();
            if (value.Length > 0 && (value[0] == 'v' || value[0] == 'V'))
                value = value.Substring(1);
            return value;
        }

        static int[] ParseVersionParts(string version)
        {
            string value = NormalizeVersion(version);
            string[] parts = value.Split('.');
            List<int> numbers = new List<int>();
            for (int i = 0; i < parts.Length; i++)
            {
                Match match = Regex.Match(parts[i], "^\\d+");
                int parsed = 0;
                if (match.Success)
                    int.TryParse(match.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed);
                numbers.Add(parsed);
            }
            if (numbers.Count == 0) numbers.Add(0);
            return numbers.ToArray();
        }
    }
}
