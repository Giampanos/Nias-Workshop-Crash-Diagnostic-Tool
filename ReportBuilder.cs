using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NiasDiagnostic
{
    public static class ReportBuilder
    {
        public const int SchemaVersion = 2;
        const int MaxTextSignatures = 25;

        // Small ordered JSON writer used by the expanded report. It keeps the
        // output readable while guaranteeing commas/brackets are valid.
        sealed class JsonOut
        {
            readonly StringBuilder sb = new StringBuilder();
            readonly List<bool> hasItems = new List<bool>();
            int depth;
            bool expectingValue;

            void NewLine()
            {
                sb.Append('\n');
                sb.Append(' ', depth * 2);
            }

            void BeforeValue()
            {
                if (expectingValue)
                {
                    expectingValue = false;
                    return;
                }
                if (hasItems.Count > 0)
                {
                    if (hasItems[hasItems.Count - 1]) sb.Append(',');
                    hasItems[hasItems.Count - 1] = true;
                    NewLine();
                }
            }

            public void StartObject()
            {
                BeforeValue();
                sb.Append('{');
                hasItems.Add(false);
                depth++;
            }

            public void EndObject()
            {
                depth--;
                bool any = hasItems[hasItems.Count - 1];
                hasItems.RemoveAt(hasItems.Count - 1);
                if (any) NewLine();
                sb.Append('}');
            }

            public void StartArray()
            {
                BeforeValue();
                sb.Append('[');
                hasItems.Add(false);
                depth++;
            }

            public void EndArray()
            {
                depth--;
                bool any = hasItems[hasItems.Count - 1];
                hasItems.RemoveAt(hasItems.Count - 1);
                if (any) NewLine();
                sb.Append(']');
            }

            public void PropName(string name)
            {
                BeforeValue();
                sb.Append(Quote(name)).Append(": ");
                expectingValue = true;
            }

            public void Prop(string name, string value)
            {
                PropName(name);
                BeforeValue();
                sb.Append(Quote(value));
            }

            public void Prop(string name, long value)
            {
                PropName(name);
                BeforeValue();
                sb.Append(value.ToString(CultureInfo.InvariantCulture));
            }

            public void Prop(string name, int value)
            {
                Prop(name, (long)value);
            }

            public void Prop(string name, bool value)
            {
                PropName(name);
                BeforeValue();
                sb.Append(value ? "true" : "false");
            }

            public void Element(string value)
            {
                BeforeValue();
                sb.Append(Quote(value));
            }

            public string Finish()
            {
                return sb.ToString() + "\n";
            }
        }

        public static string Build(IList<DiagnosticEvent> events, IDictionary<string, string> systemInfo,
            string rangeName, bool elevated, string scanNote)
        {
            return Build(events, systemInfo, rangeName, elevated, scanNote, null);
        }

        public static string Build(IList<DiagnosticEvent> events, IDictionary<string, string> systemInfo,
            string rangeName, bool elevated, string scanNote, ReportContext context)
        {
            IList<DiagnosticEvent> safeEvents = events ?? new List<DiagnosticEvent>();
            ReportContext ctx = context ?? new ReportContext();
            ScanCoverage coverage = ctx.Coverage;
            IncidentBuildResult incidentResult = IncidentBuilder.Build(safeEvents, new IncidentOptions());
            List<EventGroup> groups = Scanner.Group(safeEvents);

            StringBuilder sb = new StringBuilder();
            string separator = new string('=', 74);
            sb.AppendLine("Nias Workshop Diagnostic Tool - Windows crash and restart diagnostics");
            sb.AppendLine(separator);
            sb.AppendLine("Generated      : " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                " local (" + EventFacts.LocalOffsetText() + ")  |  " +
                EventFacts.FormatUtc(DateTime.UtcNow));
            sb.AppendLine("App version    : " + AppVersionText(ctx));
            sb.AppendLine("Computer       : " + Environment.MachineName);
            sb.AppendLine("Scan window    : " + (rangeName ?? ""));
            sb.AppendLine("Mode           : " + (elevated
                ? "Administrator (crash dumps are readable)"
                : "Standard user (minidumps and MEMORY.DMP may be unreadable)"));
            sb.AppendLine("Data source    : " + SourceText(ctx, coverage));
            sb.AppendLine("Events found   : " + safeEvents.Count.ToString(CultureInfo.InvariantCulture));
            if (coverage != null)
            {
                sb.AppendLine("Routine filter : " + coverage.RoutineEventsFiltered.ToString(CultureInfo.InvariantCulture) +
                    " routine/non-diagnostic event(s) filtered" +
                    (coverage.Truncated ? "; results TRUNCATED at a query/import cap" : "") +
                    " (see Coverage & method)");
            }
            if (!string.IsNullOrEmpty(scanNote)) sb.AppendLine("Scan notes     : " + OneLine(scanNote));
            sb.AppendLine();

            sb.AppendLine("WHAT HAPPENED");
            sb.AppendLine(separator);
            sb.AppendLine(BuildWhatHappened(safeEvents, incidentResult, coverage));
            sb.AppendLine();

            sb.AppendLine("SUMMARY");
            sb.AppendLine(separator);
            foreach (string category in Scanner.Categories.Skip(1))
                sb.AppendLine(category.PadRight(24) + ": " + safeEvents.Count(e => e.Category == category));
            sb.AppendLine();

            sb.AppendLine("CRASH INCIDENT TIMELINES");
            sb.AppendLine(separator);
            sb.AppendLine("Method: " + incidentResult.MethodNote);
            if (incidentResult.Incidents.Count == 0)
            {
                sb.AppendLine(string.IsNullOrEmpty(incidentResult.NoAnchorStatement)
                    ? "No crash incident timeline could be reconstructed."
                    : incidentResult.NoAnchorStatement);
                sb.AppendLine();
            }
            else
            {
                sb.AppendLine();
                foreach (Incident incident in incidentResult.Incidents)
                    WriteIncidentText(sb, incident);
                if (!string.IsNullOrEmpty(incidentResult.UnassignedStatement))
                {
                    sb.AppendLine(incidentResult.UnassignedStatement);
                    sb.AppendLine();
                }
            }

            sb.AppendLine("RECURRING SIGNATURES (PAYLOAD-AWARE)");
            sb.AppendLine(separator);
            sb.AppendLine("Signature = channel + provider + event ID + canonical severity + normalized message + " +
                "selected non-volatile EventData fields (record ID and timestamps excluded). " +
                "Only signatures with more than one occurrence are listed.");
            List<EventGroup> recurring = recurringGroups(groups);
            if (recurring.Count == 0)
            {
                sb.AppendLine("No repeating payload-aware signatures were found in the selected events.");
            }
            else
            {
                for (int i = 0; i < recurring.Count && i < MaxTextSignatures; i++)
                {
                    EventGroup group = recurring[i];
                    DiagnosticEvent latest = group.Latest;
                    DiagnosticEvent first = group.Events[group.Events.Count - 1];
                    sb.AppendLine("x" + group.Events.Count.ToString(CultureInfo.InvariantCulture) + " [" +
                        EventSeverity.Effective(latest) + "] " + latest.Title + " (" + latest.Provider + " #" + latest.Id +
                        ", " + latest.Log + ")");
                    sb.AppendLine("  Payload: " + (string.IsNullOrEmpty(group.PayloadSummary)
                        ? "(no non-volatile payload fields)" : group.PayloadSummary));
                    sb.AppendLine("  Latest: " + EventFacts.FormatLocal(EventFacts.LocalTime(latest)) + " (" +
                        EventFacts.FormatUtc(EventFacts.UtcTime(latest)) + ")" +
                        (latest.RecordId > 0 ? "  |  record " + latest.RecordId.ToString(CultureInfo.InvariantCulture) : ""));
                    sb.AppendLine("  First : " + EventFacts.FormatLocal(EventFacts.LocalTime(first)) + " (" +
                        EventFacts.FormatUtc(EventFacts.UtcTime(first)) + ")");
                }
                if (recurring.Count > MaxTextSignatures)
                    sb.AppendLine("(" + (recurring.Count - MaxTextSignatures).ToString(CultureInfo.InvariantCulture) +
                        " more recurring signature(s) are listed in the JSON signatures section.)");
            }
            sb.AppendLine();

            sb.AppendLine("FINDINGS");
            sb.AppendLine(separator);
            if (groups.Count == 0)
                sb.AppendLine("No matching events were found in the selected time window.");
            foreach (EventGroup group in groups)
            {
                DiagnosticEvent item = group.Latest;
                string cause, fixes;
                Guidance.Explain(item, out cause, out fixes);
                sb.AppendLine("[" + item.Level + "] " + item.Title);
                sb.AppendLine("  Type: " + item.Category + " | Source: " + item.Provider +
                    " | Event ID: " + item.Id + " | Log: " + item.Log +
                    " | Occurrences: " + group.Events.Count);
                if (item.BugCheck != 0) sb.AppendLine("  Stop code: " + Scanner.FormatCode(item.BugCheck));
                sb.AppendLine("  Dates (local time):");
                foreach (DiagnosticEvent occurrence in group.Events)
                    sb.AppendLine("    - " + FormatOccurrenceLine(occurrence));
                sb.AppendLine("  Likely cause: " + cause);
                sb.AppendLine("  Recommended fixes: " + fixes);
                if (!string.IsNullOrEmpty(item.DumpPath)) sb.AppendLine("  Dump file: " + item.DumpPath);
                if (!string.IsNullOrEmpty(item.Message))
                {
                    sb.AppendLine("  Latest event details:");
                    AppendIndented(sb, item.Message, "    ");
                }
                if (!string.IsNullOrEmpty(item.Details))
                {
                    sb.AppendLine("  Structured event fields:");
                    AppendIndented(sb, item.Details, "    ");
                }
                sb.AppendLine();
            }

            sb.AppendLine("PC SPECIFICATIONS");
            sb.AppendLine(separator);
            if (systemInfo == null)
                sb.AppendLine("Not loaded. Open PC Specs to collect this information.");
            else
                foreach (KeyValuePair<string, string> pair in systemInfo)
                {
                    string[] lines = (pair.Value ?? "").Replace("\r\n", "\n").Split('\n');
                    if (lines.Length <= 1)
                    {
                        sb.AppendLine(pair.Key + ": " + (lines.Length == 0 ? "" : lines[0]));
                        continue;
                    }
                    sb.AppendLine(pair.Key + ":");
                    foreach (string line in lines) sb.AppendLine("  " + line);
                }
            sb.AppendLine();

            sb.AppendLine("COVERAGE & METHOD");
            sb.AppendLine(separator);
            WriteCoverageText(sb, ctx, coverage, incidentResult);
            sb.AppendLine();

            sb.AppendLine("NOTES");
            sb.AppendLine(separator);
            sb.AppendLine("This report contains local event-log information and optional PC specifications.");
            sb.AppendLine("The app does not send this report anywhere. Review it before sharing.");
            return sb.ToString();
        }

        public static string BuildJson(IList<DiagnosticEvent> events, IDictionary<string, string> systemInfo,
            string rangeName, bool elevated, string scanNote)
        {
            return BuildJson(events, systemInfo, rangeName, elevated, scanNote, null);
        }

        public static string BuildJson(IList<DiagnosticEvent> events, IDictionary<string, string> systemInfo,
            string rangeName, bool elevated, string scanNote, ReportContext context)
        {
            IList<DiagnosticEvent> safeEvents = events ?? new List<DiagnosticEvent>();
            ReportContext ctx = context ?? new ReportContext();
            ScanCoverage coverage = ctx.Coverage;
            IncidentOptions options = new IncidentOptions();
            IncidentBuildResult incidentResult = IncidentBuilder.Build(safeEvents, options);
            List<EventGroup> groups = Scanner.Group(safeEvents);
            List<EventGroup> recurring = recurringGroups(groups);

            JsonOut w = new JsonOut();
            w.StartObject();
            w.Prop("schemaVersion", SchemaVersion);
            w.Prop("generated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            w.Prop("generatedUtc", EventFacts.FormatUtc(DateTime.UtcNow));
            w.Prop("utcOffset", EventFacts.LocalOffsetText());
            w.Prop("appVersion", AppVersionText(ctx));
            w.Prop("computer", Environment.MachineName);
            w.Prop("scanWindow", rangeName ?? "");
            w.Prop("administrator", elevated);
            w.Prop("source", SourceText(ctx, coverage));
            w.Prop("scanNote", scanNote ?? "");

            w.PropName("counts");
            w.StartObject();
            string[] categories = Scanner.Categories.Skip(1).ToArray();
            for (int i = 0; i < categories.Length; i++)
                w.Prop(categories[i], safeEvents.Count(e => e.Category == categories[i]));
            w.EndObject();

            string whatHappened = BuildWhatHappened(safeEvents, incidentResult, coverage);
            w.PropName("summary");
            w.StartObject();
            w.Prop("diagnosticEvents", safeEvents.Count);
            w.Prop("eventGroups", groups.Count);
            w.Prop("incidents", incidentResult.Incidents.Count);
            w.Prop("overallConfidence", incidentResult.OverallConfidence ?? "insufficient");
            w.Prop("whatHappened", whatHappened);
            w.Prop("noAnchorStatement", incidentResult.NoAnchorStatement ?? "");
            w.Prop("unassignedEvents", incidentResult.UnassignedEventCount);
            w.Prop("unassignedStatement", incidentResult.UnassignedStatement ?? "");
            w.Prop("routineEventsFiltered", coverage == null ? (ctx.FilteredEvents == null ? 0 : ctx.FilteredEvents.Count) : coverage.RoutineEventsFiltered);
            w.Prop("truncated", coverage != null && coverage.Truncated);
            w.EndObject();

            w.PropName("specifications");
            w.StartObject();
            if (systemInfo != null)
            {
                foreach (KeyValuePair<string, string> pair in systemInfo)
                    w.Prop(pair.Key, pair.Value ?? "");
            }
            w.EndObject();

            w.PropName("findings");
            w.StartArray();
            for (int i = 0; i < groups.Count; i++)
            {
                DiagnosticEvent item = groups[i].Latest;
                string cause, fixes;
                Guidance.Explain(item, out cause, out fixes);
                w.StartObject();
                w.Prop("title", item.Title ?? "");
                w.Prop("category", item.Category ?? "");
                w.Prop("provider", item.Provider ?? "");
                w.Prop("log", item.Log ?? "");
                w.Prop("eventId", item.Id);
                w.Prop("level", item.Level ?? "");
                w.Prop("severity", EventSeverity.Effective(item));
                w.Prop("occurrences", groups[i].Events.Count);
                w.Prop("latestRecordId", item.RecordId);
                w.Prop("stopCode", item.BugCheck == 0 ? "" : Scanner.FormatCode(item.BugCheck));
                w.Prop("dumpFile", item.DumpPath ?? "");
                w.Prop("firstSeen", groups[i].Events.Count == 0 ? "" :
                    Guidance.FormatDate(groups[i].Events[groups[i].Events.Count - 1].Time, true));
                w.Prop("lastSeen", Guidance.FormatDate(item.Time, true));
                w.Prop("likelyCause", cause ?? "");
                w.Prop("recommendedFixes", fixes ?? "");
                w.Prop("details", item.Details ?? "");
                w.Prop("latestDetails", item.Message ?? "");
                w.EndObject();
            }
            w.EndArray();

            w.PropName("incidents");
            w.StartArray();
            for (int i = 0; i < incidentResult.Incidents.Count; i++)
                WriteIncidentJson(w, incidentResult.Incidents[i]);
            w.EndArray();

            w.PropName("signatures");
            w.StartArray();
            foreach (EventGroup group in recurring)
            {
                DiagnosticEvent latest = group.Latest;
                DiagnosticEvent first = group.Events[group.Events.Count - 1];
                w.StartObject();
                w.Prop("title", latest.Title ?? "");
                w.Prop("provider", latest.Provider ?? "");
                w.Prop("log", latest.Log ?? "");
                w.Prop("eventId", latest.Id);
                w.Prop("severity", EventSeverity.Effective(latest));
                w.Prop("level", latest.Level ?? "");
                w.Prop("category", latest.Category ?? "");
                w.Prop("occurrences", group.Events.Count);
                w.Prop("latestRecordId", latest.RecordId);
                w.Prop("firstSeen", Guidance.FormatDate(first.Time, true));
                w.Prop("lastSeen", Guidance.FormatDate(latest.Time, true));
                w.Prop("firstSeenUtc", EventFacts.FormatUtc(EventFacts.UtcTime(first)));
                w.Prop("lastSeenUtc", EventFacts.FormatUtc(EventFacts.UtcTime(latest)));
                w.Prop("payload", EventSignature.PayloadFingerprint(latest));
                w.Prop("payloadSummary", group.PayloadSummary ?? "");
                w.Prop("latestMessage", latest.Message ?? "");
                w.EndObject();
            }
            w.EndArray();

            w.PropName("coverage");
            WriteCoverageJson(w, ctx, coverage);
            w.EndObject();
            return w.Finish();
        }

        static void WriteIncidentText(StringBuilder sb, Incident incident)
        {
            sb.AppendLine("[" + incident.Id + "] " + incident.Title);
            sb.AppendLine("  Confidence: " + IncidentBuilder.ConfidenceDisplay(incident.Confidence));
            if (incident.ConfidenceReasons.Count > 0)
            {
                sb.AppendLine("  Confidence basis:");
                foreach (string reason in incident.ConfidenceReasons) sb.AppendLine("    - " + reason);
            }
            sb.AppendLine("  Anchor time : " + EventFacts.FormatLocal(incident.AnchorTime) + "  |  " +
                EventFacts.FormatUtc(incident.AnchorTimeUtc));
            if (incident.Anchor != null)
            {
                sb.AppendLine("  Anchor event: " + incident.Anchor.Title + " | " + incident.Anchor.Provider +
                    (incident.Anchor.Log == "Dump" ? " (crash dump)" : " #" + incident.Anchor.Id) + " | " + incident.Anchor.Log +
                    (incident.Anchor.RecordId > 0 ? " | record " + incident.Anchor.RecordId.ToString(CultureInfo.InvariantCulture) : ""));
            }
            sb.AppendLine("  Stop code   : " + (string.IsNullOrEmpty(incident.StopCode)
                ? "none recorded" : incident.StopCode +
                    (string.IsNullOrEmpty(incident.StopCodeName) ? "" : " (" + incident.StopCodeName + ")")));
            sb.AppendLine("  Dump file   : " + (string.IsNullOrEmpty(incident.DumpPath) ? "none found in scan" : incident.DumpPath));
            sb.AppendLine("  Interpretation: " + incident.Interpretation);
            sb.AppendLine("  Timeline (" + incident.Timeline.Count + " entr" + (incident.Timeline.Count == 1 ? "y" : "ies") +
                "; relations: precursor / crash evidence / aftermath / context):");
            foreach (IncidentTimelineEntry entry in incident.Timeline)
            {
                sb.AppendLine("    " + IncidentBuilder.FormatEntryLine(entry, true) +
                    (entry.Event != null && entry.Event.RecordId > 0
                        ? " | record " + entry.Event.RecordId.ToString(CultureInfo.InvariantCulture) : ""));
            }
            if (incident.RecurringPrecursors.Count > 0)
            {
                sb.AppendLine("  Recurring precursors:");
                foreach (string line in incident.RecurringPrecursors) sb.AppendLine("    - " + line);
            }
            if (incident.Limits.Count > 0)
            {
                sb.AppendLine("  Limits / missing evidence:");
                foreach (string line in incident.Limits) sb.AppendLine("    - " + line);
            }
            string cause, fixes;
            Guidance.Explain(incident.Anchor, out cause, out fixes);
            if (!string.IsNullOrEmpty(fixes))
            {
                sb.AppendLine("  Recommended next steps:");
                AppendIndented(sb, fixes, "    ");
            }
            sb.AppendLine();
        }

        static void WriteIncidentJson(JsonOut w, Incident incident)
        {
            w.StartObject();
            w.Prop("id", incident.Id ?? "");
            w.Prop("kind", incident.Kind ?? "");
            w.Prop("title", incident.Title ?? "");
            w.PropName("confidence");
            w.StartObject();
            w.Prop("level", incident.Confidence ?? "insufficient");
            w.Prop("label", IncidentBuilder.ConfidenceDisplay(incident.Confidence));
            w.PropName("reasons");
            w.StartArray();
            foreach (string reason in incident.ConfidenceReasons) w.Element(reason);
            w.EndArray();
            w.EndObject();
            w.Prop("anchorTimeLocal", EventFacts.FormatLocal(incident.AnchorTime));
            w.Prop("anchorTimeUtc", EventFacts.FormatUtc(incident.AnchorTimeUtc));
            w.PropName("anchor");
            w.StartObject();
            WriteEventJson(w, incident.Anchor);
            w.EndObject();
            w.Prop("stopCode", incident.StopCode ?? "");
            w.Prop("stopCodeName", incident.StopCodeName ?? "");
            w.Prop("dumpFile", incident.DumpPath ?? "");
            w.Prop("interpretation", incident.Interpretation ?? "");
            w.PropName("timeline");
            w.StartArray();
            foreach (IncidentTimelineEntry entry in incident.Timeline) WriteTimelineEntryJson(w, entry);
            w.EndArray();
            w.PropName("evidence");
            w.StartArray();
            foreach (IncidentTimelineEntry entry in incident.Evidence) WriteTimelineEntryJson(w, entry);
            w.EndArray();
            w.PropName("recurringPrecursors");
            w.StartArray();
            foreach (string line in incident.RecurringPrecursors) w.Element(line);
            w.EndArray();
            w.PropName("limits");
            w.StartArray();
            foreach (string line in incident.Limits) w.Element(line);
            w.EndArray();
            string cause, fixes;
            Guidance.Explain(incident.Anchor, out cause, out fixes);
            w.Prop("recommendedFixes", fixes ?? "");
            w.EndObject();
        }

        static void WriteTimelineEntryJson(JsonOut w, IncidentTimelineEntry entry)
        {
            w.StartObject();
            w.Prop("relation", entry.Relation ?? "");
            w.Prop("minutesFromAnchor", entry.MinutesFromAnchor);
            w.Prop("why", entry.Why ?? "");
            w.Prop("correlation", entry.Correlation ?? "");
            w.Prop("recurrenceCount", entry.RecurrenceCount);
            w.PropName("event");
            w.StartObject();
            WriteEventJson(w, entry.Event);
            w.EndObject();
            w.EndObject();
        }

        // Writes the event's properties into an already-open JSON object.
        static void WriteEventJson(JsonOut w, DiagnosticEvent item)
        {
            if (item == null)
            {
                w.Prop("available", false);
                return;
            }
            DateTime utc = EventFacts.UtcTime(item);
            DateTime local = EventFacts.LocalTime(item);
            w.Prop("recordId", item.RecordId);
            w.Prop("timeLocal", local == DateTime.MinValue ? "" :
                local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " local");
            w.Prop("timeUtc", utc == DateTime.MinValue ? "" :
                utc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC");
            w.Prop("log", item.Log ?? "");
            w.Prop("provider", item.Provider ?? "");
            w.Prop("eventId", item.Id);
            w.Prop("title", item.Title ?? "");
            w.Prop("category", item.Category ?? "");
            w.Prop("level", item.Level ?? "");
            w.Prop("severity", EventSeverity.Effective(item));
            w.Prop("message", item.Message ?? "");
            w.Prop("details", item.Details ?? "");
            w.Prop("dumpFile", item.DumpPath ?? "");
            w.Prop("stopCode", item.BugCheck == 0 ? "" : Scanner.FormatCode(item.BugCheck));
            w.Prop("source", item.Source ?? "");
            w.Prop("computer", item.Computer ?? "");
            w.Prop("processId", item.ProcessId);
            w.Prop("threadId", item.ThreadId);
            w.Prop("activityId", item.ActivityId ?? "");
            w.Prop("userSid", item.UserSid ?? "");
            w.Prop("rawXmlTruncated", item.RawXmlTruncated);
            w.Prop("isRoutine", item.IsRoutine);
            w.Prop("routineReasonCode", item.RoutineReasonCode ?? "");
            w.Prop("routineReason", item.RoutineReason ?? "");
        }

        static void WriteStringArrayJson(JsonOut w, string name, IList<string> values)
        {
            w.PropName(name);
            w.StartArray();
            if (values != null)
                foreach (string value in values) w.Element(value ?? "");
            w.EndArray();
        }

        static void WriteCoverageJson(JsonOut w, ReportContext ctx, ScanCoverage coverage)
        {
            if (coverage == null)
            {
                w.StartObject();
                w.Prop("recorded", false);
                w.Prop("source", SourceText(ctx, null));
                w.Prop("routineEventsFiltered", ctx.FilteredEvents == null ? 0 : ctx.FilteredEvents.Count);
                w.Prop("broadScan", ctx.BroadScan);
                w.Prop("truncated", false);
                w.PropName("channels");
                w.StartArray();
                w.EndArray();
                w.PropName("filterReasons");
                w.StartArray();
                w.EndArray();
                WriteStringArrayJson(w, "accessIssues", new List<string>());
                WriteStringArrayJson(w, "notes", new List<string>());
                w.EndObject();
                return;
            }
            w.StartObject();
            w.Prop("recorded", true);
            w.Prop("source", coverage.Source ?? "");
            w.Prop("mode", coverage.Mode ?? "");
            w.Prop("requestedRange", coverage.RequestedRange ?? "");
            w.Prop("requestedMinutes", coverage.RequestedMinutes);
            w.Prop("broadScan", coverage.BroadScan);
            w.Prop("startedUtc", coverage.StartedUtc == DateTime.MinValue ? "" :
                EventFacts.FormatUtc(coverage.StartedUtc));
            w.Prop("completedUtc", coverage.CompletedUtc == DateTime.MinValue ? "" :
                EventFacts.FormatUtc(coverage.CompletedUtc));
            w.Prop("rawEventsExamined", coverage.RawEventsExamined);
            w.Prop("diagnosticEventsKept", coverage.DiagnosticEventsKept);
            w.Prop("dumpEventsAdded", coverage.DumpEventsAdded());
            w.Prop("routineEventsFiltered", coverage.RoutineEventsFiltered);
            w.Prop("truncated", coverage.Truncated);
            w.PropName("channels");
            w.StartArray();
            foreach (ChannelCoverage channel in coverage.Channels)
            {
                w.StartObject();
                w.Prop("channel", channel.Channel ?? "");
                w.Prop("scope", channel.Scope ?? "");
                w.Prop("rawEvents", channel.RawEvents);
                w.Prop("kept", channel.Kept);
                w.Prop("routineFiltered", channel.RoutineFiltered);
                w.Prop("truncated", channel.Truncated);
                w.Prop("status", channel.Status ?? "");
                w.Prop("note", channel.Note ?? "");
                w.EndObject();
            }
            w.EndArray();
            w.PropName("filterReasons");
            w.StartArray();
            foreach (FilterReasonCount reason in coverage.FilterReasons)
            {
                w.StartObject();
                w.Prop("code", reason.Code ?? "");
                w.Prop("reason", reason.Reason ?? "");
                w.Prop("count", reason.Count);
                w.EndObject();
            }
            w.EndArray();
            WriteStringArrayJson(w, "accessIssues", coverage.AccessIssues);
            WriteStringArrayJson(w, "notes", coverage.Notes);
            w.EndObject();
        }

        static void WriteCoverageText(StringBuilder sb, ReportContext ctx, ScanCoverage coverage,
            IncidentBuildResult incidentResult)
        {
            if (coverage == null)
            {
                sb.AppendLine("Source: " + SourceText(ctx, null));
                sb.AppendLine("Coverage accounting was not recorded for this report (legacy API caller or report built without scan metadata).");
                if (ctx.FilteredEvents != null && ctx.FilteredEvents.Count > 0)
                    sb.AppendLine("Routine/non-diagnostic events filtered: " + ctx.FilteredEvents.Count);
            }
            else
            {
                sb.AppendLine("Source: " + (string.IsNullOrEmpty(coverage.Source) ? "not recorded" : coverage.Source));
                sb.AppendLine("Mode: " + coverage.ModeLabel() + (coverage.BroadScan ? "  |  Broad scan: yes" : "  |  Broad scan: no"));
                if (!string.IsNullOrEmpty(coverage.RequestedRange))
                    sb.AppendLine("Requested range: " + coverage.RequestedRange +
                        (coverage.RequestedMinutes > 0 ? " (" + coverage.RequestedMinutes + " minutes)" : ""));
                if (coverage.StartedUtc != DateTime.MinValue)
                    sb.AppendLine("Scan started/completed: " + EventFacts.FormatUtc(coverage.StartedUtc) +
                        (coverage.CompletedUtc == DateTime.MinValue ? "" : "  ->  " + EventFacts.FormatUtc(coverage.CompletedUtc)));
                sb.AppendLine("Raw event-log records examined: " + coverage.RawEventsExamined);
                sb.AppendLine("Diagnostic events kept: " + coverage.DiagnosticEventsKept +
                    (coverage.DumpEventsAdded() > 0
                        ? " (plus " + coverage.DumpEventsAdded() + " crash-dump event(s) from the dump-folder probe; total " +
                            (coverage.DiagnosticEventsKept + coverage.DumpEventsAdded()) + ")"
                        : ""));
                sb.AppendLine("Routine/non-diagnostic events filtered: " + coverage.RoutineEventsFiltered);
                sb.AppendLine("Truncated: " + (coverage.Truncated
                    ? "YES - at least one query or import hit its cap; older events may be missing"
                    : "no"));
                if (coverage.Channels.Count > 0)
                {
                    sb.AppendLine("Channels / scopes:");
                    foreach (ChannelCoverage channel in coverage.Channels)
                    {
                        sb.AppendLine("  - " + channel.Channel + " [" + channel.Scope + "]: " +
                            channel.RawEvents + " raw, " + channel.Kept + " kept, " +
                            channel.RoutineFiltered + " filtered, status " + channel.Status +
                            (channel.Truncated ? ", TRUNCATED" : "") +
                            (string.IsNullOrEmpty(channel.Note) ? "" : " - " + channel.Note));
                    }
                }
                if (coverage.FilterReasons.Count > 0)
                {
                    sb.AppendLine("Filtered event reasons:");
                    foreach (FilterReasonCount reason in coverage.FilterReasons)
                        sb.AppendLine("  - " + reason.Code + " x" + reason.Count +
                            (string.IsNullOrEmpty(reason.Reason) ? "" : ": " + reason.Reason));
                }
                if (coverage.AccessIssues.Count > 0)
                {
                    sb.AppendLine("Access/query issues:");
                    foreach (string issue in coverage.AccessIssues) sb.AppendLine("  - " + issue);
                }
                else
                {
                    sb.AppendLine("Access/query issues: none reported.");
                }
                if (coverage.Notes.Count > 0)
                {
                    sb.AppendLine("Coverage notes:");
                    foreach (string note in coverage.Notes) sb.AppendLine("  - " + note);
                }
            }
            sb.AppendLine("Method:");
            sb.AppendLine("  - Live scans query the local Windows event logs read-only; imports read the selected .xml/.evtx file locally.");
            sb.AppendLine("  - Routine filtering is reason-coded. Hidden events remain available in the Routine/filtered list with their reason code; counts and reasons are listed above.");
            sb.AppendLine("  - Findings are grouped by a payload-aware signature (channel, provider, event ID, canonical severity, normalized message, non-volatile payload fields); record ID and timestamps are excluded so repeated occurrences group together.");
            sb.AppendLine("  - Severities are canonicalized (Critical/Error/Warning/Information/Verbose/Unknown) from the event level; UTC timestamps come from the event's SystemTime, local times are the machine's local conversion.");
            sb.AppendLine("  - Incident timelines: " + incidentResult.MethodNote);
            sb.AppendLine("  - Timeline proximity and payload grouping show correlation, not proof of cause. Confidence is rule-based and its reasons/limits are listed with each incident.");
            sb.AppendLine("  - Crash dump files are read header-only; their timestamp is the file's modified time (local) converted to UTC, not an event-log SystemTime.");
        }

        public static string BuildWhatHappened(IList<DiagnosticEvent> events, IncidentBuildResult incidentResult,
            ScanCoverage coverage)
        {
            StringBuilder sb = new StringBuilder();
            if (coverage != null)
            {
                sb.Append("Examined ").Append(coverage.RawEventsExamined.ToString(CultureInfo.InvariantCulture))
                    .Append(" raw event-log record(s): ")
                    .Append(coverage.DiagnosticEventsKept.ToString(CultureInfo.InvariantCulture))
                    .Append(" diagnostic event(s) kept");
                int dumps = coverage.DumpEventsAdded();
                if (dumps > 0)
                    sb.Append(" (including ").Append(dumps.ToString(CultureInfo.InvariantCulture))
                        .Append(" crash-dump event(s))");
                sb.Append(", ").Append(coverage.RoutineEventsFiltered.ToString(CultureInfo.InvariantCulture))
                    .Append(" routine/non-diagnostic event(s) filtered");
                if (coverage.Truncated) sb.Append("; results were TRUNCATED by a per-query/import cap");
                if (coverage.AccessIssues.Count > 0)
                    sb.Append("; ").Append(coverage.AccessIssues.Count.ToString(CultureInfo.InvariantCulture))
                        .Append(" access/query issue(s) reported");
                sb.Append(".");
            }
            else
            {
                sb.Append((events == null ? 0 : events.Count).ToString(CultureInfo.InvariantCulture))
                    .Append(" diagnostic event(s) are included in this report; coverage accounting was not recorded.");
            }
            if (incidentResult == null)
            {
                sb.Append(" No incident reconstruction was available.");
                return sb.ToString();
            }
            if (incidentResult.Incidents.Count == 0)
            {
                sb.Append(" ").Append(string.IsNullOrEmpty(incidentResult.NoAnchorStatement)
                    ? "No crash incident timeline could be reconstructed."
                    : incidentResult.NoAnchorStatement);
            }
            else
            {
                sb.Append(" Reconstructed ").Append(incidentResult.Incidents.Count.ToString(CultureInfo.InvariantCulture))
                    .Append(" crash/restart incident(s); overall incident confidence: ")
                    .Append(IncidentBuilder.ConfidenceDisplay(incidentResult.OverallConfidence)).Append(".");
                int shown = Math.Min(3, incidentResult.Incidents.Count);
                for (int i = 0; i < shown; i++)
                {
                    Incident incident = incidentResult.Incidents[i];
                    sb.Append(" ").Append(incident.Id).Append(": ").Append(incident.Title).Append(" at ")
                        .Append(EventFacts.FormatLocal(incident.AnchorTime)).Append(" (")
                        .Append(EventFacts.FormatUtc(incident.AnchorTimeUtc)).Append(")")
                        .Append(" - confidence ").Append(IncidentBuilder.ConfidenceDisplay(incident.Confidence)).Append(".");
                    if (!string.IsNullOrEmpty(incident.StopCode))
                        sb.Append(" Stop code ").Append(incident.StopCode)
                            .Append(string.IsNullOrEmpty(incident.StopCodeName) ? "" : " (" + incident.StopCodeName + ")")
                            .Append(".");
                    sb.Append(string.IsNullOrEmpty(incident.DumpPath)
                        ? " No matching dump file was found."
                        : " Dump: " + incident.DumpPath + ".");
                }
                if (incidentResult.Incidents.Count > shown)
                    sb.Append(" Plus ").Append((incidentResult.Incidents.Count - shown).ToString(CultureInfo.InvariantCulture))
                        .Append(" older incident(s) in the timelines section.");
            }
            if (!string.IsNullOrEmpty(incidentResult.UnassignedStatement))
                sb.Append(" ").Append(incidentResult.UnassignedStatement);
            return sb.ToString();
        }

        static List<EventGroup> recurringGroups(IList<EventGroup> groups)
        {
            return groups.Where(g => g.Events.Count > 1)
                .OrderByDescending(g => g.Events.Count)
                .ThenByDescending(g => g.Latest == null ? DateTime.MinValue : g.Latest.Time)
                .ToList();
        }

        static string AppVersionText(ReportContext ctx)
        {
            return string.IsNullOrEmpty(ctx.AppVersion) ? "not recorded" : ctx.AppVersion;
        }

        static string SourceText(ReportContext ctx, ScanCoverage coverage)
        {
            if (!string.IsNullOrEmpty(ctx.Source)) return ctx.Source;
            if (coverage != null && !string.IsNullOrEmpty(coverage.Source)) return coverage.Source;
            if (coverage != null) return "Live Windows event logs";
            return "not recorded";
        }

        static string FormatOccurrenceLine(DiagnosticEvent occurrence)
        {
            DateTime utc = EventFacts.UtcTime(occurrence);
            string local = Guidance.FormatDate(occurrence.Time, true);
            return local + (utc == DateTime.MinValue ? "" : "  (" + EventFacts.FormatUtc(utc) + ")") +
                (occurrence.RecordId > 0 ? "  [record " + occurrence.RecordId.ToString(CultureInfo.InvariantCulture) + "]" : "");
        }

        static void AppendIndented(StringBuilder sb, string text, string indent)
        {
            if (string.IsNullOrEmpty(text)) return;
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            foreach (string line in normalized.Split('\n'))
            {
                string trimmed = line.TrimEnd();
                if (trimmed.Length == 0) continue;
                sb.AppendLine(indent + trimmed.TrimStart());
            }
        }

        static string OneLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("\r", " ").Replace("\n", " ").Trim();
        }

        static string Quote(string text)
        {
            if (text == null) return "\"\"";
            StringBuilder sb = new StringBuilder("\"");
            foreach (char c in text)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append("\\u" + ((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append("\"");
            return sb.ToString();
        }
    }
}
