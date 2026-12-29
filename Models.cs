using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NiasDiagnostic
{
    public sealed class StructuredField
    {
        public string Name = "";
        public string Value = "";

        public StructuredField()
        {
        }

        public StructuredField(string name, string value)
        {
            Name = name ?? "";
            Value = value ?? "";
        }
    }

    public sealed class DiagnosticEvent
    {
        public int Id;
        public string Log = "";
        public string Provider = "";
        public string Level = "";
        public string Message = "";
        public DateTime Time;
        public string Category = "";
        public string Title = "";
        public string Details = "";
        public int BugCheck;
        public string DumpPath = "";
        public readonly List<string> Data = new List<string>();

        // Evidence/provenance fields. Older callers may leave these at their
        // defaults; readers populate them from the event's <System> block.
        public long RecordId;
        public DateTime TimeUtc;
        public int ProcessId;
        public int ThreadId;
        public string UserSid = "";
        public string ActivityId = "";
        public string Keywords = "";
        public string Task = "";
        public string Opcode = "";
        public string Version = "";
        public string Computer = "";
        public string Source = "";
        public string RawXml = "";
        public bool RawXmlTruncated;
        public string Severity = "";
        public readonly List<StructuredField> StructuredFields = new List<StructuredField>();

        // Populated for events hidden by the routine/relevance filter so the UI
        // and reports can explain exactly why an event was excluded.
        public bool IsRoutine;
        public string RoutineReasonCode = "";
        public string RoutineReason = "";

        public string FindStructuredField(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            for (int i = 0; i < StructuredFields.Count; i++)
            {
                if (string.Equals(StructuredFields[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    return StructuredFields[i].Value ?? "";
            }
            return "";
        }
    }

    public sealed class EventGroup
    {
        public readonly List<DiagnosticEvent> Events = new List<DiagnosticEvent>();
        public string Key = "";
        public string Signature = "";
        public string PayloadSummary = "";

        public DiagnosticEvent Latest
        {
            get { return Events.Count == 0 ? null : Events[0]; }
        }

        public bool Recurring
        {
            get { return Events.Count > 1; }
        }
    }

    public sealed class TimeRangeOption
    {
        public readonly string Name;
        public readonly int Minutes;

        public TimeRangeOption(string name, int minutes)
        {
            Name = name;
            Minutes = minutes;
        }
    }

    public static class TimeRanges
    {
        public const int DefaultIndex = 6;

        public static readonly TimeRangeOption[] All = {
            new TimeRangeOption("5 minutes", 5),
            new TimeRangeOption("10 minutes", 10),
            new TimeRangeOption("30 minutes", 30),
            new TimeRangeOption("60 minutes", 60),
            new TimeRangeOption("12 hours", 720),
            new TimeRangeOption("24 hours", 1440),
            new TimeRangeOption("7 days", 10080),
            new TimeRangeOption("14 days", 20160),
            new TimeRangeOption("30 days", 43200),
            new TimeRangeOption("90 days", 129600),
            new TimeRangeOption("6 months", 259200),
            new TimeRangeOption("12 months", 525600),
            new TimeRangeOption("24 months", 1051200)
        };

        public static TimeRangeOption At(int index)
        {
            return All[ClampIndex(index)];
        }

        public static int ClampIndex(int index)
        {
            if (index < 0) return 0;
            if (index >= All.Length) return All.Length - 1;
            return index;
        }
    }

    public sealed class ChannelCoverage
    {
        public string Channel = "";
        public string Scope = "";
        public int RawEvents;
        public int Kept;
        public int RoutineFiltered;
        public bool Truncated;
        public string Status = "Read";
        public string Note = "";
    }

    public sealed class FilterReasonCount
    {
        public string Code = "";
        public string Reason = "";
        public int Count;
    }

    // Structured accounting for what a scan read, what it kept, what it hid and
    // where access, caps or missing channels limited the evidence.
    public sealed class ScanCoverage
    {
        public string Source = "";
        public string Mode = "";
        public string RequestedRange = "";
        public int RequestedMinutes;
        public DateTime StartedUtc = DateTime.MinValue;
        public DateTime CompletedUtc = DateTime.MinValue;
        public bool BroadScan;
        public int RawEventsExamined;
        public int DiagnosticEventsKept;
        public int RoutineEventsFiltered;
        public bool Truncated;
        public readonly List<ChannelCoverage> Channels = new List<ChannelCoverage>();
        public readonly List<FilterReasonCount> FilterReasons = new List<FilterReasonCount>();
        public readonly List<string> AccessIssues = new List<string>();
        public readonly List<string> Notes = new List<string>();

        public void CountFiltered(string code, string reason)
        {
            RoutineEventsFiltered++;
            string safeCode = string.IsNullOrEmpty(code) ? "filtered" : code;
            for (int i = 0; i < FilterReasons.Count; i++)
            {
                if (string.Equals(FilterReasons[i].Code, safeCode, StringComparison.OrdinalIgnoreCase))
                {
                    FilterReasons[i].Count++;
                    if (string.IsNullOrEmpty(FilterReasons[i].Reason) && !string.IsNullOrEmpty(reason))
                        FilterReasons[i].Reason = reason;
                    return;
                }
            }
            FilterReasons.Add(new FilterReasonCount {
                Code = safeCode, Reason = reason ?? "", Count = 1
            });
        }

        public void AddAccessIssue(string issue)
        {
            if (string.IsNullOrEmpty(issue)) return;
            for (int i = 0; i < AccessIssues.Count; i++)
                if (string.Equals(AccessIssues[i], issue, StringComparison.OrdinalIgnoreCase)) return;
            AccessIssues.Add(issue);
        }

        public void AddNote(string note)
        {
            if (string.IsNullOrEmpty(note)) return;
            for (int i = 0; i < Notes.Count; i++)
                if (string.Equals(Notes[i], note, StringComparison.OrdinalIgnoreCase)) return;
            Notes.Add(note);
        }

        public string ModeLabel()
        {
            return string.IsNullOrEmpty(Mode) ? "Scan" : Mode;
        }

        public int DumpEventsAdded()
        {
            int total = 0;
            for (int i = 0; i < Channels.Count; i++)
            {
                if (string.Equals(Channels[i].Channel, "Crash dump folders", StringComparison.OrdinalIgnoreCase))
                    total += Channels[i].Kept;
            }
            return total;
        }

        // Compact text used in the diagnosis pane; the report adds channel detail.
        public string FormatSummary()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Source: " + (string.IsNullOrEmpty(Source) ? "Not recorded" : Source));
            if (!string.IsNullOrEmpty(RequestedRange))
                sb.AppendLine("Range: " + RequestedRange +
                    (RequestedMinutes > 0 ? " (" + RequestedMinutes + " minutes)" : ""));
            sb.AppendLine("Mode: " + ModeLabel());
            int dumps = DumpEventsAdded();
            sb.Append("Coverage: " + RawEventsExamined + " raw event-log record(s) examined, " +
                DiagnosticEventsKept + " diagnostic event(s) kept" +
                (dumps > 0 ? " (includes " + dumps + " crash-dump event(s) from the dump-folder probe)" : "") +
                ", " + RoutineEventsFiltered + " routine/non-diagnostic event(s) filtered");
            sb.AppendLine(Truncated ? " (TRUNCATED - one or more queries hit the per-query cap)." : ".");
            if (AccessIssues.Count > 0)
                sb.AppendLine("Access/query issues: " + string.Join(" ", AccessIssues.ToArray()));
            else
                sb.AppendLine("Access/query issues: none reported.");
            if (FilterReasons.Count > 0)
            {
                sb.AppendLine("Filtered event reasons:");
                for (int i = 0; i < FilterReasons.Count; i++)
                    sb.AppendLine("  - " + FilterReasons[i].Code + " x" + FilterReasons[i].Count +
                        (string.IsNullOrEmpty(FilterReasons[i].Reason) ? "" : ": " + FilterReasons[i].Reason));
            }
            for (int i = 0; i < Notes.Count; i++)
                sb.AppendLine("Note: " + Notes[i]);
            return sb.ToString().TrimEnd();
        }
    }

    public sealed class EventScanResult
    {
        public readonly List<DiagnosticEvent> Events = new List<DiagnosticEvent>();
        public readonly List<DiagnosticEvent> Filtered = new List<DiagnosticEvent>();
        public ScanCoverage Coverage = new ScanCoverage();
        public string Note = "";
    }

    public static class TimelineRelation
    {
        public const string Precursor = "precursor";
        public const string CrashEvidence = "crash evidence";
        public const string Aftermath = "aftermath";
        public const string Context = "context";
    }

    public sealed class IncidentTimelineEntry
    {
        public DiagnosticEvent Event;
        public string Relation = TimelineRelation.Context;
        public string Why = "";
        public string Correlation = "";
        public int MinutesFromAnchor;
        public int RecurrenceCount = 1;
        public bool Recurring
        {
            get { return RecurrenceCount > 1; }
        }
    }

    public sealed class Incident
    {
        public string Id = "";
        public string Kind = "";
        public string Title = "";
        public DateTime AnchorTime = DateTime.MinValue;
        public DateTime AnchorTimeUtc = DateTime.MinValue;
        public DiagnosticEvent Anchor;
        public string StopCode = "";
        public string StopCodeName = "";
        public string DumpPath = "";
        public string Interpretation = "";
        public string Confidence = "insufficient";
        public readonly List<string> ConfidenceReasons = new List<string>();
        public readonly List<string> Limits = new List<string>();
        public readonly List<string> RecurringPrecursors = new List<string>();
        public readonly List<IncidentTimelineEntry> Timeline = new List<IncidentTimelineEntry>();
        public readonly List<IncidentTimelineEntry> Evidence = new List<IncidentTimelineEntry>();

        public int PrecursorCount
        {
            get { return Timeline.Count(e => e.Relation == TimelineRelation.Precursor); }
        }

        public int AftermathCount
        {
            get { return Timeline.Count(e => e.Relation == TimelineRelation.Aftermath); }
        }
    }

    public sealed class IncidentBuildResult
    {
        public readonly List<Incident> Incidents = new List<Incident>();
        public int UnassignedEventCount;
        public string OverallConfidence = "insufficient";
        public string NoAnchorStatement = "";
        public string UnassignedStatement = "";
        public string MethodNote = "";
    }

    public sealed class IncidentOptions
    {
        public int BeforeMinutes = 30;
        public int AfterMinutes = 15;
        public int MaxTimelineEntries = 60;

        public IncidentOptions()
        {
        }

        public IncidentOptions(int beforeMinutes, int afterMinutes)
        {
            BeforeMinutes = Math.Max(0, beforeMinutes);
            AfterMinutes = Math.Max(0, afterMinutes);
        }
    }

    public sealed class ReportContext
    {
        public ScanCoverage Coverage;
        public IList<DiagnosticEvent> FilteredEvents;
        public string Source = "";
        public string AppVersion = "";
        public bool BroadScan;
    }
}
