using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

#if NET8_0_OR_GREATER
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using MemoryText = System.ReadOnlyMemory<char>;
using SpanText = System.ReadOnlySpan<char>;
#else
using MemoryText = System.String;
using SpanText = System.String;
#endif

namespace Csv
{
    partial class CsvReader
    {
        internal interface ILineSource
        {
            bool TryReadLine(out MemoryText line, out string? lineString);
        }

#if NET8_0_OR_GREATER
        internal interface IAsyncLineSource
        {
            ValueTask<(bool ok, MemoryText line, string? lineString)> TryReadLineAsync(CancellationToken ct);
        }
#endif

        internal interface IRowFactory<TRow> where TRow : class
        {
            TRow Create(MemoryText[] headers, Dictionary<string, int> headerLookup, int index, MemoryText raw, string? rawString, CsvOptions options);
        }

        internal readonly struct TextReaderLineSource : ILineSource
        {
            private readonly TextReader reader;

            public TextReaderLineSource(TextReader reader)
            {
                this.reader = reader;
            }

            public bool TryReadLine(out MemoryText line, out string? lineString)
            {
                var read = reader.ReadLine();
                if (read == null)
                {
                    line = default!;
                    lineString = null;
                    return false;
                }

                lineString = read;
#if NET8_0_OR_GREATER
                line = read.AsMemory();
#else
                line = read;
#endif
                return true;
            }
        }

#if NET8_0_OR_GREATER
        internal readonly struct AsyncTextReaderLineSource : IAsyncLineSource
        {
            private readonly TextReader reader;

            public AsyncTextReaderLineSource(TextReader reader)
            {
                this.reader = reader;
            }

            public async ValueTask<(bool ok, MemoryText line, string? lineString)> TryReadLineAsync(CancellationToken ct)
            {
                var read = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (read == null)
                    return (false, default, null);

                return (true, read.AsMemory(), read);
            }
        }

        internal struct MemorySliceLineSource : ILineSource
        {
            private readonly ReadOnlyMemory<char> csv;
            private int position;

            public MemorySliceLineSource(ReadOnlyMemory<char> csv)
            {
                this.csv = csv;
                this.position = 0;
            }

            public bool TryReadLine(out MemoryText line, out string? lineString)
            {
                lineString = null;

                if (position >= csv.Length)
                {
                    line = default;
                    return false;
                }

                var span = csv.Span.Slice(position);
                var newlineIndex = span.IndexOfAny('\n', '\r');

                if (newlineIndex == -1)
                {
                    line = csv.Slice(position);
                    position = csv.Length;
                    return true;
                }

                line = csv.Slice(position, newlineIndex);
                position += newlineIndex;

                var ch = csv.Span[position];
                position++;
                if (position < csv.Length && ch == '\r' && csv.Span[position] == '\n')
                    position++;

                return true;
            }
        }

        internal struct MemoryReaderLineSource : ILineSource
        {
            private readonly ReadOnlyMemory<char> csv;
            private int position;

            public MemoryReaderLineSource(ReadOnlyMemory<char> csv)
            {
                this.csv = csv;
                this.position = 0;
            }

            public bool TryReadLine(out MemoryText line, out string? lineString)
            {
                lineString = null;

                if (position >= csv.Length)
                {
                    line = default;
                    return false;
                }

                line = csv.ReadLine(ref position);
                return true;
            }
        }
#endif

        internal readonly struct StringRowFactory : IRowFactory<CsvLine<DefaultTrimSplit>>
        {
            public CsvLine<DefaultTrimSplit> Create(MemoryText[] headers, Dictionary<string, int> headerLookup, int index, MemoryText raw, string? rawString, CsvOptions options)
            {
                var row = new CsvLine<DefaultTrimSplit>(headers, headerLookup, index, raw, rawString, options);
                return row;
            }
        }

#if NET8_0_OR_GREATER
        internal readonly struct SpanRowFactory : IRowFactory<CsvLine<DefaultTrimSplit>>
        {
            public CsvLine<DefaultTrimSplit> Create(MemoryText[] headers, Dictionary<string, int> headerLookup, int index, MemoryText raw, string? rawString, CsvOptions options)
            {
                var row = new CsvLine<DefaultTrimSplit>(headers, headerLookup, index, raw, rawString, options);
                return row;
            }
        }

        internal readonly struct OptimizedRowFactory : IRowFactory<CsvLine<OptimizedTrimSplit>>
        {
            private readonly CsvMemoryOptions memoryOptions;

            public OptimizedRowFactory(CsvMemoryOptions memoryOptions)
            {
                this.memoryOptions = memoryOptions;
            }

            public CsvLine<OptimizedTrimSplit> Create(MemoryText[] headers, Dictionary<string, int> headerLookup, int index, MemoryText raw, string? rawString, CsvOptions options)
            {
                var row = new CsvLine<OptimizedTrimSplit>(headers, headerLookup, index, raw, rawString, options, new OptimizedTrimSplit(memoryOptions));
                return row;
            }
        }

        internal readonly struct MemoryRowFactory : IRowFactory<CsvLine<DefaultTrimSplit>>
        {
            public CsvLine<DefaultTrimSplit> Create(MemoryText[] headers, Dictionary<string, int> headerLookup, int index, MemoryText raw, string? rawString, CsvOptions options)
            {
                var row = new CsvLine<DefaultTrimSplit>(headers, headerLookup, index, raw, rawString, options);
                return row;
            }
        }
#endif

