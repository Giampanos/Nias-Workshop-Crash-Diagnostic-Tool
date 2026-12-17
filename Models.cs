using System;
using System.Collections.Generic;

namespace NiasDiagnostic
{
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
    }

    public sealed class EventGroup
    {
        public readonly List<DiagnosticEvent> Events = new List<DiagnosticEvent>();

        public DiagnosticEvent Latest
        {
            get { return Events.Count == 0 ? null : Events[0]; }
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
}
