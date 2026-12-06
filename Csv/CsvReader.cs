using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MemoryText = System.ReadOnlyMemory<char>;
using SpanText = System.ReadOnlySpan<char>;
#else
using MemoryText = System.String;
using SpanText = System.String;
#endif

namespace Csv
{
    /// <summary>
    /// Helper class to read csv (comma separated values) data.
    /// </summary>
    public static partial class CsvReader
    {
        /// <summary>
        /// Reads the records from the reader.
        /// </summary>
        /// <param name="reader">The text reader to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IEnumerable<ICsvLine> Read(TextReader reader, CsvOptions? options = null)
        {
            if (reader == null)
                throw new ArgumentNullException(nameof(reader));

            return ReadImpl(reader, options);
        }

        /// <summary>
        /// Reads the records from the stream.
        /// </summary>
        /// <param name="stream">The stream to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IEnumerable<ICsvLine> ReadFromStream(Stream stream, CsvOptions? options = null)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            return ReadFromStreamImpl(stream, options);
        }

        /// <summary>
        /// Reads the records from the csv string.
        /// </summary>
        /// <param name="csv">The csv string to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IEnumerable<ICsvLine> ReadFromText(string csv, CsvOptions? options = null)
        {
            if (csv == null)
                throw new ArgumentNullException(nameof(csv));

            return ReadFromTextImpl(csv, options);
        }

#if NET8_0_OR_GREATER

        /// <summary>
        /// Reads the records from the reader with enhanced Span/Memory support.
        /// </summary>
        /// <param name="reader">The text reader to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IEnumerable<ICsvLineSpan> ReadAsSpan(TextReader reader, CsvOptions? options = null)
        {
            if (reader == null)
                throw new ArgumentNullException(nameof(reader));

            return ReadSpanImpl(reader, options);
        }

        /// <summary>
        /// Reads the records from the stream with enhanced Span/Memory support.
        /// </summary>
        /// <param name="stream">The stream to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IEnumerable<ICsvLineSpan> ReadFromStreamAsSpan(Stream stream, CsvOptions? options = null)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            return ReadFromStreamSpanImpl(stream, options);
        }

        /// <summary>
        /// Reads the records from the csv string with enhanced Span/Memory support.
        /// </summary>
        /// <param name="csv">The csv string to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IEnumerable<ICsvLineSpan> ReadFromTextAsSpan(string csv, CsvOptions? options = null)
        {
            if (csv == null)
                throw new ArgumentNullException(nameof(csv));

            return ReadFromTextSpanImpl(csv, options);
        }

        private static IEnumerable<ICsvLineSpan> ReadFromStreamSpanImpl(Stream stream, CsvOptions? options)
        {
            using (var reader = new StreamReader(stream))
            {
                foreach (var line in ReadSpanImpl(reader, options))
                    yield return line;
            }
        }

        // Slicing the string avoids the per-line string StringReader.ReadLine would allocate; line breaks are handled identically
        private static IEnumerable<ICsvLineSpan> ReadFromTextSpanImpl(string csv, CsvOptions? options)
            => Enumerate<MemorySliceLineSource, SpanRowFactory, CsvLine<DefaultTrimSplit>>(new MemorySliceLineSource(csv.AsMemory()), default, options ?? new CsvOptions());

        private static IEnumerable<ICsvLineSpan> ReadSpanImpl(TextReader reader, CsvOptions? options)
            => Enumerate<TextReaderLineSource, SpanRowFactory, CsvLine<DefaultTrimSplit>>(new TextReaderLineSource(reader), default, options ?? new CsvOptions());

        /// <summary>
        /// Reads CSV data from memory with enhanced memory management options.
        /// </summary>
        /// <param name="csv">The CSV data as ReadOnlyMemory.</param>
        /// <param name="options">The CSV parsing options.</param>
        /// <param name="memoryOptions">The memory management options.</param>
        /// <returns>An enumerable of CSV records with memory optimization.</returns>
        public static IEnumerable<ICsvLineSpan> ReadFromMemoryOptimized(ReadOnlyMemory<char> csv, CsvOptions? options = null, CsvMemoryOptions? memoryOptions = null)
        {
            options ??= new CsvOptions();
            memoryOptions ??= new CsvMemoryOptions();
            memoryOptions.Validate();

            return ReadFromMemoryOptimizedImpl(csv, options, memoryOptions);
        }

        /// <summary>
        /// Creates a buffer writer for optimized CSV writing.
        /// </summary>
        /// <param name="headers">The CSV headers.</param>
        /// <param name="separator">The column separator.</param>
        /// <param name="memoryOptions">The memory options.</param>
        /// <returns>A buffer writer instance.</returns>
        public static CsvBufferWriter CreateBufferWriter(ReadOnlySpan<string> headers, char separator = ',', CsvMemoryOptions? memoryOptions = null)
        {
            memoryOptions ??= new CsvMemoryOptions();
            var writer = new CsvBufferWriter(memoryOptions);
            
            var headerMemories = new ReadOnlyMemory<char>[headers.Length];
            for (int i = 0; i < headers.Length; i++)
            {
                headerMemories[i] = headers[i].AsMemory();
            }

            writer.WriteRow(headerMemories, separator);
            return writer;
        }

        private static IEnumerable<ICsvLineSpan> ReadFromMemoryOptimizedImpl(ReadOnlyMemory<char> csv, CsvOptions options, CsvMemoryOptions memoryOptions)
            => Enumerate<MemorySliceLineSource, OptimizedRowFactory, CsvLine<OptimizedTrimSplit>>(new MemorySliceLineSource(csv), new OptimizedRowFactory(memoryOptions), options);

