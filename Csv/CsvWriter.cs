using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

#if NET8_0_OR_GREATER
using System.Buffers;
using MemoryText = System.ReadOnlyMemory<char>;
using SpanText = System.ReadOnlySpan<char>;
#else
using MemoryText = System.String;
using SpanText = System.String;
#endif

namespace Csv
{
    /// <summary>
    /// Helper class to write csv (comma separated values) data.
    /// </summary>
    public static class CsvWriter
    {
#if NET8_0_OR_GREATER
        // The separator is per-call so it can't be baked into a single cached SearchValues.
        // Keep the fixed quote-trigger chars cached and check the separator with a separate Contains.
        // Without this caching, MemoryExtensions.IndexOfAny(ReadOnlySpan, ReadOnlySpan)/char[]
        // builds a fresh SearchValues<char> on the heap every call.
        private static readonly SearchValues<char> QuoteTriggerChars = SearchValues.Create("'\n\r");
#else
        // RFC 4180: a field must be quoted when it contains a quote, the separator, CR, or LF.
        // Kept as a shared array (scanned alongside a separate separator check) so WriteLine
        // doesn't allocate a per-row char[] on the netstandard2.0 path. NET8+ uses the
        // vectorized SearchValues above instead.
        private static readonly char[] QuoteTriggerCharsArray = { '\'', '\n', '\r' };
#endif

        // CsvReader skips rows that are empty or start with '#' by default (CsvOptions.SkipRow). Quoting such a
        // first cell (a '#' value, or the empty value of a one-column row) keeps the row when it is read back.
        internal static bool MustQuoteForReader(SpanText cell, int index, int columnCount)
            => index == 0 && (cell.Length > 0 ? cell[0] == '#' : columnCount == 1);

        /// <summary>
        /// Writes the lines to the writer without headers. Column count is determined from the first data line.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static void Write(TextWriter writer, IEnumerable<string[]> lines, char separator = ',') =>
            Write(writer, null, lines, separator, skipHeaderRow: true);

        /// <summary>
        /// Writes the lines to the writer.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static void Write(TextWriter writer, string[]? headers, IEnumerable<string[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            if (writer == null)
                throw new ArgumentNullException(nameof(writer));
            if (headers == null && !skipHeaderRow)
                throw new ArgumentNullException(nameof(headers));
            if (lines == null)
                throw new ArgumentNullException(nameof(lines));

            if (!skipHeaderRow)
            {
                WriteLine(writer, headers!, headers!.Length, separator);
            }

            using var lineEnumerator = lines.GetEnumerator();
            if (!lineEnumerator.MoveNext())
                return;
            var columnCount = headers?.Length ?? lineEnumerator.Current.Length;
            WriteLine(writer, lineEnumerator.Current, columnCount, separator);
            while (lineEnumerator.MoveNext())
                WriteLine(writer, lineEnumerator.Current, columnCount, separator);
        }

        /// <summary>
        /// Writes the lines without headers and returns the result. Column count is determined from the first data line.
        /// </summary>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static string WriteToText(IEnumerable<string[]> lines, char separator = ',') =>
            WriteToText(null, lines, separator, skipHeaderRow: true);

        /// <summary>
        /// Writes the lines and return the result.
        /// </summary>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static string WriteToText(string[]? headers, IEnumerable<string[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            using (var writer = new StringWriter())
            {
                Write(writer, headers, lines, separator, skipHeaderRow);

                return writer.ToString();
            }
        }

