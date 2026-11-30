using Dapper.Extensions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SQLSpliceExtension;
using System;
using System.Threading;
using Xunit;

namespace XUnitTest
{
    public class SpliceHighlightTests
    {
        private const string Usings = "using Dapper.Extensions;\n";

        [Theory]
        [InlineData("\"{a}{b}\".Splice(true, f$$alse);", "{b}")]
        [InlineData("\"{a}{b}\".Splice(\n    true,\n    f$$alse\n);", "{b}")]
        [InlineData("\"{x}\".Splice(true); \"{a}{b}\".Splice(true, $$false);", "{b}")]
        [InlineData("\"{a}{b}\".Splice(true, $$);", "{b}")]
        [InlineData("\"{a}{b}\".Splice(true, $$", "{b}")]
        [InlineData("\"{a}{b}\".Splice(true, /* $$next condition */ false);", "{b}")]
        [InlineData("\"{a}{b#c}\".Splice('#', true, f$$alse);", "{b#c}")]
        [InlineData("\"{a}{b#c}\".Splice('#', true, $$);", "{b#c}")]
        [InlineData("const char split = '#'; \"{a#b}{c}\".Splice(split, $$true, false);", "{a#b}")]
        [InlineData("\"{a}{b}\".Splice(elseSplitChar: '$$#', conditions: new[] { true, false });", null)]
        [InlineData("\"{a}{b}\".Splice(() => (true || false), () => $$false);", "{b}")]
        [InlineData("\"{a}{b}\".Splice('#', new System.Func<bool>[] { () => true, () => $$false });", "{b}")]
        [InlineData("\"{a}{b}\".Splice(conditions: new bool[] { true, f$$alse });", "{b}")]
        [InlineData("\"{a}{b}\".Splice(conditions: new[] { true, f$$alse }, elseSplitChar: '#');", "{b}")]
        [InlineData(""" "{a}{b}".Splice([true, f$$alse]);""", "{b}")]
        [InlineData(""" "{a}{b}".Splice('#', conditions: [() => true, () => $$false]);""", "{b}")]
        [InlineData(""" "{a}{b}".Splice([true, $$]);""", "{b}")]
        [InlineData(""" "{a}{b}".Splice($$[true, false]);""", null)]
        [InlineData("""bool[] rest = [false]; "{a}{b}".Splice([$$true, ..rest]);""", "{a}")]
        [InlineData("""bool[] rest = [false]; "{a}{b}".Splice([true, ..$$rest]);""", null)]
        [InlineData("""bool[] rest = [false]; "{a}{b}".Splice([..rest, $$true]);""", null)]
        [InlineData("""
            "{a}{b}".Splice([() => true, () =>
            {
                outer: while (true)
                {
                    while (true)
                        break $$outer;
                }
                return false;
            }]);
            """, "{b}")]
        [InlineData("SqlExtensions.Splice(\"{a}{b}\", true, f$$alse);", "{b}")]
        [InlineData("SqlExtensions.Splice(conditions: new[] { true, $$false }, sql: \"{a}{b}\");", "{b}")]
        [InlineData("const string sql = @\"{a}{b}\"; sql.Splice(true, $$false);", "{b}")]
        [InlineData("(@\"start\n{a}\n{b}\").Splice(true, $$false);", "{b}")]
        [InlineData("\"\"\"\n    SELECT\n    {a}\n    {b\n    continued}\n    \"\"\".Splice(true, $$false);", "{b\n    continued}")]
        [InlineData("\"\\\\u007b ignored \\u007Ba\\x7d {b}\".Splice($$true, false);", "\\u007Ba\\x7d")]
        [InlineData("\"{outer}\".Splice(\"{inner}\".Splice($$true) != \"\");", "{inner}")]
        [InlineData("\"{a}{b}\".$$Splice(true, false);", null)]
        [InlineData("\"{a}\".Splice(true);$$", null)]
        [InlineData("var value = \"a\"; $\"{{{value}}}\".Splice($$true);", null)]
        [InlineData("\"{a}{b\".Splice(true, $$false);", null)]
        [InlineData("\"{a}\".Splice(true, $$false);", null)]
        [InlineData("bool[] conditions = { true, false }; \"{a}{b}\".Splice($$conditions);", null)]
        [InlineData("string sql = \"{a}\"; sql.Splice($$true);", null)]
        [InlineData("Other.Splice(\"{a}\", $$true); class Other { public static void Splice(string s, bool b) {} }", null)]
        public void MapsCaretToTheCorrespondingSqlSource(string code, string expected)
        {
            var markedSource = Usings + code;
            var position = markedSource.IndexOf("$$", StringComparison.Ordinal);
            var source = markedSource.Remove(position, 2);
            var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp15));
            var compilation = CSharpCompilation.Create("SpliceHighlightTest", new[] { tree }, new[]
            {
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(SqlExtensions).Assembly.Location)
            }, new CSharpCompilationOptions(OutputKind.ConsoleApplication));
            var calls = SpliceHighlight.FindCalls(tree.GetRoot(), position);
            var span = SpliceHighlight.FindSpan(calls, compilation.GetSemanticModel(tree), position, CancellationToken.None);

            Assert.Equal(expected, span.HasValue ? source.Substring(span.Value.Start, span.Value.Length) : null);
        }
    }
}
