using System;
using System.Collections.Generic;
using System.Text;

namespace NiasDiagnostic
{
    public enum EventSearchMode
    {
        Words = 0,
        Substring = 1
    }

    // In-app event search. "Words" requires every whitespace-separated term as a
    // whole word (case-insensitive); "Substring" matches the query as a phrase.
    public static class EventSearch
    {
        public static bool Matches(DiagnosticEvent item, string query, EventSearchMode mode)
        {
            if (item == null) return false;
            string trimmed = (query ?? "").Trim();
            if (trimmed.Length == 0) return true;
            string text = SearchableText(item);
            if (mode == EventSearchMode.Substring)
                return text.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0;

            string[] terms = trimmed.Split(new char[] { ' ', '\t', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < terms.Length; i++)
                if (!ContainsWord(text, terms[i])) return false;
            return terms.Length > 0;
        }

        public static bool Matches(DiagnosticEvent item, string query, bool substringMode)
        {
            return Matches(item, query, substringMode ? EventSearchMode.Substring : EventSearchMode.Words);
        }

        public static string SearchableText(DiagnosticEvent item)
        {
            if (item == null) return "";
            StringBuilder sb = new StringBuilder();
            Append(sb, item.Title);
            Append(sb, item.Category);
            Append(sb, item.Provider);
            Append(sb, item.Log);
            Append(sb, "event " + item.Id);
            Append(sb, item.Level);
            Append(sb, EventSeverity.Effective(item));
            Append(sb, item.Message);
            Append(sb, item.Details);
            Append(sb, item.DumpPath);
            Append(sb, item.Computer);
            if (item.RecordId > 0) Append(sb, "record " + item.RecordId);
            if (item.BugCheck != 0) Append(sb, Scanner.FormatCode(item.BugCheck));
            if (item.StructuredFields != null)
            {
                for (int i = 0; i < item.StructuredFields.Count; i++)
                {
                    Append(sb, item.StructuredFields[i].Name);
                    Append(sb, item.StructuredFields[i].Value);
                }
            }
            if (item.Data != null)
                for (int i = 0; i < item.Data.Count; i++) Append(sb, item.Data[i]);
            if (!string.IsNullOrEmpty(item.RoutineReason))
            {
                Append(sb, item.RoutineReasonCode);
                Append(sb, item.RoutineReason);
            }
            return sb.ToString();
        }

        static void Append(StringBuilder sb, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(value);
        }

        static bool ContainsWord(string text, string term)
        {
            if (string.IsNullOrEmpty(term)) return true;
            int start = 0;
            while (start <= text.Length - term.Length)
            {
                int index = text.IndexOf(term, start, StringComparison.OrdinalIgnoreCase);
                if (index < 0) return false;
                bool leftOk = index == 0 || !IsWordChar(text[index - 1]) || !IsWordChar(term[0]);
                int end = index + term.Length;
                bool rightOk = end >= text.Length || !IsWordChar(text[end]) || !IsWordChar(term[term.Length - 1]);
                if (leftOk && rightOk) return true;
                start = index + 1;
            }
            return false;
        }

        static bool IsWordChar(char c)
        {
            return char.IsLetterOrDigit(c) || c == '_';
        }
    }
}