#endif

        private static IEnumerable<ICsvLine> ReadFromStreamImpl(Stream stream, CsvOptions? options)
        {
            using (var reader = new StreamReader(stream))
            {
                foreach (var line in ReadImpl(reader, options))
                    yield return line;
            }
        }

#if NET8_0_OR_GREATER
        private static IEnumerable<ICsvLine> ReadFromTextImpl(string csv, CsvOptions? options)
            => Enumerate<MemorySliceLineSource, StringRowFactory, CsvLine<DefaultTrimSplit>>(new MemorySliceLineSource(csv.AsMemory()), default, options ?? new CsvOptions());
#else
        private static IEnumerable<ICsvLine> ReadFromTextImpl(string csv, CsvOptions? options)
        {
            using (var reader = new StringReader(csv))
            {
                foreach (var line in ReadImpl(reader, options))
                    yield return line;
            }
        }
#endif

        private static IEnumerable<ICsvLine> ReadImpl(TextReader reader, CsvOptions? options)
            => Enumerate<TextReaderLineSource, StringRowFactory, CsvLine<DefaultTrimSplit>>(new TextReaderLineSource(reader), default, options ?? new CsvOptions());

#if NET8_0_OR_GREATER
        /// <summary>
        /// Reads the records from the reader.
        /// </summary>
        /// <param name="reader">The text reader to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IAsyncEnumerable<ICsvLine> ReadAsync(TextReader reader, CsvOptions? options = null)
            => ReadAsync(reader, options, default);

        /// <summary>
        /// Reads the records from the reader.
        /// </summary>
        /// <param name="reader">The text reader to read the data from.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static IAsyncEnumerable<ICsvLine> ReadAsync(TextReader reader, CancellationToken cancellationToken)
            => ReadAsync(reader, null, cancellationToken);

        /// <summary>
        /// Reads the records from the reader.
        /// </summary>
        /// <param name="reader">The text reader to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static IAsyncEnumerable<ICsvLine> ReadAsync(TextReader reader, CsvOptions? options, CancellationToken cancellationToken)
        {
            if (reader == null)
                throw new ArgumentNullException(nameof(reader));

            return ReadImplAsync(reader, options, cancellationToken);
        }

        /// <summary>
        /// Reads the records from the stream.
        /// </summary>
        /// <param name="stream">The stream to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IAsyncEnumerable<ICsvLine> ReadFromStreamAsync(Stream stream, CsvOptions? options = null)
            => ReadFromStreamAsync(stream, options, default);

        /// <summary>
        /// Reads the records from the stream.
        /// </summary>
        /// <param name="stream">The stream to read the data from.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static IAsyncEnumerable<ICsvLine> ReadFromStreamAsync(Stream stream, CancellationToken cancellationToken)
            => ReadFromStreamAsync(stream, null, cancellationToken);

        /// <summary>
        /// Reads the records from the stream.
        /// </summary>
        /// <param name="stream">The stream to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static IAsyncEnumerable<ICsvLine> ReadFromStreamAsync(Stream stream, CsvOptions? options, CancellationToken cancellationToken)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));

            return ReadFromStreamAsyncImpl(stream, options, cancellationToken);
        }

        private static async IAsyncEnumerable<ICsvLine> ReadFromStreamAsyncImpl(Stream stream, CsvOptions? options, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var reader = new StreamReader(stream);
            await foreach (var line in ReadImplAsync(reader, options, cancellationToken).ConfigureAwait(false))
                yield return line;
        }

        /// <summary>
        /// Reads the records from the csv string.
        /// </summary>
        /// <param name="csv">The csv string to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        public static IAsyncEnumerable<ICsvLine> ReadFromTextAsync(string csv, CsvOptions? options = null)
            => ReadFromTextAsync(csv, options, default);

        /// <summary>
        /// Reads the records from the csv string.
        /// </summary>
        /// <param name="csv">The csv string to read the data from.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static IAsyncEnumerable<ICsvLine> ReadFromTextAsync(string csv, CancellationToken cancellationToken)
            => ReadFromTextAsync(csv, null, cancellationToken);

        /// <summary>
        /// Reads the records from the csv string.
        /// </summary>
        /// <param name="csv">The csv string to read the data from.</param>
        /// <param name="options">The optional options to use when reading.</param>
        /// <param name="cancellationToken">The cancellation token to use.</param>
        public static IAsyncEnumerable<ICsvLine> ReadFromTextAsync(string csv, CsvOptions? options, CancellationToken cancellationToken)
        {
            if (csv == null)
                throw new ArgumentNullException(nameof(csv));

            return ReadFromTextAsyncImpl(csv, options, cancellationToken);
        }

        private static async IAsyncEnumerable<ICsvLine> ReadFromTextAsyncImpl(string csv, CsvOptions? options, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            using var reader = new StringReader(csv);
            await foreach (var line in ReadImplAsync(reader, options, cancellationToken).ConfigureAwait(false))
                yield return line;
        }

        private static IAsyncEnumerable<ICsvLine> ReadImplAsync(TextReader reader, CsvOptions? options, CancellationToken cancellationToken = default)
            => EnumerateAsync<AsyncTextReaderLineSource, StringRowFactory, CsvLine<DefaultTrimSplit>>(new AsyncTextReaderLineSource(reader), default, options ?? new CsvOptions(), cancellationToken);
