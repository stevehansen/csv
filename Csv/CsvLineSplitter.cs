using System;

#if NET8_0_OR_GREATER
using MemoryText = System.ReadOnlyMemory<char>;
using SpanText = System.ReadOnlySpan<char>;
#else
using MemoryText = System.String;
using SpanText = System.String;
#endif

namespace Csv
{
    /// <summary>
    /// Splits a single record's text (multiline handling is done independently) into its fields
    /// </summary>
    internal sealed class CsvLineSplitter
    {
        private readonly char separator;

        private CsvLineSplitter(char separator)
        {
            this.separator = separator;
        }

        public static CsvLineSplitter Get(CsvOptions options) => new CsvLineSplitter(options.Separator);

        public static bool IsUnterminatedQuotedValue(SpanText value, CsvOptions options)
        {
            var scanner = new RecordScanner(options);
            scanner.Feed(value);
            return scanner.IsInsideQuotes;
        }

        // Matches the whitespace string.Trim removes, so TrimData treats a field the same way when
        // deciding whether a quote opens it and when trimming the value afterwards.
        private static bool IsWhitespace(char ch) => char.IsWhiteSpace(ch);

        /// <summary>
        /// Tracks whether a record, fed to it in pieces, ends inside a quoted value — that is, whether
        /// the next physical line continues it. It applies the same quoting rules as <see cref="Split"/>
        /// and keeps its state between pieces, so a record of n characters is scanned in O(n) however
        /// many lines it spans.
        /// </summary>
        internal struct RecordScanner
        {
            private readonly char separator;
            private readonly bool allowQuotes;
            private readonly bool allowSingleQuote;
            private readonly bool allowBackslashEscape;
            private readonly bool trimData;

            private bool inQuotes;
            private char quoteChar;
            private bool fieldHasContent; // a quote can no longer open the current field
            private bool pendingQuote;    // inside quotes, saw quoteChar: an escape if the next char is quoteChar too
            private bool pendingBackslash; // inside quotes, saw '\': the next char is escaped if it is quoteChar or '\'

            public RecordScanner(CsvOptions options)
            {
                separator = options.Separator;
                allowQuotes = options.AllowEnclosedFieldValues;
                allowSingleQuote = allowQuotes && options.AllowSingleQuoteToEncloseFieldValues;
                allowBackslashEscape = options.AllowBackSlashToEscapeQuote;
                trimData = options.TrimData;
                inQuotes = false;
                quoteChar = '\0';
                fieldHasContent = false;
                pendingQuote = false;
                pendingBackslash = false;
            }

            public bool IsInsideQuotes => inQuotes && !pendingQuote;

            public void Feed(SpanText text)
            {
                for (var i = 0; i < text.Length; i++)
                {
                    var ch = text[i];

                    if (pendingBackslash)
                    {
                        pendingBackslash = false;
                        if (ch == quoteChar || ch == '\\')
                            continue;
                    }

                    if (pendingQuote)
                    {
                        pendingQuote = false;
                        if (ch == quoteChar)
                            continue; // "" is an escaped quote

                        inQuotes = false;
                        fieldHasContent = true;
                    }

                    if (inQuotes)
                    {
                        if (ch == quoteChar)
                            pendingQuote = true;
                        else if (allowBackslashEscape && ch == '\\')
                            pendingBackslash = true;
                    }
                    else if (ch == separator)
                        fieldHasContent = false;
                    else if (!fieldHasContent && allowQuotes && (ch == '"' || (allowSingleQuote && ch == '\'')))
                    {
                        inQuotes = true;
                        quoteChar = ch;
                    }
                    else if (!trimData || !IsWhitespace(ch))
                        fieldHasContent = true;
                }
            }
        }

        // With backslash escaping on, \" is an escaped quote and \\ an escaped backslash
        // (so the quote in \\" closes the field).
        private static bool IsBackslashEscape(SpanText span, int i, char quoteChar, bool allowBackslashEscape)
            => allowBackslashEscape && span[i] == '\\' && i + 1 < span.Length && (span[i + 1] == quoteChar || span[i + 1] == '\\');

        /// <summary>
        /// Splits <paramref name="line"/> into an exactly-sized array the caller owns (and may mutate).
        /// <paramref name="initialCapacity"/> is the expected field count; when it is right the split allocates once.
        /// </summary>
        public MemoryText[] Split(MemoryText line, CsvOptions options, int? initialCapacity = null)
        {
#if NET8_0_OR_GREATER
            var span = line.Span;
#else
            var span = line;
#endif

            var allowQuotes = options.AllowEnclosedFieldValues;
            var allowSingleQuote = allowQuotes && options.AllowSingleQuoteToEncloseFieldValues;
            var allowBackslashEscape = options.AllowBackSlashToEscapeQuote;
            var trimData = options.TrimData;

            var values = new MemoryText[initialCapacity > 0 ? initialCapacity.Value : 8];
            var count = 0;
            var start = 0;
            var inQuotes = false;
            char quoteChar = '\0';
            // A quote opens a field only at its start or, with TrimData, after leading whitespace.
            // Once the field has other content no later quote can open it; checkedUpTo remembers how
            // far the leading whitespace was already verified, so each field is scanned only once.
            var fieldHasContent = false;
            var checkedUpTo = 0;

            var i = 0;
            while (i < span.Length)
            {
                if (inQuotes)
                {
#if NET8_0_OR_GREATER
                    // Jump straight to the next char that can end or escape the quoted value
                    var next = allowBackslashEscape ? span.Slice(i).IndexOfAny(quoteChar, '\\') : span.Slice(i).IndexOf(quoteChar);
                    if (next < 0)
                        break;
                    i += next;
#endif
                    var ch = span[i];
                    if (IsBackslashEscape(span, i, quoteChar, allowBackslashEscape))
                        i += 2; // skip escaped quote or backslash
                    else if (ch == quoteChar && i + 1 < span.Length && span[i + 1] == quoteChar)
                        i += 2; // escaped quote
                    else
                    {
                        if (ch == quoteChar)
                        {
                            inQuotes = false;
                            fieldHasContent = true;
                        }
                        i++;
                    }
                }
                else
                {
#if NET8_0_OR_GREATER
                    // Jump straight to the next char that can end a field or open a quoted value
                    var rest = span.Slice(i);
                    var next = !allowQuotes ? rest.IndexOf(separator)
                        : allowSingleQuote ? rest.IndexOfAny(separator, '"', '\'')
                        : rest.IndexOfAny(separator, '"');
                    if (next < 0)
                        break;
                    i += next;
#endif
                    var ch = span[i];
                    if (ch == separator)
                    {
                        if (count == values.Length)
                            Array.Resize(ref values, values.Length * 2);
#if NET8_0_OR_GREATER
                        values[count++] = line.Slice(start, i - start);
#else
                        values[count++] = line.Substring(start, i - start);
#endif
                        start = i + 1;
                        fieldHasContent = false;
                        checkedUpTo = start;
                    }
                    else if (allowQuotes && (ch == '"' || (allowSingleQuote && ch == '\'')) && !fieldHasContent)
                    {
                        for (; checkedUpTo < i && !fieldHasContent; checkedUpTo++)
                            fieldHasContent = !trimData || !IsWhitespace(span[checkedUpTo]);

                        if (!fieldHasContent)
                        {
                            inQuotes = true;
                            quoteChar = ch;
                        }
                    }

                    i++;
                }
            }

            if (count + 1 != values.Length)
                Array.Resize(ref values, count + 1);
#if NET8_0_OR_GREATER
            values[count] = line.Slice(start);
#else
            values[count] = line.Substring(start);
#endif
            return values;
        }
    }
}