# Nias Workshop Diagnostic Tool

[![Download for Windows](https://img.shields.io/badge/Download-EXE-2ea44f?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/latest/download/Nias.Workshop.Diagnostic.Tool.exe)
[![Latest release](https://img.shields.io/github/v/release/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool?style=for-the-badge&label=release)](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg?style=for-the-badge)](LICENSE)
[![Donate with PayPal](https://img.shields.io/badge/Donate-PayPal-0070ba?style=for-the-badge&logo=paypal&logoColor=white)](https://paypal.me/NiasWorkshop?locale.x=en_US&country.x=GR)
[![build](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/actions/workflows/build.yml/badge.svg)](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/actions/workflows/build.yml)

A small, portable Windows diagnostics app that explains unexpected restarts, blue
screens, application crashes, and hardware/storage warnings. It reads the Windows
System and Application event logs (with an optional broad scan of additional
channels), reconstructs crash and restart incident timelines, inspects crash-dump
headers, collects local PC specifications, and writes a plain-language report with
likely causes, step-by-step fixes, and explicit coverage and method notes.

Version **1.4.35**. No installer and no telemetry. When enabled, the app checks
GitHub for updates at startup and downloads a new version only if you agree.

Source code is maintained on the [`source`](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/tree/source) branch.

## Screenshots

![System health page showing scanned events, incident categories, and the diagnosis pane](screenshots/system-health.png)

*System health: scanned incidents, category filters, and a plain-language diagnosis pane.*

![System & Tools page showing a two-column grid of Windows diagnostic cards](screenshots/system-tools.png)

*System & Tools: built-in Windows utilities, read-only checks, and categorized diagnostics.*

![About page showing version, author, license, signing status, update options, and privacy notes](screenshots/about.png)

*About: version and build details, author, license, signing status, update options, privacy notes, and project links.*

## Highlights

- **Plain-language diagnosis:** every scanned incident explains what happened,
  its likely cause, and step-by-step fixes.
- **Incident timelines:** anchors (bug check, Kernel-Power 41, EventLog 6008, and
  application crashes) are merged and grouped into incidents with a
  -30/+15-minute window, relation labels (`precursor`, `crash evidence`,
  `aftermath`, `context`), the correlation method (correlation ID, same
  signature, nearest time), recurrence counts, confidence with its reasons, and
  listed limits/missing evidence.
- **Evidence and coverage transparency:** events keep provenance, local and UTC
  times, structured fields, and bounded raw XML; the routine filter hides
  non-diagnostic events with reason codes that can be inspected in-app, and the
  report states how many raw records were examined, kept, filtered, truncated,
  or blocked by access issues.
- **Payload-aware recurring signatures:** repeated events are grouped by
  provider and event ID with volatile fields (record ID, timestamps) excluded, so
  crashes from different applications or devices are not lumped together.
- **Search and broad scan:** filter the Events page in-app by whole words or
  substring, and switch on a broader scan of Critical/Error/Warning events and
  optional diagnostic channels (`Setup`, Kernel-Boot, Kernel-PnP, StorPort and
  NTFS operational logs).
- **Real event decoding:** structured fields for bug checks, WHEA hardware
  errors, storage events, application crashes, service/driver failures, and
  more, even on localized Windows.
- **Crash-dump headers:** reads `MEMORY.DMP` and minidumps to identify bug-check
  codes without needing WinDbg.
- **Full PC overview:** Windows build, CPU, memory modules, motherboard/BIOS,
  graphics, connected monitors, network, and disk space.
- **Tools launcher:** opens Windows utilities, runs read-only health checks, and
  links to portable and expert tools from one page.
- **Local and portable:** single executable, no installer, no telemetry, and no
  background services or automatic uploads.
- **Built-in updates:** checks GitHub for a newer release at startup, asks
  before downloading, and installs it automatically when you accept. The
  startup check can be turned off in About.
- **Shareable output:** copy or save the diagnosis as plain text or JSON, with
  CLI report generation for automation.

## Contents

- [Screenshots](#screenshots)
- [Highlights](#highlights)
- [Download](#download)
- [Code signing policy](#code-signing-policy)
- [Requirements](#requirements)
- [Quick start](#quick-start)
- [About page](#about-page)
- [What it scans](#what-it-scans)
- [System & Tools](#system--tools)
- [Event details](#event-details)
- [Importing Event Viewer logs](#importing-event-viewer-logs)
- [Privacy](#privacy)
- [Reports and settings](#reports-and-settings)
- [Command line](#command-line)
- [Build](#build)
- [Project layout](#project-layout)
- [Limitations](#limitations)

## Download

**[Download Nias.Workshop.Diagnostic.Tool.exe](https://github.com/Giampanos/Nias-Workshop-Crash-Diagnostic-Tool/releases/latest/download/Nias.Workshop.Diagnostic.Tool.exe)**

The link always points to the executable attached to the latest GitHub release.
The app is free and open source under the [MIT License](LICENSE); no installer
and no account are needed. Release assets use the dotted filename
`Nias.Workshop.Diagnostic.Tool.exe`; the app still runs as Nias Workshop
Diagnostic Tool. Recent releases also publish the previous hyphenated filename
for older built-in updaters.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org).

The project is applying to the SignPath Foundation for free code signing of its
official release builds. See [CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md)
for what gets signed, the build and signing process, team roles (author,
reviewer, approver), and privacy details.

## Requirements

- Windows 10 or Windows 11 (64-bit recommended).
- The .NET Framework 4.x runtime that ships with Windows (the build uses the
  in-box C# 5 compiler).
- Administrator rights are optional. They are only needed to read
  `C:\Windows\Minidump` and `C:\Windows\MEMORY.DMP`.

## Quick start

1. Run `Nias Workshop Diagnostic Tool.exe`.
2. The app scans the last 7 days automatically. Use the time-range box for 5
   minutes up to 24 months, or press **F5** to rescan.
3. If the administrator banner is shown, choose **Restart as administrator** for
   crash-dump details. The app still works without elevation.
4. Select an incident to read its structured event fields (app name, faulting
   module, exception code, WHEA bus/device/vendor IDs, driver names, and so on)
   above the likely cause, recommended fixes, and timestamps. This text is
   selectable for copying, and driver fields have **Search driver name** /
   **Search failure driver** shortcuts that open a web search. For grouped
   events, the **Occurrence** box switches between occurrences, and the
   **Crash incident timeline** and **Coverage & routine filter** sections appear
   above the details.
5. Use the Events page tools row to filter the list: type in **Search**, choose
   **Words** (every term as a whole word) or **Substring** (exact phrase), and
   toggle **Broad scan** to include Critical/Error/Warning events from the
   System/Application logs and optional diagnostic channels. **Routine/filtered**
   lists the events hidden by the routine filter together with each reason.
6. Use **Load log XML...** on the Events page to read an Event Viewer export
   (`.xml` or `.evtx`) instead of the live logs. In Event Viewer choose
   *Save Selected Events...* as XML, then open that file here.
7. Open **PC Specs** for local hardware details, **System & Tools** for
   one-click Windows utilities (Event Viewer, Resource Monitor, Services, Task
   Manager, Performance Monitor, Windows troubleshooters, System Configuration,
   System Restore, DXDiag, DISM/chkdsk/SFC, powercfg sleep and wake reports,
   driver lists, problem-device and drive-health checks, TPM/BitLocker/Firewall
   and other system tools, crash-dump folders, WER archive/queue, Startup
   folders, read-only PowerShell health checks, optional portable tools
   (Sysinternals, NirSoft, storage/network, CPU/GPU/RAM, vendor SSD and
   debugging utilities), and official Microsoft reference links, or **Report**
   to copy, save as text, or save as JSON. Open **About** (under Report) for
   the version, author, license, code-signing status, privacy notes, and
   project links.

## About page

The **About** page is available from the sidebar, directly under **Report**. It
shows the application version and build number, author and copyright, MIT
license, supported platform, detected code-signing status, privacy and safety
notes, and buttons to open the GitHub repository, latest release, code-signing
policy, and license. **Copy version info** copies the version and project
details to the clipboard for support requests.

The Updates card provides **Check for updates** (compares the installed version
with the latest GitHub release), **Download latest version** (downloads,
verifies, replaces the app, and restarts it), and a **Check for updates when the
app starts** option.

At startup, when updates are enabled, the app asks GitHub for the latest release
number. If a newer version is available, a Yes/No prompt asks whether to
download and install it. **Yes** downloads and verifies the release, closes the
app, replaces the executable in place, and restarts it. **No** continues without
changing anything. Network errors during the startup check are ignored.

## What it scans

- **System log:** Kernel-Power 41/42/107, EventLog 6005/6006/6008/6013,
  User32 1074, WHEA 17/18/46/47, Disk/NTFS/StorPort storage events, Kernel-PnP
  219, Service Control Manager 7000/7001/7026, display-driver reset 4101, dump
  failure 161, and more.
- **Application log:** Application Error 1000, Windows Error Reporting 1001,
  Application Hang 1002, and .NET Runtime 1026.
- **Broad scan (optional):** in addition to the high-signal IDs above, reads all
  Critical/Error/Warning events from System and Application, plus the optional
  `Setup`, `Microsoft-Windows-Kernel-Boot/Operational`,
  `Microsoft-Windows-Kernel-PnP/Configuration`,
  `Microsoft-Windows-Storage-Storport/Operational`, and
  `Microsoft-Windows-Ntfs/Operational` channels. Missing optional channels are
  noted in the coverage table, and each query is capped at 2,500 events with
  explicit truncation notices.
- **Crash dumps:** `MEMORY.DMP` (`PAGE` header, 32/64-bit) and `*.dmp` minidumps
  (`MDMP`, BugCheckInformation stream). Dumps that already have a matching
  blue-screen event within 30 minutes are merged instead of duplicated.
- **PC specifications:** Windows build and uptime, processor clocks/socket,
  memory modules and slots, motherboard/BIOS, graphics VRAM/driver/resolution,
  connected monitors with model, size, resolution, refresh rate, and connection
  type, network link speed/IP/gateway/DNS, and physical disks with per-volume
  free space. Virtual and network volumes are labelled separately.

Bug-check codes are parsed from event data where possible, so localized Windows
messages do not break detection. Application crash reports are never treated as
blue screens.

Service and driver failures are resolved against the local Services registry:
Service Control Manager events (7000, 7001, 7026) name the failing service or
driver and show its display name, type, start mode, and binary path, while
Kernel-PnP driver-load failures (219) show the failed driver, device, and
decoded status code. Unknown or removed entries are labelled as not found.

### Routine filter, coverage and incident reconstruction

- Events that are not diagnostic are filtered out but not discarded: healthy
  NTFS volume checks at Information level, WHEA IDs 17/18/47 from non-WHEA
  providers, ID 55 from non-NTFS providers, and SCM service IDs 7000/7001/7026
  from other providers each receive a reason code (for example `ntfs-healthy`,
  `non-whea-id`, `non-ntfs-id-55`, `non-scm-service-id`). Switch on
  **Routine/filtered** on the Events page to see them with their reason.
- Coverage accounting records raw event-log records examined, diagnostic events
  kept, routine events filtered with per-code counts, crash-dump findings,
  per-channel status, truncation, access/query issues, and notes.
- Incidents are reconstructed around anchors (bug check/dump/Event 161,
  Kernel-Power 41, EventLog 6008, and application crash events 1000/1001/1002/
  1026). Anchors within one window merge; events from 30 minutes before the
  earliest anchor to 15 minutes after the latest are assigned by correlation ID
  first, then same event signature, then nearest time. Confidence levels come
  with their reasons, and each incident lists its limits and missing evidence.
- Events are grouped into payload-aware recurring signatures: provider + event
  ID plus stable payload fields, excluding volatile fields such as record IDs
  and timestamps. Repeated crashes from different applications stay separate.

## System & Tools

The **System & Tools** page groups Windows diagnostics by what you need. Tool
cards use the full page width in an equal-width, balanced two-column layout
with no empty gaps between cards, falling back to a full-width single column on
narrower windows:

- **Troubleshooting & performance:** the Windows Troubleshooters hub
  (`ms-settings:troubleshoot`), individual troubleshooters for
  hardware/devices, power, Windows Update, program compatibility, and network
  adapters, Windows Features, Installed apps, Steps Recorder, Windows
  Performance Recorder help, and Driver Verifier status (read-only, admin).
- **System & security tools:** TPM Management, BitLocker Drive Encryption,
  Windows Firewall, Certificate Manager (Local Computer), Local Users and
  Groups, Shared Folders, Print Management, Component Services, Group Policy
  Results, and Windows Security.
- **Network & connectivity:** network configuration, connectivity and DNS
  tests, active TCP connections, and the Wi-Fi report (admin).
- **Security & boot:** Defender status and threats, BitLocker/TPM/Secure
  Boot/VBS status (admin), and Code Integrity events.
- **Performance & logs:** Performance Monitor, recent Critical/Error events
  from the System and Application logs, failed automatic services, PnPUtil
  problem devices, reliability history, Kernel-Boot events, boot performance
  events (admin), Windows Update failures and the Windows Update log (admin),
  top CPU and memory processes, and Ntfs/Storport operational events (admin).
- **One-click checks (read-only):** time sync status and startup items.
- **Advanced / expert:** Driver Verifier enable and reset, WPR trace start and
  stop, Winsock/TCP/IP network reset, chkdsk /f, Display Driver Uninstaller
  (DDU), OCCT, Prime95, FurMark, Karhu RAM Test, HCI MemTest, and y-cruncher,
  each with a warning about the risks.
- **Portable programs and external links:** Sysinternals tools (Process
  Explorer, Process Monitor, Autoruns, TCPView, RAMMap, VMMap, Handle, ProcDump,
  DebugView, Sigcheck, Sysmon, LiveKD, and the full Suite); storage and network
  utilities (Smartmontools, GSmartControl, Hard Disk Sentinel, Victoria,
  Wireshark, Npcap, PingPlotter, iperf3, Speedtest CLI); vendor SSD tools
  (Samsung Magician, Crucial Storage Executive, WD Dashboard, Seagate SeaTools,
  Kingston SSD Manager, SK hynix Drive Manager, Solidigm Storage Tool, Intel
  Memory and Storage Tool); CPU/GPU/RAM diagnostics; NirSoft portable tools;
  crash/debug development tools (WinDbg, Windows ADK/WPA, Dependencies,
  Application Verifier); and reference links (bug check codes, Windows release
  health, Update Catalog, powercfg, DISM/SFC/chkdsk/PnPUtil, WHEA, Driver
  Verifier, WPR/WPA, and Sysinternals documentation).
- **Crash dumps, repair, and third-party links:** existing dump/WER folders,
  SFC/DISM/chkdsk repair commands, power reports, and optional tool links such
  as WhoCrashed, MemTest86, CrystalDiskInfo, HWiNFO, GPU-Z, and LatencyMon.

Some legacy troubleshooters use `msdt.exe`; the Troubleshooters hub is the
primary entry. Admin checks request elevation when launched. The network
connectivity/DNS check sends a test ping and DNS lookup only when you click it.
Nothing is uploaded or collected automatically. Portable programs and reference
links open the publisher's page in your browser; the app does not download,
install, or run them. Third-party tools may be free, trial, or paid, and some
require administrator rights. The Intel Memory and Storage Tool is marked
end of life by Intel, and Intel removed its vulnerable GUI build.

## Event details

Every supported event is expanded with labelled fields instead of a raw message:

- **WHEA (17/18/19/20/21, 46/47, 48/49):** severity, failing component, error
  source, port type, bus/device/function, vendor and class code names, decoded
  PCI Express command/status bits and AER correctable/uncorrectable errors,
  machine-check status/address/misc fields, and resolved device names/locations.
- **Restarts and power (Kernel-Power 41/42/107, EventLog 6005/6006/6008/6013,
  User32 1074):** decoded bug-check codes and parameters, power states, clean
  vs unexpected shutdown times (including local and UTC times from the event
  binary), system uptime, time zone, and shutdown reason/type/user.
- **Application crashes (Application Error 1000, Application Hang 1002, .NET
  Runtime 1026, WER 1001):** decoded exception codes, timestamp/FILETIME values
  converted to UTC, process IDs, `APPCRASH`/`StoreAgent`/`LiveKernelEvent`/
  `BlueScreen` parameter labels, preserved stack traces and WER attached-file
  paths, and report status flags.
- **System and firmware (WER-SystemErrorReporting 1001, Kernel-Boot 18/153/156,
  TPM 18, BTHUSB 18, Kernel-General 11/15, Kernel-Processor-Power 55):**
  bug-check dump paths and parameters, VBS/VSM policy decoding, driver and
  processor power fields, and registry hive paths with sizes.
- **Storage and graphics (Ntfs 55/98/140, Disk/StorPort/stornvme events,
  nvlddmkm 153, Display 4101):** volume/device names, failure status codes,
  bus types, drive manufacturer/model/revision/serial and adapter serial, and
  GPU device/reset details.
- **Every event:** a baseline `<System>` block with Event Record ID, process and
  thread IDs, user SID (resolved to an account when possible), computer,
  channel, version, task, opcode, keywords, and event time. Unknown fields from
  other providers are still shown with friendly labels, multiline text is kept,
  duplicate field names are numbered, and raw binary/hex blobs are hidden while
  GUIDs and hash values are preserved. Status, error, bug-check, and exception
  codes are decoded consistently across providers.
- **Provenance and raw evidence:** the diagnosis pane and clipboard copy include
  the event source, local and UTC times, and a bounded copy of the raw event XML
  (16 KB, marked when truncated). The incident timeline marks the selected
  event, and the coverage section explains how scan results were filtered.

## Importing Event Viewer logs

- **Load log XML...** accepts Event Viewer XML exports (*Save Selected Events*)
  and saved `.evtx` log files.
- Events are read from their full XML `System` block (record ID, process/thread
  IDs, security user ID, activity ID, keywords, task, opcode, version, channel,
  computer, and UTC creation time) and `EventData`/`UserData` fields, so the
  details panel shows labelled values such as *App Name*, *Faulting Module*,
  *Exception Code (Access violation / heap corruption / ...)*, *Vendor ID*,
  *Bus*, and *Device*, with zero placeholders hidden.
- Activity/correlation IDs are preserved so cross-event correlation works for
  imported logs, and each imported event keeps a bounded copy of its raw XML.
- Imported events go through the same routine filter, coverage accounting,
  categories, payload-aware grouping, incident reconstruction, guidance, and
  report output as a live scan. The coverage table shows the file name, raw
  record count, kept/filtered counts, and reason codes.

## Privacy

- Everything runs locally and read-only.
- No accounts, telemetry, analytics, or background services.
- When updates are enabled (default), the app asks GitHub for the latest release
  number at startup. No scan data or personal information is sent; the request
  includes the app version and your IP address, like any web request. An update
  is downloaded only after you agree, over HTTPS from GitHub.
- Network tests (Connectivity / DNS and Wi-Fi report) run only when you click
  their buttons; external links open in your browser.
- The report is written only when you copy, save it, or use `--report`.
- Tool shortcuts open Windows utilities, vendor documentation, or optional
  third-party utility pages in your browser.

## Reports and settings

- Reports default to `Documents\Nias Workshop Diagnostic Tool`.
- Report text is UTF-8 with a BOM so Notepad and Excel read it correctly.
- Text reports include a header (app version, source, routine filter summary,
  scan notes), **WHAT HAPPENED**, **SUMMARY**, **CRASH INCIDENT TIMELINES**
  (confidence, basis, limits, next steps, relation-labelled timeline),
  **RECURRING SIGNATURES (PAYLOAD-AWARE)**, **FINDINGS**, **PC SPECIFICATIONS**,
  **COVERAGE & METHOD**, and **NOTES**.
- JSON reports (Report page or `--json`) use `schemaVersion` 2 and add
  `summary`, `incidents`, `signatures`, `coverage`, `generatedUtc`, `utcOffset`,
  `appVersion`, and `source` while keeping the existing fields such as
  `findings`, `specifications`, `counts`, `scanWindow`, and `scanNote`.
- The app opens as a large centered window covering about 80% of the screen
  and stores the selected time range, the startup update-check preference, and
  the Broad scan toggle in `%LOCALAPPDATA%\Nias Workshop Diagnostic Tool\settings.txt`.
- Update downloads are staged in `%TEMP%\NiasWorkshopUpdate` and the downloaded
  executable is verified (version and `CN=Nias Workshop` signature) before the
  running app is replaced.
- Unhandled errors are logged to
  `%LOCALAPPDATA%\Nias Workshop Diagnostic Tool\error.log`.

## Command line

```text
"Nias Workshop Diagnostic Tool.exe"                          Start the graphical app
"Nias Workshop Diagnostic Tool.exe" --report [path]          Scan and write a text report
"Nias Workshop Diagnostic Tool.exe" --days 90 --report       Scan a wider time window
"Nias Workshop Diagnostic Tool.exe" --broad --report         Broad scan: levels + optional channels
"Nias Workshop Diagnostic Tool.exe" --json --report [path]   Write a JSON report
"Nias Workshop Diagnostic Tool.exe" --no-update-check        Start without checking GitHub
"Nias Workshop Diagnostic Tool.exe" --help                   Show usage
```

If `path` is a folder (or omitted), the report goes to that folder (or
`Documents\Nias Workshop Diagnostic Tool`) with a timestamped name.

## Build

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

The build compiles every `.cs` file with the in-box .NET Framework compiler,
embeds the multi-size icon, writes `dist\Nias Workshop Diagnostic Tool.exe`,
signs it with the installed `CN=Nias Workshop` code-signing certificate when
present, copies it to the Desktop, and refreshes the repository copy.

`signing\NiasWorkshop-CodeSigning.cer` is the public self-signed certificate.
It is embedded in the executable: on first launch the app checks the current
user's Trusted Root and Trusted Publisher stores and, if the certificate is
missing, installs it with `certutil` so subsequent builds signed with the same
certificate verify as Nias Workshop. To trust builds on another Windows PC
without launching the app first, run:

```powershell
certutil -user -addstore Root signing\NiasWorkshop-CodeSigning.cer
certutil -user -addstore TrustedPublisher signing\NiasWorkshop-CodeSigning.cer
```

Run the dependency-free parser and classification tests with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

Regenerate the multi-size icon with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\make-icon.ps1 -OutputPath .\app.ico
```

### Releasing

Release notes follow [`.github/RELEASE_NOTES_TEMPLATE.md`](.github/RELEASE_NOTES_TEMPLATE.md).
Replace the placeholders, keep the SignPath Foundation wording in sync with
[CODE_SIGNING_POLICY.md](CODE_SIGNING_POLICY.md), and attach both
`Nias.Workshop.Diagnostic.Tool.exe` and the legacy
`Nias-Workshop-Diagnostic-Tool.exe` filename to the GitHub release.

## Project layout

```text
Models.cs           Event, group, coverage, incident, and time-range data classes
Scanner.cs          Event-log scanning, noise filter, categories, grouping, coverage
EventRules.cs       Canonical severity, payload-aware signatures, routine filter rules
EventSearch.cs      In-app whole-word / substring event search
IncidentBuilder.cs  Crash/restart incident reconstruction, timelines, confidence
EventLogImporter.cs Event Viewer XML/.evtx import, raw XML, labelled event fields
ProviderMessageFormatter.cs  wevtapi message fallback for provider-rendered text
CrashParser.cs      PAGE/MDMP dump-header parsing and numeric helpers
Guidance.cs         Likely-cause and fix text for each category
DiagnosisText.cs    Shared diagnosis details and clipboard text
ReportBuilder.cs    Plain-text and JSON (schema v2) reports
SystemInfoProbe.cs  Parallel Windows/processor/motherboard probes
SpecProbe.cs        Memory, graphics, and monitor details
StorageProbe.cs     Physical disks, volumes, free space, virtual volumes
NetworkProbe.cs     Adapter link speed, IP, gateway, DNS, DHCP
ProbeHelpers.cs     Shared WMI conversion and size/speed formatting
ServiceLookup.cs    Resolves event service/driver names from the Services registry
DumpProbe.cs        Dump discovery, matching, admin check
Settings.cs         Time-range and update-check preferences
ToolCatalog.cs      Typed System & Tools catalogue
AboutInfo.cs        Product, author, license, and project link metadata
UpdateChecker.cs    Release check and version comparison
UpdateInstaller.cs  Download, verification, and self-update helper
UiTheme.cs          Shared palette, fonts, buttons, and dark scrollbars
MainForm.cs         Dark WinForms shell, navigation, and startup
MainForm.About.cs   About page and update prompts
MainForm.*.cs       Events, diagnosis, specifications, tools, report pages
Program.cs          Entry point, CLI, exception logging
tests\ParserTests.cs
app.manifest        DPI awareness, Windows compatibility, asInvoker
brand-logo.png      Full sidebar logo (mark plus lettering)
brand-mark.png      Transparent logo mark used as the app icon source
make-icon.ps1       Generates the multi-size app icon from brand-mark.png
build.ps1           Builds and signs dist\Nias Workshop Diagnostic Tool.exe
signing\            Public code-signing certificate for trust setup
test.ps1            Builds and runs the tests
CODE_SIGNING_POLICY.md  Code signing policy, roles, and privacy statement
.github\workflows\build.yml  Automated Windows build and test workflow
```

## Limitations

- **Development certificate.** Current builds are signed with the project's
  self-signed `CN=Nias Workshop` certificate, so Windows may show an unknown
  publisher or a SmartScreen warning unless that certificate is trusted (see
  [Build](#build)). The project is applying to SignPath Foundation for officially
  trusted release signing. Choose *More info > Run anyway*, or build the exe
  yourself.
- The app reads the event logs Windows retained. Cleared logs or a short window
  can miss an older crash. Broad scan reads more channels and levels but can be
  slower; per-query caps (2,500 events) and access issues are reported explicitly
  in the coverage section when results may be incomplete.
- Incident timelines show which events are near a crash in time and how they
  correlate; proximity is correlation, not proof of causation. Confidence
  levels are rule-based and list their reasons and limits.
- Dump parsing reads headers only. Use WinDbg with `!analyze -v` for driver-level
  stack analysis; the System & Tools page links to Microsoft's guide.
- Guidance is general and heuristic, not a guarantee. Repeated identical crashes
  or fatal WHEA errors can indicate failing hardware; back up important files
  before stress testing.
- Some WMI classes are unavailable on older or stripped-down Windows editions;
  those fields show as "Not reported".