#endif

        private static char AutoDetectSeparator(SpanText sampleLine)
        {
            // NOTE: Try simple 'detection' of possible separator, ignoring characters inside quoted values
            var inQuotes = false;
            // ReSharper disable once ForeachCanBePartlyConvertedToQueryUsingAnotherGetEnumerator
            foreach (var ch in sampleLine)
            {
                if (ch == '"')
                    inQuotes = !inQuotes;
                else if (!inQuotes && (ch == ';' || ch == '\t'))
                    return ch;
            }

            return ',';
        }

        private static MemoryText[] CreateDefaultHeaders(MemoryText line, CsvOptions options)
        {
            var columnCount = options.Splitter.Split(line, options).Length;

            var headers = new MemoryText[columnCount];
            for (var i = 0; i < headers.Length; i++)
                headers[i] = $"Column{i + 1}".AsMemory();

            return headers;
        }

        private static MemoryText[] GetHeaders(MemoryText line, CsvOptions options)
        {
            return Trim(SplitLine(line, options), options);
        }

        private static Dictionary<string, int> CreateHeaderLookup(MemoryText[] headers, CsvOptions options)
        {
            if (!options.AutoRenameHeaders)
            {
                // Original behavior: throw on duplicates
#if NET8_0_OR_GREATER
                return headers
                    .Select((h, idx) => (h, idx))
                    .ToDictionary(h => h.Item1.AsString(), h => h.Item2, options.Comparer);
#else
                return headers
                    .Select((h, idx) => Tuple.Create(h, idx))
                    .ToDictionary(h => h.Item1.AsString(), h => h.Item2, options.Comparer);
#endif
            }

            // New behavior: auto-rename duplicates and empty headers ("A,A" -> A, A2; empty -> Empty, Empty2).
            // A generated name never takes a name that appears as a header in the file, so "A,A,A2" -> A, A3, A2.
            var comparer = options.Comparer ?? StringComparer.Ordinal;
            var headerLookup = new Dictionary<string, int>(comparer);
            var headerCounts = new Dictionary<string, int>(comparer);
            var reserved = new HashSet<string>(comparer);
            foreach (var header in headers)
            {
                var text = header.AsString();
                if (!string.IsNullOrWhiteSpace(text))
                    reserved.Add(text);
            }

            for (var i = 0; i < headers.Length; i++)
            {
                var original = headers[i].AsString();
                var isEmpty = string.IsNullOrWhiteSpace(original);
                var baseName = isEmpty ? "Empty" : original;
                var name = baseName;

                if (headerLookup.ContainsKey(name) || (isEmpty && reserved.Contains(name)))
                {
                    headerCounts.TryGetValue(baseName, out var count);
                    if (count < 1)
                        count = 1;

                    do
                    {
                        count++;
                        name = $"{baseName}{count}";
                    } while (headerLookup.ContainsKey(name) || reserved.Contains(name));

                    headerCounts[baseName] = count;
                }

                if (name != original)
                    headers[i] = name.AsMemory();

                headerLookup[name] = i;
            }

            return headerLookup;
        }

        private static void InitializeOptions(SpanText line, CsvOptions options)
        {
            if (options.Separator == '\0')
                options.Separator = AutoDetectSeparator(line);

            options.Splitter = CsvLineSplitter.Get(options);
        }

        private static MemoryText[] SplitLine(MemoryText line, CsvOptions options, int? capacity = null)
        {
            return options.Splitter.Split(line, options, capacity);
        }

        private static MemoryText[] Trim(MemoryText[] line, CsvOptions options)
        {
            var trimmed = line; // split results are owned by the caller, so trim in place
            for (var i = 0; i < line.Length; i++)
            {
                var str = line[i];
                if (options.TrimData)
                    str = str.Trim();

                if (str.Length > 1 && options.AllowEnclosedFieldValues)
                {
#if NET8_0_OR_GREATER
                    var span = str.Span;
                    if (span[0] == '"' && span[^1] == '"')
                    {
                        str = str[1..^1].Unescape('"', '"');

                        if (options.AllowBackSlashToEscapeQuote)
                            str = str.Unescape('\\', '"');
                    }
                    else if (options.AllowSingleQuoteToEncloseFieldValues && span[0] == '\'' && span[^1] == '\'')
                    {
                        str = str[1..^1].Unescape('\'', '\'');

                        if (options.AllowBackSlashToEscapeQuote)
                            str = str.Unescape('\\', '\'');
                    }
#else
                    if (str[0] == '"' && str[str.Length - 1] == '"')
                    {
                        str = str.Substring(1, str.Length - 2).Replace("\"\"", "\"");

                        if (options.AllowBackSlashToEscapeQuote)
                            str = str.Replace("\\\"", "\"");
                    }
                    else if (options.AllowSingleQuoteToEncloseFieldValues && str[0] == '\'' && str[str.Length - 1] == '\'')
                    {
                        str = str.Substring(1, str.Length - 2).Replace("''", "'");

                        if (options.AllowBackSlashToEscapeQuote)
                            str = str.Replace("\\'", "'");
                    }
#endif
                }

                trimmed[i] = str;
            }

            return trimmed;
        }
        /// <summary>
        /// Gets a single column from the entire Enumeration of `ICsvLine`
        /// </summary>
        /// <param name="lines">The enumeration of `ICsvLine`</param>
        /// <param name="columnNo">The index (starting from 0) of the the column
        /// to extract</param>
        /// <param name="transform">The transformation function to parse
        /// from the string values</param>
        /// <typeparam name="T">The datatype to transform
        /// the string inputs into</typeparam>
        /// <returns>An enumeration of the transformed
        /// values of the selected column</returns>
        public static IEnumerable<T> GetColumn<T>(this IEnumerable<ICsvLine> lines, int columnNo, Func<string, T> transform) => lines.Select(x => transform(x[columnNo]));

        /// <summary>
        /// Gets a single column from the entire Enumeration of `ICsvLine`
        /// </summary>
        /// <param name="lines">The enumeration of `ICsvLine`</param>
        /// <param name="columnNo">The index (starting from 0) of the the
        /// column to extract</param>
        /// <returns>An enumerations of the string values of
        /// the selected column</returns>
        public static IEnumerable<string> GetColumn(this IEnumerable<ICsvLine> lines, int columnNo) => lines.GetColumn(columnNo, (x) => x);
        /// <summary>
        /// Gets a range/block of values from the given enumeration of `ICsvLine`
        /// </summary>
        /// <param name="lines">The enumeration of `ICsvLine`</param>
        /// <param name="row_start">The index(starting from 0) of the rows to start the capture of.
        /// Default value is -1</param>
        /// <param name="row_length">The number of rows to capture from the start row. If the default value
        ///  (or any negative number) is passed, selects all the rows till the end</param>
        /// <param name="col_start">The index(starting from 0) of all the columns to start the capture of.</param>
        /// <param name="col_length">The number of rows to capture from the start column.
        /// If the default value (or any negative number) is passed, selects all the rows till the end</param>
        /// <returns></returns>
        public static IEnumerable<ICsvLine> GetBlock(this IEnumerable<ICsvLine> lines, int row_start = 0, int row_length = -1, int col_start = 0, int col_length = -1)
        {
#if NET8_0_OR_GREATER
            if (row_length == 0 || col_length == 0) return Array.Empty<ICsvLine>();
#else
            if (row_length == 0 || col_length == 0) return new ICsvLine[0];
#endif
            if (row_length < 0)
            {
                return lines.Skip(row_start).Select(x => SubLine(x, col_start, col_length));
            }
            else
            {
                return lines.Skip(row_start).Take(row_length).Select(x => SubLine(x, col_start, col_length));
            }
            ICsvLine SubLine(ICsvLine line, int start, int length)
            {
                var selected = line.Headers.Skip(start);
                if (length >= 0)
                    selected = selected.Take(length);

                var headers = selected.Select(x => x.AsMemory()).ToArray();
                // A short source row gives a short block row (LineHasColumn false) instead of throwing here
                var sourceValues = line.Values;
                var values = sourceValues.Skip(start).Take(Math.Max(0, Math.Min(headers.Length, sourceValues.Length - start))).Select(x => x.AsMemory()).ToArray();

                // Keep the source row's header comparer and missing-column behavior
                var options = (line as IHasOptions)?.Options.CloneForEnumeration() ?? new CsvOptions();
                var map = new Dictionary<string, int>(options.Comparer ?? StringComparer.Ordinal);
                for (var i = 0; i < headers.Length; i++)
                    map[headers[i].AsString()] = i;

                // The block's fields are the selected values, not a re-split of the source's raw text
#if NET8_0_OR_GREATER
                return new CsvLine<DefaultTrimSplit>(headers, map, line.Index, line.Raw.AsMemory(), line.Raw, options) { parsedValues = values, rawFields = values };
#else
                return new CsvLine<DefaultTrimSplit>(headers, map, line.Index, line.Raw, line.Raw, options) { parsedValues = values, rawFields = values };
#endif
            }
        }

        internal interface IHasOptions
        {
            CsvOptions Options { get; }
        }
        internal interface ITrimSplit
        {
            MemoryText[] Split(MemoryText raw, CsvOptions options, int? capacity);
            MemoryText[] Trim(MemoryText[] fields, CsvOptions options);
        }

        internal readonly struct DefaultTrimSplit : ITrimSplit
        {
            public MemoryText[] Split(MemoryText raw, CsvOptions o, int? cap) => SplitLine(raw, o, cap);
            public MemoryText[] Trim(MemoryText[] f, CsvOptions o) => CsvReader.Trim(f, o);
        }

