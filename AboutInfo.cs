using System;
using System.Text;

namespace NiasDiagnostic
{
    // Product metadata shown on the About page and copied to the clipboard.
    public static class AboutInfo
    {
        public const string ProductName = "Nias Workshop Diagnostic Tool";
        public const string Author = "Nias Workshop (GitHub @Giampanos)";
        public const string LicenseName = "MIT License";
        public const string Copyright = "Copyright (c) 2026 Nias Workshop";
        public const string RepositoryUrl = "https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool";
        public const string ReleasesUrl = RepositoryUrl + "/releases/latest";
        public const string LatestReleaseApiUrl = "https://api.github.com/repos/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/latest";
        public const string LatestDownloadUrl = RepositoryUrl + "/releases/latest/download/Nias-Workshop-Diagnostic-Tool.exe";
        public const string SigningPolicyUrl = RepositoryUrl + "/blob/main/CODE_SIGNING_POLICY.md";
        public const string LicenseUrl = RepositoryUrl + "/blob/main/LICENSE";

        public static string FormatVersion(string version, string fileVersion)
        {
            string text = "Version " + (string.IsNullOrEmpty(version) ? "unknown" : version);
            if (!string.IsNullOrEmpty(fileVersion))
                text += " (build " + fileVersion + ")";
            return text;
        }

        public static string FormatSigning(string subject)
        {
            if (string.IsNullOrEmpty(subject))
                return "Unsigned build. Release builds use the CN=Nias Workshop certificate " +
                    "while the SignPath Foundation application is pending.";
            return "Signed with " + subject + " (self-signed development certificate). " +
                "SignPath Foundation application pending.";
        }

        public static string BuildClipboardText(string version, string fileVersion, string signing)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine(ProductName);
            text.AppendLine("Version: " + (string.IsNullOrEmpty(version) ? "unknown" : version) +
                (string.IsNullOrEmpty(fileVersion) ? "" : " (build " + fileVersion + ")"));
            text.AppendLine("Author: " + Author);
            text.AppendLine("License: " + LicenseName);
            text.AppendLine(Copyright);
            text.AppendLine("Repository: " + RepositoryUrl);
            if (!string.IsNullOrEmpty(signing))
                text.AppendLine("Code signing: " + signing);
            return text.ToString();
        }
    }
}
