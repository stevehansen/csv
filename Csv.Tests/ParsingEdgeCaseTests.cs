using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csv.Tests
{
    [TestClass]
    public class ParsingEdgeCaseTests
    {
        // Runs the text through both the slicing (ReadFromText) and TextReader (Read) line sources.
        private static IEnumerable<ICsvLine[]> ReadAllWays(string csv, System.Func<CsvOptions> options)
        {
            yield return CsvReader.ReadFromText(csv, options()).ToArray();
            yield return CsvReader.Read(new StringReader(csv), options()).ToArray();
        }

        private static CsvOptions Multiline() => new CsvOptions { AllowNewLineInEnclosedFieldValues = true, NewLine = "\n" };

        [TestMethod]
        public void MultilineField_WithEscapedQuoteBeforeLineBreak_StaysOneRecord()
        {
            foreach (var lines in ReadAllWays("A,B\n\"say \"\"hi\"\" here\nnext line\",ok", Multiline))
            {
                Assert.HasCount(1, lines);
                Assert.AreEqual("say \"hi\" here\nnext line", lines[0]["A"]);
                Assert.AreEqual("ok", lines[0]["B"]);
            }
        }

        [TestMethod]
        public void MultilineField_ThreeLinesWithEscapedQuoteOnFirst_StaysOneRecord()
        {
            foreach (var lines in ReadAllWays("A,B\n\"a\"\"\nhello\nworld\",ok", Multiline))
            {
                Assert.HasCount(1, lines);
                Assert.AreEqual("a\"\nhello\nworld", lines[0]["A"]);
                Assert.AreEqual("ok", lines[0]["B"]);
            }
        }

        [TestMethod]
        public void MultilineField_WithBackslashEscapedQuoteBeforeLineBreak_StaysOneRecord()
        {
            CsvOptions Options() => new CsvOptions { AllowNewLineInEnclosedFieldValues = true, AllowBackSlashToEscapeQuote = true, NewLine = "\n" };
            foreach (var lines in ReadAllWays("A,B\n\"x \\\" y\nz\",ok", Options))
            {
                Assert.HasCount(1, lines);
                Assert.AreEqual("x \" y\nz", lines[0]["A"]);
                Assert.AreEqual("ok", lines[0]["B"]);
            }
        }

        [TestMethod]
        public void MultilineHeader_InHeaderPresentMode_IsJoined()
        {
            foreach (var lines in ReadAllWays("\"First\nName\",Age\nAlice,30", Multiline))
            {
                Assert.HasCount(1, lines);
                CollectionAssert.AreEqual(new[] { "First\nName", "Age" }, lines[0].Headers);
                Assert.AreEqual("Alice", lines[0]["First\nName"]);
                Assert.AreEqual("30", lines[0]["Age"]);
            }
        }

        [TestMethod]
        public void BackslashEscape_EscapedBackslashBeforeClosingQuote_ClosesField()
        {
            foreach (var lines in ReadAllWays("A,B\n\"a\\\\\",2", () => new CsvOptions { AllowBackSlashToEscapeQuote = true }))
            {
                Assert.AreEqual(2, lines[0].ColumnCount);
                Assert.AreEqual("2", lines[0]["B"]);
            }
        }

        [TestMethod]
        public void AutoDetectSeparator_IgnoresSeparatorCandidatesInsideQuotes()
        {
            foreach (var lines in ReadAllWays("\"Name;Alias\",Age\nAlice,30", () => new CsvOptions()))
            {
                CollectionAssert.AreEqual(new[] { "Name;Alias", "Age" }, lines[0].Headers);
                Assert.AreEqual("30", lines[0]["Age"]);
            }
        }

        [TestMethod]
        public void ReadResult_CanBeEnumeratedTwice()
        {
            var lines = CsvReader.ReadFromText("A,B\n1,2");

            Assert.AreEqual("2", lines.First()["B"]);
            Assert.AreEqual("2", lines.First()["B"]);
        }

        [TestMethod]
        public void Options_ReusedAcrossInputs_DetectSeparatorPerInput()
        {
            var options = new CsvOptions();

            var semicolon = CsvReader.ReadFromText("A;B\n1;2", options).Single();
            var comma = CsvReader.ReadFromText("A,B\n1,2", options).Single();

            Assert.AreEqual("2", semicolon["B"]);
            Assert.AreEqual("2", comma["B"]);
        }
    }
}
