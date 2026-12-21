<!--
Release notes template for Nias Workshop Diagnostic Tool.

Copy the body below into the GitHub release body and replace:
  {{VERSION}}  the release version, for example 1.4.32
  {{CHANGES}}  the bullet list of changes in this release

Keep the SignPath Foundation paragraph in sync with CODE_SIGNING_POLICY.md.
While the application is pending, keep the "applying" wording. After approval,
replace it with the approved wording from the code signing policy.
-->

Nias Workshop Diagnostic Tool v{{VERSION}}

A free, open-source (MIT) Windows diagnostics app that explains unexpected restarts, blue screens, application crashes, and hardware/storage warnings. It reads the Windows event logs, inspects crash-dump headers, collects PC specifications, and writes a plain-language report with likely causes and step-by-step fixes.

**Download:** Nias.Workshop.Diagnostic.Tool.exe (attached to this release)
**Requirements:** Windows 10 or 11 with the built-in .NET Framework 4.x runtime. No installer. Administrator rights are optional and only needed for dump files and the tool checks marked as admin.
**Source code:** https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/tree/source
**License:** MIT - https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/blob/main/LICENSE

**Code signing policy:** https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/blob/main/CODE_SIGNING_POLICY.md

Free code signing provided by SignPath.io, certificate by SignPath Foundation. This project is applying to the SignPath Foundation; until that application is approved, builds are signed with the project's self-signed development certificate.

Changes in v{{VERSION}}:

{{CHANGES}}

- The previous hyphenated filename (`Nias-Workshop-Diagnostic-Tool.exe`) is also attached so existing installations can update automatically
- The app checks GitHub for updates at startup when enabled; choose Yes to download, verify, and install a newer release, or No to continue normally

Requires Windows 10/11 and the built-in .NET Framework 4.x runtime.