#if NET8_0_OR_GREATER
        internal readonly struct OptimizedTrimSplit : ITrimSplit
        {
            private readonly CsvMemoryOptions mem;
            public OptimizedTrimSplit(CsvMemoryOptions mem) => this.mem = mem;
            public MemoryText[] Split(MemoryText raw, CsvOptions o, int? cap) => SplitLineOptimized(raw, o, mem, cap);
            public MemoryText[] Trim(MemoryText[] f, CsvOptions o) => TrimOptimized(f, o, mem);
        }
#endif

        // One row type backs every read path. On net8 it implements all three frozen interfaces at once;
        // Headers/Values/Raw/this[] collide only by return type (string vs ReadOnlyMemory<char>), so the
        // memory-typed faces below are explicit interface implementations. Backing store is always MemoryText.
        internal sealed class CsvLine<TPolicy> :
                ICsvLine, IHasOptions
#if NET8_0_OR_GREATER
                , ICsvLineSpan, ICsvLineFromMemory
#endif
            where TPolicy : struct, ITrimSplit
        {
            private readonly Dictionary<string, int> headerLookup;
            private readonly CsvOptions options;
            private readonly TPolicy policy;
            private readonly MemoryText[] headers;
            private readonly MemoryText rawMemory;
            private string? rawString;
            internal MemoryText[]? rawFields; // trimmed in place once ParsedValues is computed; only its Length is reliable afterwards
            internal MemoryText[]? parsedValues;

            private static readonly MemoryText Empty = "".AsMemory();

            internal CsvLine(MemoryText[] headers, Dictionary<string, int> headerLookup, int index,
                             MemoryText rawMemory, string? rawString, CsvOptions options, TPolicy policy = default)
            {
                this.headerLookup = headerLookup;
                this.options = options;
                this.policy = policy;
                this.headers = headers;
                this.rawMemory = rawMemory;
                this.rawString = rawString;
                Index = index;
            }

            public int Index { get; }

            public CsvOptions Options => options;

            public string Raw => rawString ??= rawMemory.ToString();

            public int ColumnCount => ParsedValues.Length;

            public bool HasColumn(string name) => headerLookup.ContainsKey(name);

            public bool LineHasColumn(string name)
                => headerLookup.TryGetValue(name, out var i) && RawFields.Length > i;

            public string[] Headers => ToStrings(headers);

            public string[] Values => ToStrings(ParsedValues);

            private static string[] ToStrings(MemoryText[] values)
            {
                var result = new string[values.Length];
                for (var i = 0; i < values.Length; i++)
                    result[i] = values[i].AsString();
                return result;
            }

            // headers.Length is a results-neutral presize hint for the field list; the split is identical without it.
            internal MemoryText[] RawFields => rawFields ??= policy.Split(rawMemory, options, headers.Length);

            private MemoryText[] ParsedValues
            {
                get
                {
                    // Volatile: a reader that sees the array must also see the trimmed values written into it
                    var values = Volatile.Read(ref parsedValues);
                    if (values == null)
                    {
                        var raw = RawFields;

                        if (options.ValidateColumnCount && raw.Length != headers.Length)
                            throw new InvalidOperationException($"Expected {headers.Length}, got {raw.Length} columns.");

                        // Trim mutates raw in place, so concurrent readers of one row must not trim (unescape) it twice
                        lock (raw)
                        {
                            values = parsedValues;
                            if (values == null)
                            {
                                values = policy.Trim(raw, options);
                                Volatile.Write(ref parsedValues, values);
                            }
                        }
                    }

                    return values;
                }
            }

            private MemoryText Get(string name)
            {
                if (!headerLookup.TryGetValue(name, out var i))
                {
                    if (options.ReturnEmptyForMissingColumn)
                        return Empty;

                    throw new ArgumentOutOfRangeException(nameof(name), name,
                        $"Header '{name}' does not exist. Expected one of {string.Join("; ", headers.Select(h => h.AsString()))}");
                }

                try
                {
                    return ParsedValues[i];
                }
                catch (IndexOutOfRangeException)
                {
                    throw new InvalidOperationException(
                        $"Invalid row, missing {name} header, expected {headers.Length} columns, got {ParsedValues.Length} columns.");
                }
            }

            string ICsvLine.this[string name] => Get(name).AsString();
            string ICsvLine.this[int index] => ParsedValues[index].AsString();

            public override string ToString() => Raw;

#if NET8_0_OR_GREATER
            public ReadOnlyMemory<char>[] HeadersMemory => headers;
            public ReadOnlyMemory<char>[] ValuesMemory => ParsedValues;
            public ReadOnlyMemory<char> RawMemory => rawMemory;
            public ReadOnlySpan<char> RawSpan => rawMemory.Span;
            public ReadOnlySpan<char> HeadersSpan => throw new NotSupportedException("HeadersSpan not supported for array access. Use GetSpan(int) or GetMemory(int) for individual headers.");
            public ReadOnlySpan<char> ValuesSpan => throw new NotSupportedException("ValuesSpan not supported for array access. Use GetSpan(int) or GetMemory(int) for individual values.");

            public ReadOnlyMemory<char> GetMemory(string name) => Get(name);
            public ReadOnlyMemory<char> GetMemory(int index) => ParsedValues[index];

            public ReadOnlySpan<char> GetSpan(string name) => GetMemory(name).Span;
            public ReadOnlySpan<char> GetSpan(int index) => GetMemory(index).Span;

            public bool TryGetMemory(string name, out ReadOnlyMemory<char> value)
            {
                if (headerLookup.TryGetValue(name, out var index) && index < ParsedValues.Length)
                {
                    value = ParsedValues[index];
                    return true;
                }

                value = ReadOnlyMemory<char>.Empty;
                return false;
            }

            public bool TryGetMemory(int index, out ReadOnlyMemory<char> value)
            {
                if (index >= 0 && index < ParsedValues.Length)
                {
                    value = ParsedValues[index];
                    return true;
                }

                value = ReadOnlyMemory<char>.Empty;
                return false;
            }

            public bool TryGetSpan(string name, out ReadOnlySpan<char> value)
            {
                if (TryGetMemory(name, out var memory))
                {
                    value = memory.Span;
                    return true;
                }

                value = ReadOnlySpan<char>.Empty;
                return false;
            }

            public bool TryGetSpan(int index, out ReadOnlySpan<char> value)
            {
                if (TryGetMemory(index, out var memory))
                {
                    value = memory.Span;
                    return true;
                }

                value = ReadOnlySpan<char>.Empty;
                return false;
            }

            MemoryText[] ICsvLineFromMemory.Headers => headers;
            MemoryText[] ICsvLineFromMemory.Values => ParsedValues;
            MemoryText ICsvLineFromMemory.Raw => rawMemory;
            MemoryText ICsvLineFromMemory.this[string name] => Get(name);
            MemoryText ICsvLineFromMemory.this[int index] => ParsedValues[index];
#endif
        }

