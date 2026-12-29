using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace NiasDiagnostic
{
    // Best-effort provider-metadata message formatting for imported events that
    // have no <RenderingInfo><Message>. It asks the local Windows Event Log API
    // (wevtapi.dll) to format the provider's message for the event ID using the
    // event's insertion values. When the provider uses manifest message IDs that
    // differ from the event ID, or the provider is unavailable, this returns false
    // and the importer falls back to the positional labelled fallback message.
    // No network access is involved.
    public static class ProviderMessageFormatter
    {
        const int EvtFormatMessageId = 8;
        const int ErrorInsufficientBuffer = 122;

        [StructLayout(LayoutKind.Explicit, Size = 16)]
        struct EvtVariant
        {
            [FieldOffset(0)] public IntPtr StringVal;
            [FieldOffset(8)] public int Count;
            [FieldOffset(12)] public int Type;
        }

        [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr EvtOpenPublisherMetadata(IntPtr session, string publisherIdentity,
            string logFilePath, int locale, int flags);

        [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool EvtFormatMessage(IntPtr publisherMetadata, IntPtr evtHandle,
            int messageId, int valueCount, IntPtr values, int flags, int bufferSize,
            StringBuilder buffer, out int bufferUsed);

        [DllImport("wevtapi.dll")]
        static extern bool EvtClose(IntPtr handle);

        static readonly object Gate = new object();
        static readonly Dictionary<string, IntPtr> Handles =
            new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, bool> Failed =
            new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        static IntPtr GetPublisher(string provider)
        {
            if (string.IsNullOrEmpty(provider)) return IntPtr.Zero;
            lock (Gate)
            {
                bool failed;
                if (Failed.TryGetValue(provider, out failed)) return IntPtr.Zero;
                IntPtr handle;
                if (Handles.TryGetValue(provider, out handle)) return handle;
                try
                {
                    handle = EvtOpenPublisherMetadata(IntPtr.Zero, provider, null, 0, 0);
                }
                catch
                {
                    handle = IntPtr.Zero;
                }
                if (handle == IntPtr.Zero)
                {
                    Failed[provider] = true;
                    return IntPtr.Zero;
                }
                Handles[provider] = handle;
                return handle;
            }
        }

        public static bool TryFormat(string provider, int eventId, IList<string> values, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(provider) || eventId <= 0) return false;
            IntPtr publisher = GetPublisher(provider);
            if (publisher == IntPtr.Zero) return false;

            int count = values == null ? 0 : Math.Min(values.Count, 32);
            int variantSize = Marshal.SizeOf(typeof(EvtVariant));
            IntPtr variantBuffer = IntPtr.Zero;
            List<IntPtr> strings = new List<IntPtr>();
            try
            {
                if (count > 0)
                {
                    variantBuffer = Marshal.AllocHGlobal(variantSize * count);
                    for (int i = 0; i < count; i++)
                    {
                        string value = values[i] ?? "";
                        if (value.Length > 4096) value = value.Substring(0, 4096);
                        IntPtr text = Marshal.StringToHGlobalUni(value);
                        strings.Add(text);
                        EvtVariant variant = new EvtVariant {
                            StringVal = text, Count = 0, Type = 1 // EvtVarTypeString
                        };
                        Marshal.StructureToPtr(variant, new IntPtr(variantBuffer.ToInt64() + variantSize * i), false);
                    }
                }

                int needed = 0;
                try
                {
                    EvtFormatMessage(publisher, IntPtr.Zero, eventId, count,
                        variantBuffer, EvtFormatMessageId, 0, null, out needed);
                }
                catch
                {
                    return false;
                }
                if (needed <= 0) return false;
                if (needed > 1024 * 1024) return false;
                StringBuilder buffer = new StringBuilder(needed + 1);
                int used;
                if (!EvtFormatMessage(publisher, IntPtr.Zero, eventId, count,
                    variantBuffer, EvtFormatMessageId, buffer.Capacity, buffer, out used))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ErrorInsufficientBuffer || used <= 0) return false;
                    buffer = new StringBuilder(used + 1);
                    if (!EvtFormatMessage(publisher, IntPtr.Zero, eventId, count,
                        variantBuffer, EvtFormatMessageId, buffer.Capacity, buffer, out used))
                        return false;
                }
                string textValue = buffer.ToString().Trim();
                if (textValue.Length == 0) return false;
                message = textValue;
                return true;
            }
            catch
            {
                message = "";
                return false;
            }
            finally
            {
                for (int i = 0; i < strings.Count; i++)
                    if (strings[i] != IntPtr.Zero) Marshal.FreeHGlobal(strings[i]);
                if (variantBuffer != IntPtr.Zero) Marshal.FreeHGlobal(variantBuffer);
            }
        }
    }
}