#if NET8_0_OR_GREATER

        /// <summary>
        /// Writes the lines to the writer without headers using memory-efficient ReadOnlyMemory&lt;char&gt; arrays. Column count is determined from the first data line.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static void Write(TextWriter writer, IEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',') =>
            Write(writer, null, lines, separator, skipHeaderRow: true);

        /// <summary>
        /// Writes the lines to the writer using memory-efficient ReadOnlyMemory&lt;char&gt; arrays.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static void Write(TextWriter writer, ReadOnlyMemory<char>[]? headers, IEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            if (writer == null)
                throw new ArgumentNullException(nameof(writer));
            if (headers == null && !skipHeaderRow)
                throw new ArgumentNullException(nameof(headers));
            if (lines == null)
                throw new ArgumentNullException(nameof(lines));

            if (!skipHeaderRow)
            {
                WriteLineMemory(writer, headers!, headers!.Length, separator);
            }

            using var lineEnumerator = lines.GetEnumerator();
            if (!lineEnumerator.MoveNext())
                return;
            var columnCount = headers?.Length ?? lineEnumerator.Current.Length;
            WriteLineMemory(writer, lineEnumerator.Current, columnCount, separator);
            while (lineEnumerator.MoveNext())
                WriteLineMemory(writer, lineEnumerator.Current, columnCount, separator);
        }

        /// <summary>
        /// Writes the lines to the writer using memory-efficient ReadOnlySpan&lt;char&gt; headers.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be empty if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static void Write(TextWriter writer, ReadOnlySpan<ReadOnlyMemory<char>> headers, IEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            if (writer == null)
                throw new ArgumentNullException(nameof(writer));
            if (headers.Length == 0 && !skipHeaderRow)
                throw new ArgumentException("Headers cannot be empty when skipHeaderRow is false.", nameof(headers));
            if (lines == null)
                throw new ArgumentNullException(nameof(lines));

            if (!skipHeaderRow)
            {
                WriteLineMemorySpan(writer, headers, headers.Length, separator);
            }

            using var lineEnumerator = lines.GetEnumerator();
            if (!lineEnumerator.MoveNext())
                return;
            var columnCount = headers.Length > 0 ? headers.Length : lineEnumerator.Current.Length;
            WriteLineMemory(writer, lineEnumerator.Current, columnCount, separator);
            while (lineEnumerator.MoveNext())
                WriteLineMemory(writer, lineEnumerator.Current, columnCount, separator);
        }

        /// <summary>
        /// Writes the lines without headers and returns the result using memory-efficient operations. Column count is determined from the first data line.
        /// </summary>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static string WriteToText(IEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',') =>
            WriteToText(null, lines, separator, skipHeaderRow: true);

        /// <summary>
        /// Writes the lines and return the result using memory-efficient operations.
        /// </summary>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static string WriteToText(ReadOnlyMemory<char>[]? headers, IEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            using (var writer = new StringWriter())
            {
                Write(writer, headers, lines, separator, skipHeaderRow);
                return writer.ToString();
            }
        }

        /// <summary>
        /// High-performance buffer-based writing with pre-allocated destination buffer.
        /// </summary>
        /// <param name="buffer">The destination buffer to write to.</param>
        /// <param name="headers">The headers for the CSV.</param>
        /// <param name="lines">The data lines to write.</param>
        /// <param name="separator">The separator to use between columns.</param>
        /// <param name="written">The number of characters written to the buffer.</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        /// <returns>True if all data was written successfully, false if buffer was too small.</returns>
        public static bool WriteToBuffer(Span<char> buffer, ReadOnlySpan<ReadOnlyMemory<char>> headers, ReadOnlySpan<ReadOnlyMemory<char>[]> lines, char separator, out int written, bool skipHeaderRow = false)
        {
            written = 0;
            var pos = 0;

            if (!skipHeaderRow && headers.Length > 0)
            {
                if (!WriteLineToBuffer(buffer.Slice(pos), headers, headers.Length, separator, out var lineWritten))
                    return false;
                pos += lineWritten;
            }

            // Like Write: every row has the header's column count (or the first row's when there are no headers)
            var columnCount = headers.Length > 0 ? headers.Length : lines.Length > 0 ? lines[0].Length : 0;
            foreach (var line in lines)
            {
                if (pos >= buffer.Length)
                    return false;
                
                if (!WriteLineToBuffer(buffer.Slice(pos), line.AsSpan(), columnCount, separator, out var lineWritten))
                    return false;
                pos += lineWritten;
            }

            written = pos;
            return true;
        }