#if NET8_0_OR_GREATER

        private static ReadOnlyMemory<char>[] SplitLineOptimized(ReadOnlyMemory<char> line, CsvOptions options, CsvMemoryOptions memoryOptions, int? capacity = null)
        {
            var splitter = options.Splitter ?? CsvLineSplitter.Get(options);
            return splitter.Split(line, options, capacity);
        }

        private static ReadOnlyMemory<char>[] TrimOptimized(ReadOnlyMemory<char>[] line, CsvOptions options, CsvMemoryOptions memoryOptions)
        {
            var trimmed = line; // split results are owned by the caller, so trim in place

            for (var i = 0; i < line.Length; i++)
            {
                var str = line[i];

                if (options.TrimData)
                    str = TrimMemory(str);

                if (options.AllowEnclosedFieldValues && str.Length >= 2)
                {
                    var span = str.Span;
                    if (span[0] == '"' && span[^1] == '"')
                    {
                        str = str.Slice(1, str.Length - 2).Unescape('"', '"');

                        if (options.AllowBackSlashToEscapeQuote)
                            str = str.Unescape('\\', '"');
                    }
                    else if (options.AllowSingleQuoteToEncloseFieldValues && span[0] == '\'' && span[^1] == '\'')
                    {
                        str = str.Slice(1, str.Length - 2).Unescape('\'', '\'');

                        if (options.AllowBackSlashToEscapeQuote)
                            str = str.Unescape('\\', '\'');
                    }
                }

                trimmed[i] = str;
            }

            return trimmed;
        }

        private static ReadOnlyMemory<char> TrimMemory(ReadOnlyMemory<char> memory)
        {
            var span = memory.Span;
            int start = 0;
            int end = span.Length - 1;

            while (start <= end && char.IsWhiteSpace(span[start]))
                start++;

            while (end >= start && char.IsWhiteSpace(span[end]))
                end--;

            if (start > end)
                return ReadOnlyMemory<char>.Empty;

            return memory.Slice(start, end - start + 1);
        }

#endif
    }
}