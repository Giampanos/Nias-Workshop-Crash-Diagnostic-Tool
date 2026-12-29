using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NiasDiagnostic
{
    // Reconstructs crash/restart incidents from diagnostic events. Anchors are bug
    // checks/dumps/Event 161, Kernel-Power 41, EventLog 6008 and application crash
    // events. Nearby events are assigned by correlation ID, then same signature,
    // then nearest time, and labelled by their timeline relation.
    public static class IncidentBuilder
    {
        const int MaxEvidenceEntries = 12;

        sealed class TimedEvent
        {
            public DiagnosticEvent Event;
            public DateTime Local;
            public DateTime Utc;
            public int Sequence;
        }

        sealed class Draft
        {
            public Incident Incident = new Incident();
            public List<TimedEvent> Anchors = new List<TimedEvent>();
            public TimedEvent Primary;
            public DateTime WindowStart = DateTime.MinValue;
            public DateTime WindowEnd = DateTime.MinValue;
            public HashSet<string> ActivityIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> AnchorKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public List<TimedEvent> NonAnchors = new List<TimedEvent>();
        }

        sealed class Membership
        {
            public TimedEvent Item;
            public Draft Draft;
            public string Correlation = "";
            public bool Anchor;
        }

        public static IncidentBuildResult Build(IList<DiagnosticEvent> events)
        {
            return Build(events, null);
        }

        public static IncidentBuildResult Build(IList<DiagnosticEvent> events, IncidentOptions options)
        {
            IncidentOptions opt = options ?? new IncidentOptions();
            if (opt.BeforeMinutes < 0) opt.BeforeMinutes = 0;
            if (opt.AfterMinutes < 0) opt.AfterMinutes = 0;
            if (opt.MaxTimelineEntries < 1) opt.MaxTimelineEntries = 1;
            IncidentBuildResult result = new IncidentBuildResult();
            result.MethodNote = "Anchors are bug check / crash dump / Event 161, Kernel-Power 41, " +
                "EventLog 6008 and application crash events (Application 1000/1001/1002/1026). " +
                "Anchors within one window are merged; events from " + opt.BeforeMinutes +
                " minutes before the earliest merged anchor through " + opt.AfterMinutes +
                " minutes after the latest are assigned by correlation ID, then same signature, then nearest time.";
            if (events == null || events.Count == 0)
            {
                result.NoAnchorStatement = "No diagnostic events were available, so no crash incident timeline could be reconstructed.";
                result.OverallConfidence = "insufficient";
                return result;
            }

            Dictionary<string, int> recurrence = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<TimedEvent> timed = new List<TimedEvent>();
            int sequence = 0;
            for (int i = 0; i < events.Count; i++)
            {
                DiagnosticEvent item = events[i];
                if (item == null || item.IsRoutine) continue;
                DateTime local = EventFacts.LocalTime(item);
                if (local == DateTime.MinValue) continue;
                string key = EventSignature.GroupKey(item);
                int count;
                recurrence.TryGetValue(key, out count);
                recurrence[key] = count + 1;
                timed.Add(new TimedEvent {
                    Event = item, Local = local, Utc = EventFacts.UtcTime(item), Sequence = sequence++
                });
            }
            timed.Sort(CompareTimed);

            List<TimedEvent> anchors = new List<TimedEvent>();
            for (int i = 0; i < timed.Count; i++)
                if (AnchorScore(timed[i].Event) > 0) anchors.Add(timed[i]);

            List<Draft> drafts = BuildDrafts(anchors, opt);
            Dictionary<Draft, List<Membership>> memberships = new Dictionary<Draft, List<Membership>>();
            AssignEvents(timed, drafts, memberships);

            for (int i = 0; i < drafts.Count; i++)
                BuildIncident(drafts[i], memberships, recurrence, opt, result);

            drafts.Sort(delegate(Draft a, Draft b) {
                int byTime = b.Incident.AnchorTime.CompareTo(a.Incident.AnchorTime);
                if (byTime != 0) return byTime;
                return a.Incident.Title.CompareTo(b.Incident.Title);
            });
            for (int i = 0; i < drafts.Count; i++)
            {
                drafts[i].Incident.Id = "INC-" + (i + 1).ToString("000", CultureInfo.InvariantCulture);
                result.Incidents.Add(drafts[i].Incident);
            }

            int assignedNonAnchors = 0;
            for (int i = 0; i < drafts.Count; i++) assignedNonAnchors += drafts[i].NonAnchors.Count;
            int nonAnchorCount = 0;
            for (int i = 0; i < timed.Count; i++)
                if (AnchorScore(timed[i].Event) == 0) nonAnchorCount++;
            result.UnassignedEventCount = Math.Max(0, nonAnchorCount - assignedNonAnchors);

            if (result.Incidents.Count == 0)
            {
                result.NoAnchorStatement = "No crash anchor (bug check, crash dump, " +
                    "Event 161 dump failure, Kernel-Power 41, EventLog 6008, or application crash) " +
                    "was found among " + timed.Count.ToString(CultureInfo.InvariantCulture) +
                    " diagnostic event(s) with valid timestamps; no incident timeline could be reconstructed.";
                result.OverallConfidence = "insufficient";
            }
            if (result.UnassignedEventCount > 0)
            {
                result.UnassignedStatement = result.UnassignedEventCount.ToString(CultureInfo.InvariantCulture) +
                    " diagnostic event(s) fell outside every reconstructed incident window and remain listed only as findings.";
            }
            result.OverallConfidence = OverallConfidence(result.Incidents);
            return result;
        }

        static int CompareTimed(TimedEvent a, TimedEvent b)
        {
            int byLocal = a.Local.CompareTo(b.Local);
            if (byLocal != 0) return byLocal;
            int byUtc = a.Utc.CompareTo(b.Utc);
            if (byUtc != 0) return byUtc;
            return a.Sequence.CompareTo(b.Sequence);
        }

        static int AnchorScore(DiagnosticEvent item)
        {
            if (item == null) return 0;
            if (item.BugCheck != 0)
                return string.Equals(item.Log, "Dump", StringComparison.OrdinalIgnoreCase) ? 100 : 110;
            if (EventFacts.IsCrashEvidence(item)) return 90;
            if (EventFacts.IsRestartAnchor(item))
                return (item.Id == 41 ? 75 : 70);
            if (EventFacts.IsAppCrashAnchor(item))
                return item.Id == 1000 ? 50 : (item.Id == 1001 ? 45 : 40);
            return 0;
        }

        static List<Draft> BuildDrafts(List<TimedEvent> anchors, IncidentOptions opt)
        {
            List<Draft> drafts = new List<Draft>();
            int linkMinutes = Math.Max(opt.BeforeMinutes, opt.AfterMinutes);
            List<TimedEvent> current = new List<TimedEvent>();
            for (int i = 0; i < anchors.Count; i++)
            {
                TimedEvent anchor = anchors[i];
                bool newCluster = current.Count == 0;
                if (!newCluster)
                {
                    double span = (anchor.Local - current[0].Local).TotalMinutes;
                    if (span > linkMinutes) newCluster = true;
                }
                if (newCluster)
                {
                    if (current.Count > 0) drafts.Add(CreateDraft(current, opt));
                    current = new List<TimedEvent>();
                }
                current.Add(anchor);
            }
            if (current.Count > 0) drafts.Add(CreateDraft(current, opt));
            return drafts;
        }

        static Draft CreateDraft(List<TimedEvent> cluster, IncidentOptions opt)
        {
            Draft draft = new Draft();
            draft.Anchors.AddRange(cluster);
            TimedEvent primary = cluster[0];
            int bestScore = AnchorScore(primary.Event);
            for (int i = 1; i < cluster.Count; i++)
            {
                int score = AnchorScore(cluster[i].Event);
                if (score > bestScore)
                {
                    bestScore = score;
                    primary = cluster[i];
                }
            }
            draft.Primary = primary;
            draft.WindowStart = cluster[0].Local.AddMinutes(-opt.BeforeMinutes);
            draft.WindowEnd = cluster[cluster.Count - 1].Local.AddMinutes(opt.AfterMinutes);
            for (int i = 0; i < cluster.Count; i++)
            {
                string activity = (cluster[i].Event.ActivityId ?? "").Trim();
                if (activity.Length > 0) draft.ActivityIds.Add(activity);
                draft.AnchorKeys.Add(EventSignature.GroupKey(cluster[i].Event));
            }
            return draft;
        }

        static void AssignEvents(List<TimedEvent> timed, List<Draft> drafts,
            Dictionary<Draft, List<Membership>> memberships)
        {
            if (drafts.Count == 0) return;
            for (int i = 0; i < timed.Count; i++)
            {
                TimedEvent item = timed[i];
                if (AnchorScore(item.Event) > 0) continue;
                Draft bestDraft = null;
                int bestTier = 0;
                double bestDistance = double.MaxValue;
                for (int d = 0; d < drafts.Count; d++)
                {
                    Draft draft = drafts[d];
                    if (item.Local < draft.WindowStart || item.Local > draft.WindowEnd) continue;
                    int tier = CorrelationTier(item.Event, draft);
                    double distance = DistanceToAnchors(item, draft);
                    if (bestDraft == null || tier > bestTier ||
                        (tier == bestTier && distance < bestDistance - 0.0001))
                    {
                        bestDraft = draft;
                        bestTier = tier;
                        bestDistance = distance;
                    }
                }
                if (bestDraft == null) continue;
                bestDraft.NonAnchors.Add(item);
                Membership membership = new Membership {
                    Item = item, Draft = bestDraft, Anchor = false,
                    Correlation = CorrelationName(bestTier)
                };
                List<Membership> list;
                if (!memberships.TryGetValue(bestDraft, out list))
                {
                    list = new List<Membership>();
                    memberships[bestDraft] = list;
                }
                list.Add(membership);
            }
        }

        static int CorrelationTier(DiagnosticEvent item, Draft draft)
        {
            string activity = (item.ActivityId ?? "").Trim();
            if (activity.Length > 0 && draft.ActivityIds.Contains(activity)) return 3;
            if (draft.AnchorKeys.Contains(EventSignature.GroupKey(item))) return 2;
            return 1;
        }

        static string CorrelationName(int tier)
        {
            if (tier >= 3) return "correlation ID";
            if (tier == 2) return "same signature";
            return "nearest time";
        }

        static double DistanceToAnchors(TimedEvent item, Draft draft)
        {
            double best = double.MaxValue;
            for (int i = 0; i < draft.Anchors.Count; i++)
            {
                double distance = Math.Abs((item.Local - draft.Anchors[i].Local).TotalMinutes);
                if (distance < best) best = distance;
            }
            return best;
        }

        static void BuildIncident(Draft draft, Dictionary<Draft, List<Membership>> memberships,
            Dictionary<string, int> recurrence, IncidentOptions opt, IncidentBuildResult result)
        {
            Incident incident = draft.Incident;
            DiagnosticEvent primary = draft.Primary.Event;
            incident.Anchor = primary;
            incident.AnchorTime = draft.Primary.Local;
            incident.AnchorTimeUtc = draft.Primary.Utc;

            // Collect members: anchors and assigned non-anchors.
            List<Membership> members = new List<Membership>();
            for (int i = 0; i < draft.Anchors.Count; i++)
            {
                members.Add(new Membership {
                    Item = draft.Anchors[i], Draft = draft, Anchor = true, Correlation = "anchor"
                });
            }
            List<Membership> extra;
            if (memberships.TryGetValue(draft, out extra)) members.AddRange(extra);

            bool appOnly = true;
            for (int i = 0; i < draft.Anchors.Count; i++)
                if (!EventFacts.IsAppCrashAnchor(draft.Anchors[i].Event)) appOnly = false;

            // Stop code and dump path.
            int stopCode = primary.BugCheck;
            if (stopCode == 0)
            {
                for (int i = 0; i < members.Count; i++)
                {
                    if (members[i].Item.Event.BugCheck != 0)
                    {
                        stopCode = members[i].Item.Event.BugCheck;
                        break;
                    }
                }
            }
            HashSet<int> distinctStopCodes = new HashSet<int>();
            for (int i = 0; i < members.Count; i++)
                if (members[i].Item.Event.BugCheck != 0) distinctStopCodes.Add(members[i].Item.Event.BugCheck);
            if (stopCode != 0)
            {
                incident.StopCode = Scanner.FormatCode(stopCode);
                incident.StopCodeName = EventDetails.BugCheckName((uint)stopCode);
            }
            string dumpPath = EventDumpPath(primary);
            if (dumpPath.Length == 0)
            {
                for (int i = 0; i < members.Count; i++)
                {
                    dumpPath = EventDumpPath(members[i].Item.Event);
                    if (dumpPath.Length > 0) break;
                }
            }
            incident.DumpPath = dumpPath;

            bool hasDump = !string.IsNullOrEmpty(dumpPath);
            bool dumpFailed = false;
            bool hasCrashEvidence = EventFacts.IsCrashEvidence(primary);
            int bugEventCount = 0;
            int sameStopCount = 0;
            int restartCount = 0;
            for (int i = 0; i < members.Count; i++)
            {
                DiagnosticEvent ev = members[i].Item.Event;
                if (EventFacts.IsCrashEvidence(ev)) hasCrashEvidence = true;
                if (string.Equals(ev.Log, "Dump", StringComparison.OrdinalIgnoreCase)) hasDump = true;
                if (ev.Id == 161) dumpFailed = true;
                if (ev.BugCheck != 0 && stopCode != 0 && ev.BugCheck == stopCode) sameStopCount++;
                if (ev.BugCheck != 0) bugEventCount++;
                if (EventFacts.IsRestartAnchor(ev)) restartCount++;
            }

            // Build timeline entries.
            List<IncidentTimelineEntry> entries = new List<IncidentTimelineEntry>();
            for (int i = 0; i < members.Count; i++)
            {
                Membership member = members[i];
                DiagnosticEvent ev = member.Item.Event;
                IncidentTimelineEntry entry = new IncidentTimelineEntry();
                entry.Event = ev;
                entry.Correlation = member.Correlation;
                entry.MinutesFromAnchor = (int)Math.Round((member.Item.Local - draft.Primary.Local).TotalMinutes);
                entry.Relation = Classify(ev, primary, appOnly);
                int count;
                if (recurrence.TryGetValue(EventSignature.GroupKey(ev), out count))
                    entry.RecurrenceCount = Math.Max(1, count);
                entry.Why = WhyText(entry, primary, appOnly);
                entries.Add(entry);
            }
            entries.Sort(CompareTimelineEntries);
            entries = LimitTimeline(entries, opt.MaxTimelineEntries);
            incident.Timeline.AddRange(entries);

            // Recurrence counts for precursor signatures.
            HashSet<string> recurringKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Count; i++)
            {
                IncidentTimelineEntry entry = entries[i];
                if (entry.Relation != TimelineRelation.Precursor || entry.RecurrenceCount <= 1) continue;
                string key = EventSignature.GroupKey(entry.Event);
                if (!recurringKeys.Add(key)) continue;
                if (incident.RecurringPrecursors.Count < 8)
                {
                    incident.RecurringPrecursors.Add(entry.Event.Title + " (" +
                        entry.Event.Provider + " #" + entry.Event.Id + ") recurred " +
                        entry.RecurrenceCount.ToString(CultureInfo.InvariantCulture) +
                        "x in the scan window with the same payload signature.");
                }
            }

            int precursorCount = 0;
            int strongPrecursorCount = 0;
            int aftermathCount = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Relation == TimelineRelation.Precursor)
                {
                    precursorCount++;
                    if (IsStrongPrecursor(entries[i].Event)) strongPrecursorCount++;
                }
                else if (entries[i].Relation == TimelineRelation.Aftermath)
                {
                    aftermathCount++;
                }
            }

            // Kind/title/interpretation.
            bool crashEvidenceNoCode = stopCode == 0 && hasCrashEvidence &&
                !EventFacts.IsRestartAnchor(primary) && !appOnly;
            if (stopCode != 0)
            {
                incident.Kind = "blue-screen";
                incident.Title = "Blue screen " + incident.StopCode;
                incident.Interpretation = "Windows recorded stop code " + incident.StopCode +
                    " (" + incident.StopCodeName + "). The timeline has " +
                    precursorCount.ToString(CultureInfo.InvariantCulture) + " precursor and " +
                    aftermathCount.ToString(CultureInfo.InvariantCulture) +
                    " aftermath event(s) in the incident window; timing shows correlation, not proof of the faulty component.";
            }
            else if (crashEvidenceNoCode)
            {
                incident.Kind = "crash-evidence";
                incident.Title = "Crash evidence without a stop code";
                incident.Interpretation = "Windows left crash evidence (a dump or a dump-write failure) without a readable stop code. " +
                    "The timeline shows nearby precursor and aftermath events, but the stop code or dump analysis is needed to narrow the cause.";
            }
            else if (EventFacts.IsRestartAnchor(primary) || (!appOnly && restartCount > 0 && primary.BugCheck == 0))
            {
                incident.Kind = "unexpected-restart";
                incident.Title = "Unexpected restart / power loss";
                incident.Interpretation = "Windows did not shut down cleanly. Event 41/6008 confirms an unexpected restart or power loss " +
                    "but does not identify a faulty component; nearby WHEA, storage, bug-check or driver events narrow the cause. " +
                    "There are " + precursorCount.ToString(CultureInfo.InvariantCulture) +
                    " precursor event(s) in the window.";
            }
            else
            {
                incident.Kind = "application-crash";
                int appAnchors = 0;
                for (int i = 0; i < draft.Anchors.Count; i++)
                    if (EventFacts.IsAppCrashAnchor(draft.Anchors[i].Event)) appAnchors++;
                incident.Title = appAnchors > 1 ? "Application crash cluster" : "Application crash";
                string appLabel = ApplicationLabel(primary);
                incident.Interpretation = "Application-level crash activity centered on " + appLabel +
                    " (" + primary.Provider + " #" + primary.Id + "). These events identify the failing application or module; " +
                    "they are not evidence that Windows bug-checked or that hardware failed.";
            }

            AssessConfidence(draft, incident, opt, recurrence, appOnly, stopCode, hasDump, dumpFailed,
                hasCrashEvidence, crashEvidenceNoCode, bugEventCount, sameStopCount, restartCount,
                precursorCount, strongPrecursorCount, distinctStopCodes.Count);
            BuildLimits(draft, incident, opt, appOnly, stopCode, hasDump, dumpFailed,
                crashEvidenceNoCode, precursorCount, strongPrecursorCount);
            BuildEvidence(incident);
        }

        static int CompareTimelineEntries(IncidentTimelineEntry a, IncidentTimelineEntry b)
        {
            int byTime = EventFacts.LocalTime(a.Event).CompareTo(EventFacts.LocalTime(b.Event));
            if (byTime != 0) return byTime;
            int byRelation = RelationOrder(a.Relation).CompareTo(RelationOrder(b.Relation));
            if (byRelation != 0) return byRelation;
            return a.Event.Id.CompareTo(b.Event.Id);
        }

        static int RelationOrder(string relation)
        {
            if (relation == TimelineRelation.CrashEvidence) return 0;
            if (relation == TimelineRelation.Precursor) return 1;
            if (relation == TimelineRelation.Aftermath) return 2;
            return 3;
        }

        static List<IncidentTimelineEntry> LimitTimeline(List<IncidentTimelineEntry> entries, int max)
        {
            if (entries.Count <= max) return entries;
            List<IncidentTimelineEntry> mustKeep = new List<IncidentTimelineEntry>();
            List<IncidentTimelineEntry> optional = new List<IncidentTimelineEntry>();
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Relation == TimelineRelation.CrashEvidence) mustKeep.Add(entries[i]);
                else optional.Add(entries[i]);
            }
            optional.Sort(delegate(IncidentTimelineEntry a, IncidentTimelineEntry b) {
                int byDistance = Math.Abs(a.MinutesFromAnchor).CompareTo(Math.Abs(b.MinutesFromAnchor));
                if (byDistance != 0) return byDistance;
                return CompareTimelineEntries(a, b);
            });
            List<IncidentTimelineEntry> kept = new List<IncidentTimelineEntry>();
            kept.AddRange(mustKeep);
            for (int i = 0; i < optional.Count && kept.Count < max; i++) kept.Add(optional[i]);
            kept.Sort(CompareTimelineEntries);
            return kept;
        }

        static string Classify(DiagnosticEvent item, DiagnosticEvent primary, bool appOnly)
        {
            if (ReferenceEquals(item, primary)) return TimelineRelation.CrashEvidence;
            if (EventFacts.IsCrashEvidence(item)) return TimelineRelation.CrashEvidence;
            DateTime time = EventFacts.LocalTime(item);
            DateTime anchor = EventFacts.LocalTime(primary);
            int compare = time.CompareTo(anchor);
            if (EventFacts.IsRestartAnchor(item))
                return compare >= -2 ? TimelineRelation.CrashEvidence :
                    (IsStrongPrecursor(item) ? TimelineRelation.Precursor : TimelineRelation.Context);
            if (appOnly && EventFacts.IsAppCrashAnchor(item)) return TimelineRelation.CrashEvidence;
            if (EventFacts.IsAppCrashAnchor(item))
            {
                if (compare < 0) return TimelineRelation.Precursor;
                if (compare > 0) return TimelineRelation.Aftermath;
                return TimelineRelation.Context;
            }
            if (compare < 0)
                return IsStrongPrecursor(item) ? TimelineRelation.Precursor : TimelineRelation.Context;
            if (compare > 0) return TimelineRelation.Aftermath;
            return TimelineRelation.Context;
        }

        static bool IsStrongPrecursor(DiagnosticEvent item)
        {
            if (item == null) return false;
            string severity = EventSeverity.Effective(item);
            if (severity == EventSeverity.Critical || severity == EventSeverity.Error ||
                severity == EventSeverity.Warning) return true;
            string category = item.Category ?? "";
            return category == "Hardware" || category == "Storage" ||
                category == "Application Errors" || category == "Drivers & Services" ||
                category == "Blue Screens";
        }

        static string WhyText(IncidentTimelineEntry entry, DiagnosticEvent primary, bool appOnly)
        {
            DiagnosticEvent item = entry.Event;
            if (entry.Relation == TimelineRelation.CrashEvidence)
            {
                if (ReferenceEquals(item, primary))
                    return "Anchor event for this incident.";
                if (EventFacts.IsRestartAnchor(item))
                    return "Restart record corroborates the crash/restart inside the incident window.";
                if (EventFacts.IsAppCrashAnchor(item))
                    return appOnly ? "Application crash event in this cluster." :
                        "Application crash event included in the crash chain.";
                if (item.Id == 161)
                    return "Windows reported that a crash dump could not be created.";
                return "Crash evidence (bug check or dump) inside the incident window.";
            }
            string relative = RelativeText(entry.MinutesFromAnchor);
            if (entry.Relation == TimelineRelation.Precursor)
                return "Potential precursor: " + relative +
                    (entry.Correlation.Length > 0 && entry.Correlation != "anchor" ?
                        "; correlated by " + entry.Correlation : "") + ".";
            if (entry.Relation == TimelineRelation.Aftermath)
                return "Aftermath: " + relative +
                    (entry.Correlation.Length > 0 && entry.Correlation != "anchor" ?
                        "; correlated by " + entry.Correlation : "") + ".";
            return "Context event: " + relative + ".";
        }

        static string RelativeText(int minutes)
        {
            if (minutes == 0) return "at the same minute as the anchor";
            if (minutes < 0)
                return Math.Abs(minutes).ToString(CultureInfo.InvariantCulture) + " min before the anchor";
            return minutes.ToString(CultureInfo.InvariantCulture) + " min after the anchor";
        }

        static string EventDumpPath(DiagnosticEvent item)
        {
            if (item == null) return "";
            string path = (item.DumpPath ?? "").Trim();
            if (path.Length == 0 && !string.IsNullOrEmpty(item.Details))
            {
                path = EventLogImporter.FindField(item.Details, "Crash Dump File");
                if (path.Length == 0) path = EventLogImporter.FindField(item.Details, "Dump File");
                if (path.Length == 0) path = EventLogImporter.FindField(item.Details, "Dump Path");
                if (path.Length == 0) path = EventLogImporter.FindField(item.Details, "Dump file");
            }
            if (path.Length == 0) return "";
            bool looksLikePath = path.IndexOf(":\\", StringComparison.Ordinal) >= 0 ||
                path.StartsWith("\\\\", StringComparison.Ordinal) ||
                path.IndexOf("/", StringComparison.Ordinal) >= 0;
            if (!looksLikePath) return "";
            if (path.Length > 500) path = path.Substring(0, 500);
            return path;
        }

        static string ApplicationLabel(DiagnosticEvent item)
        {
            if (item == null) return "unknown application";
            string[] labels = { "Faulting application name", "Faulting application", "Application", "App Name", "App" };
            for (int i = 0; i < labels.Length; i++)
            {
                string value = EventLogImporter.FindField(item.Details, labels[i]);
                if (value.Length > 0)
                {
                    value = value.Split(',')[0].Trim();
                    if (value.Length > 100) value = value.Substring(0, 97) + "...";
                    return value;
                }
            }
            return string.IsNullOrEmpty(item.Provider) ? "unknown application" : item.Provider;
        }

        static void AssessConfidence(Draft draft, Incident incident, IncidentOptions opt,
            Dictionary<string, int> recurrence, bool appOnly, int stopCode, bool hasDump, bool dumpFailed,
            bool hasCrashEvidence, bool crashEvidenceNoCode, int bugEventCount, int sameStopCount,
            int restartCount, int precursorCount, int strongPrecursorCount, int distinctStopCodes)
        {
            incident.ConfidenceReasons.Clear();
            DiagnosticEvent primary = draft.Primary.Event;
            if (appOnly || (EventFacts.IsAppCrashAnchor(primary) && !hasCrashEvidence && restartCount == 0))
            {
                int appCount = 0;
                for (int i = 0; i < incident.Timeline.Count; i++)
                    if (EventFacts.IsAppCrashAnchor(incident.Timeline[i].Event)) appCount++;
                int recurrenceCount;
                recurrence.TryGetValue(EventSignature.GroupKey(primary), out recurrenceCount);
                if (recurrenceCount < 1) recurrenceCount = 1;
                if (recurrenceCount >= 3)
                {
                    incident.Confidence = "high";
                    AddReason(incident, "The same application-crash signature recurred " + recurrenceCount +
                        " times in the scan window.");
                }
                else if (recurrenceCount >= 2 || appCount >= 2 || strongPrecursorCount > 0)
                {
                    incident.Confidence = "medium";
                    if (recurrenceCount >= 2)
                        AddReason(incident, "The same application-crash signature recurred " + recurrenceCount +
                            " times in the scan window.");
                    if (appCount >= 2)
                        AddReason(incident, appCount + " application crash events were merged into this cluster.");
                    if (strongPrecursorCount > 0)
                        AddReason(incident, strongPrecursorCount + " warning/error precursor event(s) appeared in the window.");
                }
                else
                {
                    incident.Confidence = "low";
                    AddReason(incident, "A single application crash event was found without a repeating signature or corroborating crash records.");
                }
                if (appCount == 1) AddReason(incident, "Only one application crash event is in the cluster.");
                return;
            }

            if (stopCode != 0)
            {
                int corroborations = 0;
                if (hasDump)
                {
                    corroborations++;
                    AddReason(incident, "A crash dump or dump path was recorded for this stop code.");
                }
                if (restartCount > 0)
                {
                    corroborations++;
                    AddReason(incident, "A restart record (Kernel-Power 41 / EventLog 6008) corroborates the unclean restart.");
                }
                if (sameStopCount >= 2)
                {
                    corroborations++;
                    AddReason(incident, sameStopCount + " events independently record stop code " + incident.StopCode + ".");
                }
                if (corroborations >= 2)
                {
                    incident.Confidence = "high";
                }
                else if (corroborations == 1 && strongPrecursorCount > 0)
                {
                    incident.Confidence = "high";
                    AddReason(incident, strongPrecursorCount + " warning/error precursor event(s) appear in the window.");
                }
                else
                {
                    incident.Confidence = "medium";
                    if (corroborations == 0)
                        AddReason(incident, "The stop code is direct crash evidence, but no dump, restart corroboration, or second stop-code record was available.");
                    else
                        AddReason(incident, "One corroborating source is present, but the evidence is not complete enough for high confidence.");
                }
                if (strongPrecursorCount > 0 && corroborations >= 2)
                    AddReason(incident, strongPrecursorCount + " warning/error precursor event(s) appear before the anchor.");
                if (distinctStopCodes > 1)
                {
                    if (incident.Confidence == "high") incident.Confidence = "medium";
                    AddReason(incident, distinctStopCodes + " different stop codes were recorded in this incident window; the events may represent more than one failure.");
                }
                if (incident.ConfidenceReasons.Count == 0)
                    AddReason(incident, "Stop code " + incident.StopCode + " was recorded in the anchor event.");
                return;
            }

            if (crashEvidenceNoCode)
            {
                if (restartCount > 0 || strongPrecursorCount > 0)
                {
                    incident.Confidence = "medium";
                    AddReason(incident, "Crash evidence exists, but no stop code was readable; " +
                        (restartCount > 0 ? "a restart record corroborates the crash." : "only nearby warning/error events add context."));
                }
                else
                {
                    incident.Confidence = "low";
                    AddReason(incident, "Crash evidence exists, but no stop code, restart record, or strong precursor was available.");
                }
                if (dumpFailed && !hasDump)
                    AddReason(incident, "Windows reported a dump-write failure, so the dump itself is missing.");
                return;
            }

            // Restart-only anchor (Kernel-Power 41 / EventLog 6008).
            incident.Confidence = strongPrecursorCount > 0 ? "medium" : "low";
            AddReason(incident, "No stop code or crash-dump evidence was recorded; the incident is anchored by the unexpected-restart record.");
            if (strongPrecursorCount > 0)
                AddReason(incident, strongPrecursorCount + " warning/error precursor event(s) in the " +
                    opt.BeforeMinutes + "-minute window give partial support.");
            else
                AddReason(incident, "No warning/error precursor events were found in the " +
                    opt.BeforeMinutes + "-minute window.");
        }

        static void AddReason(Incident incident, string reason)
        {
            if (string.IsNullOrEmpty(reason)) return;
            for (int i = 0; i < incident.ConfidenceReasons.Count; i++)
                if (string.Equals(incident.ConfidenceReasons[i], reason, StringComparison.OrdinalIgnoreCase)) return;
            incident.ConfidenceReasons.Add(reason);
        }

        static void BuildLimits(Draft draft, Incident incident, IncidentOptions opt, bool appOnly,
            int stopCode, bool hasDump, bool dumpFailed, bool crashEvidenceNoCode,
            int precursorCount, int strongPrecursorCount)
        {
            incident.Limits.Clear();
            if (appOnly || incident.Kind == "application-crash")
            {
                incident.Limits.Add("Application crash events identify an application/module failure; they do not by themselves show that Windows bug-checked or that hardware failed.");
                if (precursorCount == 0)
                    incident.Limits.Add("No precursor events appeared in the " + opt.BeforeMinutes + " minutes before the anchor.");
                incident.Limits.Add("Timeline proximity is correlation, not proof that an application caused a restart or blue screen.");
                return;
            }
            if (stopCode != 0)
                incident.Limits.Add("The stop code names a failure class; it does not by itself identify the faulty driver or device.");
            else if (crashEvidenceNoCode)
                incident.Limits.Add("No readable stop code was recorded with the crash evidence.");
            else
                incident.Limits.Add("No stop code or crash-dump evidence was recorded; the restart record alone cannot identify a faulty component.");
            if (!hasDump)
            {
                if (dumpFailed)
                    incident.Limits.Add("Windows reported that a crash dump could not be created (Event 161); dump evidence is missing.");
                else
                    incident.Limits.Add("No matching crash dump file was found in the scan.");
            }
            else
            {
                incident.Limits.Add("Crash-dump inspection reads headers only; use WinDbg !analyze -v for driver/stack analysis.");
            }
            if (precursorCount == 0)
                incident.Limits.Add("No precursor events were found in the " + opt.BeforeMinutes +
                    " minutes before the anchor (or they were unavailable in the selected scan/channels).");
            else if (strongPrecursorCount == 0)
                incident.Limits.Add("Precursor events in the window are informational/context only; none is a warning or error.");
            incident.Limits.Add("Timeline proximity shows correlation, not proof of cause; confirm with the dump, driver names, and recent changes.");
            if (incident.Confidence == "low")
                incident.Limits.Add("Low confidence: important corroborating evidence (stop code, dump, restart record, or strong precursor) is missing.");
            else if (incident.Confidence == "medium")
                incident.Limits.Add("Medium confidence: the incident is supported by partial evidence, but at least one corroborating source is missing.");
        }

        static void BuildEvidence(Incident incident)
        {
            List<IncidentTimelineEntry> candidates = new List<IncidentTimelineEntry>();
            for (int i = 0; i < incident.Timeline.Count; i++)
            {
                IncidentTimelineEntry entry = incident.Timeline[i];
                if (entry.Relation == TimelineRelation.CrashEvidence ||
                    entry.Relation == TimelineRelation.Precursor)
                    candidates.Add(entry);
            }
            candidates.Sort(delegate(IncidentTimelineEntry a, IncidentTimelineEntry b) {
                int byRank = EvidenceRank(a).CompareTo(EvidenceRank(b));
                if (byRank != 0) return byRank;
                int byDistance = Math.Abs(a.MinutesFromAnchor).CompareTo(Math.Abs(b.MinutesFromAnchor));
                if (byDistance != 0) return byDistance;
                return CompareTimelineEntries(a, b);
            });
            for (int i = 0; i < candidates.Count && i < MaxEvidenceEntries; i++)
                incident.Evidence.Add(candidates[i]);
        }

        static int EvidenceRank(IncidentTimelineEntry entry)
        {
            if (entry.Relation == TimelineRelation.CrashEvidence) return 0;
            if (string.Equals(entry.Correlation, "correlation ID", StringComparison.OrdinalIgnoreCase)) return 1;
            if (string.Equals(entry.Correlation, "same signature", StringComparison.OrdinalIgnoreCase)) return 2;
            return 3;
        }

        static string OverallConfidence(List<Incident> incidents)
        {
            if (incidents == null || incidents.Count == 0) return "insufficient";
            string best = "low";
            for (int i = 0; i < incidents.Count; i++)
            {
                if (incidents[i].Confidence == "high") return "high";
                if (incidents[i].Confidence == "medium") best = "medium";
            }
            return best;
        }

        public static Incident FindForEvent(IncidentBuildResult result, DiagnosticEvent item)
        {
            if (result == null || item == null) return null;
            for (int i = 0; i < result.Incidents.Count; i++)
            {
                Incident incident = result.Incidents[i];
                for (int j = 0; j < incident.Timeline.Count; j++)
                    if (Object.ReferenceEquals(incident.Timeline[j].Event, item)) return incident;
            }
            return null;
        }

        public static Incident FindForGroup(IncidentBuildResult result, EventGroup group)
        {
            if (result == null || group == null) return null;
            for (int g = 0; g < group.Events.Count; g++)
            {
                Incident incident = FindForEvent(result, group.Events[g]);
                if (incident != null) return incident;
            }
            return null;
        }

        public static string ConfidenceDisplay(string confidence)
        {
            if (string.IsNullOrEmpty(confidence)) return "Insufficient";
            return char.ToUpperInvariant(confidence[0]) + confidence.Substring(1);
        }

        public static string BuildPaneTimeline(Incident incident, DiagnosticEvent focus)
        {
            if (incident == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(incident.Title + "  ·  Confidence: " + ConfidenceDisplay(incident.Confidence));
            sb.AppendLine("Anchor: " + EventFacts.FormatLocal(incident.AnchorTime) + " (" +
                EventFacts.FormatUtc(incident.AnchorTimeUtc) + ")");
            if (!string.IsNullOrEmpty(incident.StopCode))
                sb.AppendLine("Stop code: " + incident.StopCode +
                    (string.IsNullOrEmpty(incident.StopCodeName) ? "" : " (" + incident.StopCodeName + ")"));
            sb.AppendLine("Dump file: " + (string.IsNullOrEmpty(incident.DumpPath) ? "none found in scan" : incident.DumpPath));
            sb.AppendLine("Interpretation: " + incident.Interpretation);
            sb.AppendLine("Timeline:");
            for (int i = 0; i < incident.Timeline.Count; i++)
            {
                IncidentTimelineEntry entry = incident.Timeline[i];
                string marker = focus != null && Object.ReferenceEquals(entry.Event, focus) ? ">> " : "   ";
                sb.AppendLine(marker + "[" + entry.Relation + "] " + Guidance.FormatDate(EventFacts.LocalTime(entry.Event), false) +
                    " · " + entry.Event.Title + " · " + entry.Event.Provider + " #" + entry.Event.Id +
                    " · " + entry.Why +
                    (entry.Recurring ? " · same signature x" + entry.RecurrenceCount : ""));
            }
            if (incident.RecurringPrecursors.Count > 0)
            {
                sb.AppendLine("Recurring precursors:");
                for (int i = 0; i < incident.RecurringPrecursors.Count; i++)
                    sb.AppendLine("  - " + incident.RecurringPrecursors[i]);
            }
            if (incident.ConfidenceReasons.Count > 0)
                sb.AppendLine("Confidence basis: " + string.Join(" ", incident.ConfidenceReasons.ToArray()));
            if (incident.Limits.Count > 0)
            {
                sb.AppendLine("Limits / missing evidence:");
                for (int i = 0; i < incident.Limits.Count; i++)
                    sb.AppendLine("  - " + incident.Limits[i]);
            }
            return sb.ToString().TrimEnd();
        }

        public static string FormatEntryLine(IncidentTimelineEntry entry, bool includeUtc)
        {
            if (entry == null || entry.Event == null) return "";
            DiagnosticEvent ev = entry.Event;
            StringBuilder sb = new StringBuilder();
            sb.Append("[").Append(entry.Relation).Append("] ");
            sb.Append(EventFacts.FormatLocal(EventFacts.LocalTime(ev)));
            if (includeUtc) sb.Append(" (").Append(EventFacts.FormatUtc(EventFacts.UtcTime(ev))).Append(")");
            sb.Append(" - ").Append(ev.Title).Append(" | ").Append(ev.Provider);
            sb.Append(ev.Log == "Dump" ? " (crash dump)" : " #" + ev.Id.ToString(CultureInfo.InvariantCulture));
            sb.Append(" | ").Append(entry.Why);
            if (entry.Recurring) sb.Append(" | same signature x").Append(entry.RecurrenceCount);
            return sb.ToString();
        }
    }
}