#endif

        /// <summary>
        /// Asynchronously writes the lines to the writer without headers. Column count is determined from the first data line.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static Task WriteAsync(TextWriter writer, IEnumerable<string[]> lines, char separator = ',', CancellationToken cancellationToken = default) =>
            WriteAsync(writer, null, lines, separator, skipHeaderRow: true, cancellationToken);

        /// <summary>
        /// Asynchronously writes the lines to the writer.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static async Task WriteAsync(TextWriter writer, string[]? headers, IEnumerable<string[]> lines, char separator = ',', bool skipHeaderRow = false,
            CancellationToken cancellationToken = default)
        {
            if (writer == null)
                throw new ArgumentNullException(nameof(writer));
            if (headers == null && !skipHeaderRow)
                throw new ArgumentNullException(nameof(headers));
            if (lines == null)
                throw new ArgumentNullException(nameof(lines));

            if (!skipHeaderRow)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await WriteLineAsync(writer, headers!, headers!.Length, separator).ConfigureAwait(false);
            }

            int? columnCount = headers?.Length;
            foreach (var line in lines)
            {
                cancellationToken.ThrowIfCancellationRequested();
                columnCount ??= line.Length;
                await WriteLineAsync(writer, line, columnCount.Value, separator).ConfigureAwait(false);
            }
        }

