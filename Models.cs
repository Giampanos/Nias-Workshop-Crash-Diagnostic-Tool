using System;
using System.Collections.Generic;

namespace NiasDiagnostic
{
    public sealed class DiagnosticEvent
    {
        public int Id;
        public string Provider;
        public string Level;
        public string Message;
        public DateTime Time;
        public string Category;
        public string Title;
    }

    public sealed class EventGroup
    {
        public readonly List<DiagnosticEvent> Events = new List<DiagnosticEvent>();

        public DiagnosticEvent Latest
        {
            get { return Events.Count == 0 ? null : Events[0]; }
        }
    }
}
