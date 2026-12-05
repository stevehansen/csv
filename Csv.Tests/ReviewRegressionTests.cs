using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csv.Tests
{
    [TestClass]
    public class ReviewRegressionTests
    {
        [TestMethod]
        public void MultilineField_ManyLines_ParsesInLinearTime()
        {
            var csv = new StringBuilder("A,B\n\"");
            for (var i = 0; i < 50_000; i++)
                csv.Append("line\n");
            csv.Append("end\",ok");

            var sw = Stopwatch.StartNew();
            var line = CsvReader.ReadFromText(csv.ToString(), new CsvOptions { AllowNewLineInEnclosedFieldValues = true, NewLine = "\n" }).Single();
            sw.Stop();

            Assert.AreEqual("ok", line["B"]);
            Assert.IsLessThan(5000, sw.ElapsedMilliseconds);
        }

        [TestMethod]
        public void TrimData_ManyQuotesInField_ParsesQuickly()
        {
            var csv = "A,B\n" + new string('"', 40_001) + ",ok";

            var sw = Stopwatch.StartNew();
            var line = CsvReader.ReadFromText(csv, new CsvOptions { TrimData = true }).Single();
            _ = line.Values;
            sw.Stop();

            Assert.IsLessThan(5000, sw.ElapsedMilliseconds);
        }

        [TestMethod]
        public void ReadFromMemory_LoneCarriageReturn_SplitsLines()
        {
            var lines = CsvReader.ReadFromMemory("A,B\r1,2\r3,4".AsMemory()).ToArray();

            Assert.HasCount(2, lines);
            Assert.AreEqual("2", lines[0].Values[1].ToString());
            Assert.AreEqual("4", lines[1].Values[1].ToString());
        }

        [TestMethod]
        public void AutoRenameHeaders_GeneratedNameDoesNotCollideWithExistingHeader()
        {
            var a = CsvReader.ReadFromText("A,A,A2\n1,2,3").Single();
            CollectionAssert.AreEqual(new[] { "A", "A3", "A2" }, a.Headers);
            Assert.AreEqual("3", a["A2"]);

            var b = CsvReader.ReadFromText("A,A2,A\n1,2,3").Single();
            CollectionAssert.AreEqual(new[] { "A", "A2", "A3" }, b.Headers);
            Assert.AreEqual("2", b["A2"]);
        }

        [TestMethod]
        public void GetBlock_DefaultColumnLength_TakesRemainingColumns()
        {
            var block = CsvReader.ReadFromText("A,B,C\n1,2,3").GetBlock(col_start: 1).Single();

            CollectionAssert.AreEqual(new[] { "B", "C" }, block.Headers);
            CollectionAssert.AreEqual(new[] { "2", "3" }, block.Values);
        }

        [TestMethod]
        public void GetBlock_ShortRow_LineHasColumnIsFalseForMissingCell()
        {
            var options = new CsvOptions { ValidateColumnCount = false, ReturnEmptyForMissingColumn = true };
            var block = CsvReader.ReadFromText("A,B,C\n1,2", options).GetBlock(col_start: 1).Single();

            Assert.IsTrue(block.LineHasColumn("B"));
            Assert.IsFalse(block.LineHasColumn("C"));
        }

        [TestMethod]
        public void SingleQuotedValue_DoubledQuote_IsUnescaped()
        {
            var line = CsvReader.ReadFromText("A,B\n'it''s',2", new CsvOptions { AllowSingleQuoteToEncloseFieldValues = true }).Single();

            Assert.AreEqual("it's", line["A"]);
        }

        [TestMethod]
        public void Aliases_WithCaseInsensitiveComparer_DoNotThrow()
        {
            var options = new CsvOptions
            {
                Comparer = StringComparer.OrdinalIgnoreCase,
                Aliases = new[] { new[] { "Name", "NAME", "FullName" } },
            };

            var line = CsvReader.ReadFromText("name,Age\nAlice,30", options).Single();

            Assert.AreEqual("Alice", line["FullName"]);
        }

        [TestMethod]
        public void TrimData_NonBreakingSpaceBeforeQuote_IsTrimmed()
        {
            var line = CsvReader.ReadFromText("A,B\n \"x,y\",2", new CsvOptions { TrimData = true }).Single();

            Assert.AreEqual("x,y", line["A"]);
            Assert.AreEqual("2", line["B"]);
        }

        [TestMethod]
        public async Task WriteAsync_PreCancelledToken_Throws()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var writer = new StringWriter();

            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                CsvWriter.WriteAsync(writer, new[] { "A" }, new[] { new[] { "1" } }, cancellationToken: cts.Token));
        }

        [TestMethod]
        public void Writer_HashFirstCellAndEmptySingleColumnRow_RoundTrip()
        {
            var text = CsvWriter.WriteToText(new[] { "A" }, new[] { new[] { "#tag" }, new[] { "" }, new[] { "x" } });
            var lines = CsvReader.ReadFromText(text).ToArray();

            CollectionAssert.AreEqual(new[] { "#tag", "", "x" }, lines.Select(l => l["A"]).ToArray());
        }

        [TestMethod]
        public void WriteToBuffer_ShortRow_IsPaddedToHeaderCount()
        {
            var buffer = new char[64];
            var headers = new[] { "A".AsMemory(), "B".AsMemory(), "C".AsMemory() };
            var rows = new[] { new[] { "x".AsMemory() }, new[] { "#y".AsMemory(), "z".AsMemory(), "w".AsMemory() } };

            Assert.IsTrue(CsvWriter.WriteToBuffer(buffer, headers, rows, ',', out var written));
            Assert.AreEqual("A,B,C\nx,,\n\"#y\",z,w\n", new string(buffer, 0, written));
        }

        [TestMethod]
        public void BufferWriter_WriteCsv_PadsShortRows()
        {
            using var writer = new CsvBufferWriter();
            writer.WriteCsv(new[] { "A".AsMemory(), "B".AsMemory() }, new[] { new[] { "1".AsMemory() } });

            var lines = CsvReader.ReadFromText(writer.ToString()).ToArray();

            Assert.HasCount(1, lines);
            Assert.AreEqual(2, lines[0].ColumnCount);
        }

        [TestMethod]
        public void BufferWriter_ValueLargerThanMaxBufferSize_IsWritten()
        {
            using var writer = new CsvBufferWriter(new CsvMemoryOptions { InitialBufferSize = 16, MaxBufferSize = 32 });
            var big = new string('x', 1000);

            writer.Write(big);

            Assert.AreEqual(big, writer.ToString());
        }

        [TestMethod]
        public void BufferWriter_AdvanceBeforeGetSpan_Throws()
        {
            using var writer = new CsvBufferWriter();

            Assert.ThrowsExactly<ArgumentException>(() => writer.Advance(1));
        }

        [TestMethod]
        public void BufferWriter_UseAfterDispose_Throws()
        {
            var writer = new CsvBufferWriter();
            writer.Write("abc");
            writer.Dispose();

            Assert.AreEqual(string.Empty, writer.ToString());
            Assert.ThrowsExactly<ObjectDisposedException>(() => writer.GetSpan(1));
        }
    }
}