#if NET8_0_OR_GREATER

        /// <summary>
        /// Asynchronously writes the lines to the writer without headers. Column count is determined from the first data line.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static Task WriteAsync(TextWriter writer, IAsyncEnumerable<string[]> lines, char separator = ',') =>
            WriteAsync(writer, null, lines, separator, skipHeaderRow: true, CancellationToken.None);

        /// <summary>
        /// Writes the lines to the writer.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static async Task WriteAsync(TextWriter writer, string[]? headers, IAsyncEnumerable<string[]> lines, char separator = ',', bool skipHeaderRow = false) =>
            await WriteAsync(writer, headers, lines, separator, skipHeaderRow, CancellationToken.None);

        /// <summary>
        /// Writes the lines to the writer.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static async Task WriteAsync(TextWriter writer, string[]? headers, IAsyncEnumerable<string[]> lines, char separator = ',', bool skipHeaderRow = false,
            CancellationToken cancellationToken = default)
        {
            if (writer == null)
                throw new ArgumentNullException(nameof(writer));
            if (headers == null && !skipHeaderRow)
                throw new ArgumentNullException(nameof(headers));
            if (lines == null)
                throw new ArgumentNullException(nameof(lines));

            if (!skipHeaderRow)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await WriteLineAsync(writer, headers!, headers!.Length, separator).ConfigureAwait(false);
            }

            int? columnCount = headers?.Length;
            await foreach (var line in lines.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                columnCount ??= line.Length;
                await WriteLineAsync(writer, line, columnCount.Value, separator).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Asynchronously writes the lines without headers and returns the result. Column count is determined from the first data line.
        /// </summary>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static Task<string> WriteToTextAsync(IAsyncEnumerable<string[]> lines, char separator = ',') =>
            WriteToTextAsync(null, lines, separator, skipHeaderRow: true);

        /// <summary>
        /// Writes the lines and return the result.
        /// </summary>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static async Task<string> WriteToTextAsync(string[]? headers, IAsyncEnumerable<string[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            await using var writer = new StringWriter();
            await WriteAsync(writer, headers, lines, separator, skipHeaderRow);
            return writer.ToString();
        }

        /// <summary>
        /// Asynchronously writes the lines to the writer without headers using memory-efficient ReadOnlyMemory&lt;char&gt; arrays. Column count is determined from the first data line.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static Task WriteAsync(TextWriter writer, IAsyncEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',') =>
            WriteAsync(writer, null, lines, separator, skipHeaderRow: true, CancellationToken.None);

        /// <summary>
        /// Asynchronously writes the lines to the writer using memory-efficient ReadOnlyMemory&lt;char&gt; arrays.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static async Task WriteAsync(TextWriter writer, ReadOnlyMemory<char>[]? headers, IAsyncEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',', bool skipHeaderRow = false) =>
            await WriteAsync(writer, headers, lines, separator, skipHeaderRow, CancellationToken.None);

        /// <summary>
        /// Asynchronously writes the lines to the writer using memory-efficient ReadOnlyMemory&lt;char&gt; arrays.
        /// </summary>
        /// <param name="writer">The text writer to write the data to.</param>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static async Task WriteAsync(TextWriter writer, ReadOnlyMemory<char>[]? headers, IAsyncEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',', bool skipHeaderRow = false,
            CancellationToken cancellationToken = default)
        {
            if (writer == null)
                throw new ArgumentNullException(nameof(writer));
            if (headers == null && !skipHeaderRow)
                throw new ArgumentNullException(nameof(headers));
            if (lines == null)
                throw new ArgumentNullException(nameof(lines));

            if (!skipHeaderRow)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await WriteLineMemoryAsync(writer, headers!, headers!.Length, separator, cancellationToken).ConfigureAwait(false);
            }

            int? columnCount = headers?.Length;
            await foreach (var line in lines.WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                columnCount ??= line.Length;
                await WriteLineMemoryAsync(writer, line, columnCount.Value, separator, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Asynchronously writes the lines without headers and returns the result using memory-efficient operations. Column count is determined from the first data line.
        /// </summary>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        public static Task<string> WriteToTextAsync(IAsyncEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',') =>
            WriteToTextAsync(null, lines, separator, skipHeaderRow: true);

        /// <summary>
        /// Asynchronously writes the lines and return the result using memory-efficient operations.
        /// </summary>
        /// <param name="headers">The headers that should be used for the first line, determines the number of columns. Can be null if skipHeaderRow is true.</param>
        /// <param name="lines">The lines with data that should be written.</param>
        /// <param name="separator">The separator to use between columns (comma, semicolon, tab, ...)</param>
        /// <param name="skipHeaderRow">Indicate whether the header row should be skipped, defaults to <c>false</c>.</param>
        public static async Task<string> WriteToTextAsync(ReadOnlyMemory<char>[]? headers, IAsyncEnumerable<ReadOnlyMemory<char>[]> lines, char separator = ',', bool skipHeaderRow = false)
        {
            await using var writer = new StringWriter();
            await WriteAsync(writer, headers, lines, separator, skipHeaderRow);
            return writer.ToString();
        }

#endif

        private static void WriteLine(TextWriter writer, string[] data, int columnCount, char separator)
        {
            for (var i = 0; i < columnCount; i++)
            {
                if (i > 0)
                    writer.Write(separator);

                var cell = i < data.Length ? data[i] ?? string.Empty : string.Empty;
#if NET8_0_OR_GREATER
                WriteCellMemory(writer, cell.AsSpan(), separator, MustQuoteForReader(cell.AsSpan(), i, columnCount));
#else
                var mustQuote = MustQuoteForReader(cell, i, columnCount);
                if (cell.Contains("\""))
                {
                    mustQuote = true;
                    cell = cell.Replace("\"", "\"\"");
                }
                else if (cell.IndexOf(separator) >= 0 || cell.IndexOfAny(QuoteTriggerCharsArray) >= 0)
                    mustQuote = true;

                if (mustQuote)
                    writer.Write('"');
                writer.Write(cell);
                if (mustQuote)
                    writer.Write('"');
#endif
            }

            writer.WriteLine();
        }

        private static async Task WriteLineAsync(TextWriter writer, string[] data, int columnCount, char separator)
        {
            for (var i = 0; i < columnCount; i++)
            {
                if (i > 0)
                    await writer.WriteAsync(separator).ConfigureAwait(false);

                {
                    var cell = i < data.Length ? data[i] ?? string.Empty : string.Empty;
#if NET8_0_OR_GREATER
                    var containsQuote = cell.Contains('"');
#else
                    var containsQuote = cell.Contains("\"");
#endif
                    if (containsQuote)
                    {
                        // Write opening quote
                        await writer.WriteAsync('"').ConfigureAwait(false);

                        // Write cell content, doubling quotes as we go (avoids string allocation from Replace)
                        var lastIndex = 0;
                        for (var j = 0; j < cell.Length; j++)
                        {
                            if (cell[j] == '"')
                            {
                                // Write segment before quote
                                if (j > lastIndex)
                                {
#if NET8_0_OR_GREATER
                                    await writer.WriteAsync(cell.AsMemory(lastIndex, j - lastIndex)).ConfigureAwait(false);
#else
                                    await writer.WriteAsync(cell.Substring(lastIndex, j - lastIndex)).ConfigureAwait(false);
#endif
                                }
                                // Write escaped quote
                                await writer.WriteAsync("\"\"").ConfigureAwait(false);
                                lastIndex = j + 1;
                            }
                        }
                        // Write remaining segment after last quote
                        if (lastIndex < cell.Length)
                        {
#if NET8_0_OR_GREATER
                            await writer.WriteAsync(cell.AsMemory(lastIndex)).ConfigureAwait(false);
#else
                            await writer.WriteAsync(cell.Substring(lastIndex)).ConfigureAwait(false);
#endif
                        }

                        // Write closing quote
                        await writer.WriteAsync('"').ConfigureAwait(false);
                    }
#if NET8_0_OR_GREATER
                    else if (cell.Contains(separator) || cell.AsSpan().IndexOfAny(QuoteTriggerChars) >= 0 || MustQuoteForReader(cell.AsSpan(), i, columnCount))
#else
                    else if (cell.IndexOf(separator) >= 0 || cell.IndexOfAny(QuoteTriggerCharsArray) >= 0 || MustQuoteForReader(cell, i, columnCount))
#endif
                    {
                        await writer.WriteAsync('"').ConfigureAwait(false);
                        await writer.WriteAsync(cell).ConfigureAwait(false);
                        await writer.WriteAsync('"').ConfigureAwait(false);
                    }
                    else
                    {
                        await writer.WriteAsync(cell).ConfigureAwait(false);
                    }
                }
            }

            await writer.WriteLineAsync().ConfigureAwait(false);
        }

#if NET8_0_OR_GREATER

        private static void WriteLineMemory(TextWriter writer, ReadOnlyMemory<char>[] data, int columnCount, char separator)
        {
            for (var i = 0; i < columnCount; i++)
            {
                if (i > 0)
                    writer.Write(separator);

                var cell = i < data.Length ? data[i].Span : default;
                WriteCellMemory(writer, cell, separator, MustQuoteForReader(cell, i, columnCount));
            }

            writer.WriteLine();
        }

        private static void WriteLineMemorySpan(TextWriter writer, ReadOnlySpan<ReadOnlyMemory<char>> data, int columnCount, char separator)
        {
            for (var i = 0; i < columnCount; i++)
            {
                if (i > 0)
                    writer.Write(separator);

                var cell = i < data.Length ? data[i].Span : default;
                WriteCellMemory(writer, cell, separator, MustQuoteForReader(cell, i, columnCount));
            }

            writer.WriteLine();
        }

        private static async Task WriteLineMemoryAsync(TextWriter writer, ReadOnlyMemory<char>[] data, int columnCount, char separator, CancellationToken cancellationToken)
        {
            for (var i = 0; i < columnCount; i++)
            {
                if (i > 0)
                    await writer.WriteAsync(separator).ConfigureAwait(false);

                var cell = i < data.Length ? data[i] : ReadOnlyMemory<char>.Empty;
                var quote = cell.Span.IndexOf('"');
                if (quote >= 0)
                {
                    await writer.WriteAsync('"').ConfigureAwait(false);

                    // Write each segment up to and including a quote, then double that quote
                    do
                    {
                        await writer.WriteAsync(cell[..(quote + 1)], cancellationToken).ConfigureAwait(false);
                        await writer.WriteAsync('"').ConfigureAwait(false);
                        cell = cell[(quote + 1)..];
                        quote = cell.Span.IndexOf('"');
                    } while (quote >= 0);

                    await writer.WriteAsync(cell, cancellationToken).ConfigureAwait(false);
                    await writer.WriteAsync('"').ConfigureAwait(false);
                }
                else if (MustQuoteForReader(cell.Span, i, columnCount) || cell.Span.Contains(separator) || cell.Span.IndexOfAny(QuoteTriggerChars) >= 0)
                {
                    await writer.WriteAsync('"').ConfigureAwait(false);
                    await writer.WriteAsync(cell, cancellationToken).ConfigureAwait(false);
                    await writer.WriteAsync('"').ConfigureAwait(false);
                }
                else
                {
                    await writer.WriteAsync(cell, cancellationToken).ConfigureAwait(false);
                }
            }

            await writer.WriteLineAsync().ConfigureAwait(false);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void WriteCellMemory(TextWriter writer, ReadOnlySpan<char> cell, char separator, bool forceQuote)
        {
            var quote = cell.IndexOf('"');
            if (quote >= 0)
            {
                writer.Write('"');

                // Write each segment up to and including a quote, then double that quote
                do
                {
                    writer.Write(cell[..(quote + 1)]);
                    writer.Write('"');
                    cell = cell[(quote + 1)..];
                    quote = cell.IndexOf('"');
                } while (quote >= 0);

                writer.Write(cell);
                writer.Write('"');
            }
            else if (forceQuote || cell.Contains(separator) || cell.IndexOfAny(QuoteTriggerChars) >= 0)
            {
                writer.Write('"');
                writer.Write(cell);
                writer.Write('"');
            }
            else
            {
                writer.Write(cell);
            }
        }

        private static bool WriteLineToBuffer(Span<char> buffer, ReadOnlySpan<ReadOnlyMemory<char>> data, int columnCount, char separator, out int written)
        {
            written = 0;
            var pos = 0;

            for (var i = 0; i < columnCount; i++)
            {
                if (i > 0)
                {
                    if (pos >= buffer.Length)
                        return false;
                    buffer[pos++] = separator;
                }

                var cell = i < data.Length ? data[i].Span : default;
                if (!WriteCellToBuffer(buffer.Slice(pos), cell, separator, MustQuoteForReader(cell, i, columnCount), out var cellWritten))
                    return false;
                pos += cellWritten;
            }

            // Add newline
            if (pos >= buffer.Length)
                return false;
            buffer[pos++] = '\n';

            written = pos;
            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool WriteCellToBuffer(Span<char> buffer, ReadOnlySpan<char> cell, char separator, bool forceQuote, out int written)
        {
            written = 0;
            var pos = 0;

            var needsQuoteEscape = cell.Contains('"');
            var needsQuoting = forceQuote || cell.Contains(separator) || cell.IndexOfAny(QuoteTriggerChars) >= 0;
            var mustQuote = needsQuoteEscape || needsQuoting;

            if (mustQuote)
            {
                if (pos >= buffer.Length) return false;
                buffer[pos++] = '"';
            }

            if (needsQuoteEscape)
            {
                // Need to escape quotes by doubling them
                for (int i = 0; i < cell.Length; i++)
                {
                    var ch = cell[i];
                    if (ch == '"')
                    {
                        if (pos + 1 >= buffer.Length) return false;
                        buffer[pos++] = '"';
                        buffer[pos++] = '"';
                    }
                    else
                    {
                        if (pos >= buffer.Length) return false;
                        buffer[pos++] = ch;
                    }
                }
            }
            else
            {
                if (pos + cell.Length > buffer.Length) return false;
                cell.CopyTo(buffer.Slice(pos));
                pos += cell.Length;
            }

            if (mustQuote)
            {
                if (pos >= buffer.Length) return false;
                buffer[pos++] = '"';
            }

            written = pos;
            return true;
        }

#endif
    }
}