        private static IEnumerable<TRow> Enumerate<TSource, TFactory, TRow>(TSource source, TFactory factory, CsvOptions options)
            where TSource : struct, ILineSource
            where TFactory : struct, IRowFactory<TRow>
            where TRow : class
        {
            options = options.CloneForEnumeration();

            var index = 0;
            MemoryText[]? headers = null;
            Dictionary<string, int>? headerLookup = null;

            while (source.TryReadLine(out var line, out var lineString))
            {
                index++;

                if (index <= options.RowsToSkip || options.SkipRow?.Invoke(line, index) == true)
                    continue;

                if (headers == null || headerLookup == null)
                    InitializeOptions(line.AsSpan(), options);

                if (options.AllowNewLineInEnclosedFieldValues && ContinuesOnNextLine(line, options, out var scanner))
                {
                    var record = new StringBuilder().Append(line);
                    while (scanner.IsInsideQuotes && source.TryReadLine(out var nextLine, out _))
                        AppendLine(record, ref scanner, nextLine, options);

                    lineString = record.ToString();
                    line = lineString.AsMemory();
                }

                if (headers == null || headerLookup == null)
                {
                    headers = CreateHeaders(line, options, out headerLookup);

                    if (options.HeaderMode == HeaderMode.HeaderPresent)
                        continue;
                }

                yield return factory.Create(headers, headerLookup, index, line, lineString, options);
            }
        }

#if NET8_0_OR_GREATER
        private static async IAsyncEnumerable<TRow> EnumerateAsync<TSource, TFactory, TRow>(TSource source, TFactory factory, CsvOptions options, [EnumeratorCancellation] CancellationToken ct = default)
            where TSource : struct, IAsyncLineSource
            where TFactory : struct, IRowFactory<TRow>
            where TRow : class
        {
            options = options.CloneForEnumeration();

            var index = 0;
            MemoryText[]? headers = null;
            Dictionary<string, int>? headerLookup = null;

            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var (ok, line, lineString) = await source.TryReadLineAsync(ct).ConfigureAwait(false);
                if (!ok)
                    break;

                index++;

                if (index <= options.RowsToSkip || options.SkipRow?.Invoke(line, index) == true)
                    continue;

                if (headers == null || headerLookup == null)
                    InitializeOptions(line.AsSpan(), options);

                if (options.AllowNewLineInEnclosedFieldValues && ContinuesOnNextLine(line, options, out var scanner))
                {
                    var record = new StringBuilder().Append(line);
                    while (scanner.IsInsideQuotes)
                    {
                        var (nextOk, nextLine, _) = await source.TryReadLineAsync(ct).ConfigureAwait(false);
                        if (!nextOk)
                            break;

                        AppendLine(record, ref scanner, nextLine, options);
                    }

                    lineString = record.ToString();
                    line = lineString.AsMemory();
                }

                if (headers == null || headerLookup == null)
                {
                    headers = CreateHeaders(line, options, out headerLookup);

                    if (options.HeaderMode == HeaderMode.HeaderPresent)
                        continue;
                }

                yield return factory.Create(headers, headerLookup, index, line, lineString, options);
            }
        }
#endif

        // A multiline record is collected in a StringBuilder while the scanner resumes where it left off,
        // so a record spanning many lines costs time and memory linear in its length.
        private static bool ContinuesOnNextLine(MemoryText line, CsvOptions options, out CsvLineSplitter.RecordScanner scanner)
        {
            scanner = new CsvLineSplitter.RecordScanner(options);
            scanner.Feed(line.AsSpan());
            return scanner.IsInsideQuotes;
        }

        private static void AppendLine(StringBuilder record, ref CsvLineSplitter.RecordScanner scanner, MemoryText nextLine, CsvOptions options)
        {
            record.Append(options.NewLine).Append(nextLine);
            scanner.Feed(options.NewLine.AsSpan());
            scanner.Feed(nextLine.AsSpan());
        }

        // Builds the headers from the first record: its fields in HeaderPresent mode, Column1..n otherwise.
        // The lookup maps every header (and every alias of a header) to its column index.
        private static MemoryText[] CreateHeaders(MemoryText line, CsvOptions options, out Dictionary<string, int> headerLookup)
        {
            var headers = options.HeaderMode == HeaderMode.HeaderPresent ? GetHeaders(line, options) : CreateDefaultHeaders(line, options);

            try
            {
                headerLookup = CreateHeaderLookup(headers, options);
            }
            catch (ArgumentException)
            {
                throw new InvalidOperationException("Duplicate headers detected in HeaderPresent mode. If you don't have a header you can set the HeaderMode to HeaderAbsent.");
            }

            var aliases = options.Aliases;
            if (aliases != null)
            {
                foreach (var aliasGroup in aliases)
                {
                    var groupIndex = -1;
                    foreach (var alias in aliasGroup)
                    {
                        if (headerLookup.TryGetValue(alias, out var aliasIndex))
                        {
                            // Several aliases may name the same column (e.g. under a case-insensitive comparer)
                            if (groupIndex != -1 && groupIndex != aliasIndex)
                                throw new InvalidOperationException("Found multiple matches within alias group: " + string.Join(";", aliasGroup));

                            groupIndex = aliasIndex;
                        }
                    }

                    if (groupIndex != -1)
                    {
                        foreach (var alias in aliasGroup)
                            headerLookup[alias] = groupIndex;
                    }
                }
            }

            return headers;
        }
    }
}
