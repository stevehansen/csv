using System;
using System.Collections.Generic;

namespace Csv
{
    /// <summary>
    /// Defines the options that can be passed to customize the reading or writing of csv files.
    /// </summary>
    /// <remarks>
    /// An instance can be reused for multiple reads; each read detects the separator (when not set) on its own.
    /// </remarks>
    public sealed class CsvOptions
    {
        /// <summary>
        /// Gets or sets the number of rows to skip before reading the header row, defaults to <c>0</c>.
        /// </summary>
        public int RowsToSkip { get; set; }

        /// <summary>
        /// Gets or sets a function to skip the current row based on its raw string value or 1-based index. Skips empty rows and rows starting with # by default.
        /// </summary>
#if NET8_0_OR_GREATER
        public Func<ReadOnlyMemory<char>, int, bool> SkipRow { get; set; } = (row, idx) => row.Span.IsEmpty || row.Span[0] == '#';
#else
        public Func<string, int, bool> SkipRow { get; set; } = (row, idx) => string.IsNullOrEmpty(row) || row[0] == '#';
#endif

        /// <summary>
        ///  Gets or sets the character to use for separating data, defaults to <c>'\0'</c> which will auto-detect from the header row.
        /// </summary>
        public char Separator { get; set; }

        /// <summary>
        /// Gets or sets whether data should be trimmed when accessed, defaults to <c>false</c>.
        /// </summary>
        public bool TrimData { get; set; }

        /// <summary>
        /// Gets or sets the comparer to use when looking up header names.
        /// </summary>
        public IEqualityComparer<string>? Comparer { get; set; }

        ///<summary>
        /// Gets or sets an indicator to the parser to expect a header row or not, defaults to <see cref="Csv.HeaderMode.HeaderPresent"/>.
        ///</summary>
        public HeaderMode HeaderMode { get; set; } = HeaderMode.HeaderPresent;

        /// <summary>
        /// Gets or sets whether each row is validated immediately so that its field count matches the header count, defaults to <c>false</c>.
        /// </summary>
        public bool ValidateColumnCount { get; set; }

        /// <summary>
        /// Gets or sets whether an empty string is returned for a missing column, defaults to <c>false</c>.
        /// </summary>
        public bool ReturnEmptyForMissingColumn { get; set; }

        /// <summary>
        /// Can be used to map multiple names to a single header/column. (e.g. to allow "CategoryName", "Category Name", "Category-Name")
        /// </summary>
        /// <remarks>
        /// A group with no matches is ignored.
        /// </remarks>
        public ICollection<string[]>? Aliases { get; set; }

        /// <summary>
        /// Respects new line (either \r\n or \n) characters inside field values enclosed in double quotes, defaults to <c>false</c>.
        /// </summary>
        public bool AllowNewLineInEnclosedFieldValues { get; set; }

        /// <summary>
        /// Allows the sequence <c>"\""</c> to be a valid quoted value (in addition to the standard <c>""""</c>), defaults to <c>false</c>.
        /// </summary>
        public bool AllowBackSlashToEscapeQuote { get; set; }

        /// <summary>
        /// Allows the single-quote character to be used to enclose field values, defaults to <c>false</c>.
        /// </summary>
        public bool AllowSingleQuoteToEncloseFieldValues { get; set; }

        /// <summary>
        /// Allows field values to be enclosed in quotes. When set to <c>false</c> quotes
        /// will be treated as normal characters, defaults to <c>true</c>.
        /// </summary>
        public bool AllowEnclosedFieldValues { get; set; } = true;

        /// <summary>
        /// Automatically renames duplicate headers by appending a number (e.g., "A", "A2", "A3").
        /// Empty headers are renamed to "Empty", "Empty2", etc. Defaults to <c>true</c>.
        /// When set to <c>false</c>, duplicate headers will throw an InvalidOperationException.
        /// </summary>
        public bool AutoRenameHeaders { get; set; } = true;

        /// <summary>
        /// The new line string to use when multiline field values are read, defaults to <see cref="Environment.NewLine"/>.
        /// </summary>
        /// <remarks>
        /// Requires <see cref="AllowNewLineInEnclosedFieldValues"/> to be set to <c>true</c> for this to have any effect.
        /// </remarks>
        public string NewLine { get; set; } = Environment.NewLine;

#pragma warning disable 8618
        internal CsvLineSplitter Splitter { get; set; }
#pragma warning restore 8618

        // Each enumeration resolves the separator and splitter on its own copy, so the caller's
        // instance can be reused and re-enumerated without carrying state between inputs.
        internal CsvOptions CloneForEnumeration() => (CsvOptions)MemberwiseClone();
    }
}