using AwesomeAssertions;
using Soenneker.Tests.Unit;
using System.Collections.Generic;

namespace Soenneker.Extensions.Enumerable.String.Tests;

public class EnumerableStringExtensionTests : UnitTest
{
    [Test]
    public void Distinct_handles_case_variants_before_the_third_unique_value()
    {
        string[] items = [null!, "a", "A", "B", "b", "a", "C", "c", "b"];
        items.DistinctIgnoreCase().Should().Equal("a", "B", "C");
    }

    [Test]
    public void Distinct_handles_duplicates_across_capacity_changes()
    {
        string[] items = ["a", "b", "c", "d", "e", "f", "g", "A", "h", "H", null!, "i"];
        string[] expected = ["a", "b", "c", "d", "e", "f", "g", "h", "i"];
        items.DistinctIgnoreCase().Should().Equal(expected);
        new List<string>(items).DistinctIgnoreCase().Should().Equal(expected);
    }

    [Test]
    public void Distinct_on_a_matching_set_still_skips_null()
    {
        var source = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase) { "a", null!, "A", "b" };
        source.DistinctIgnoreCase().Should().BeEquivalentTo(new[] { "a", "b" });
    }

    [Test]
    public void TemporalJoinsPreserveDefaultFormattingAndSpacing()
    {
        var dates = new[] { new System.DateTime(2025, 2, 1), new System.DateTime(2026, 3, 4) };
        dates.ToSeparatedString('|', true).Should().Be(string.Join("| ", dates));
        var times = new List<System.TimeSpan> { System.TimeSpan.Zero, System.TimeSpan.FromTicks(-1) };
        times.ToCommaSeparatedString().Should().Be(string.Join(",", times));
        new[] { 'a', 'b' }.ToSeparatedString(':').Should().Be("a:b");
    }

    [Test]
    public void NullableJoinsPreserveAllSeparatorPositions()
    {
        new int?[] { null, null, 42, null }.ToSeparatedString('|', true).Should().Be("| | 42| ");
        new List<bool?> { true, null, false }.ToCommaSeparatedString().Should().Be("True,,False");
        new System.Guid?[] { null, System.Guid.Empty }.ToCommaSeparatedString().Should().Be("," + System.Guid.Empty);
        new object?[] { null, "text", 42, null }.ToSeparatedString(';').Should().Be(";text;42;");
    }

    [Test]
    public void NullableSequenceIsReadOnceAndUsesCurrentCulture()
    {
        int reads = 0;
        IEnumerable<decimal?> Values()
        {
            reads++;
            yield return -123.45m;
            yield return null;
            yield return 0.1m;
        }

        string expected = $"{-123.45m}| | {0.1m}";
        Values().ToSeparatedString('|', true).Should().Be(expected);
        reads.Should().Be(1);
    }

    [Test]
    public void NullableJoinHandlesBufferGrowth()
    {
        var values = new List<long?>();
        for (int i = 0; i < 513; i++)
            values.Add(i % 3 == 0 ? null : long.MinValue + i);
        values.ToCommaSeparatedString(true).Should().Be(string.Join(", ", values));
    }

    [Test]
    public void CharacterSearchStopsAtFirstMatch()
    {
        static IEnumerable<string> Values()
        {
            yield return null!;
            yield return "abc";
            yield return "Δ";
            throw new System.InvalidOperationException("Read past the match");
        }

        Values().ContainsAPart("B").Should().BeTrue();
        Values().ContainsAPart("b", false).Should().BeTrue();
        Values().ContainsAPart("δ").Should().BeTrue();
    }

    [Test]
    public void NumericJoinsPreserveSpacingAndNullableFields()
    {
        new[] { 1, -2, 30 }.ToCommaSeparatedString(true).Should().Be("1, -2, 30");
        new List<long> { 42, 0 }.ToSeparatedString('|').Should().Be("42|0");
        new int?[] { 1, null, 3 }.ToCommaSeparatedString().Should().Be("1,,3");
    }

    [Test]
    public void DistinctIgnoreCase_FirstItemDoesNotReserveTheWholeSource()
    {
        var input = new string[100_000];
        System.Array.Fill(input, "repeat");
        using var iterator = input.DistinctIgnoreCase().GetEnumerator();
        long before = System.GC.GetAllocatedBytesForCurrentThread();
        bool found = iterator.MoveNext();
        long allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

        found.Should().BeTrue();
        iterator.Current.Should().Be("repeat");
        allocated.Should().BeLessThan(8192);
        iterator.MoveNext().Should().BeFalse();
    }

    [Test]
    public void ToSplitIds_ShouldSplitIdsCorrectly()
    {
        var input = new List<string> { "PartitionKey:DocumentId", "Key:Id" };

        List<(string PartitionKey, string DocumentId)> result = input.ToSplitIds();

        result.Should().BeEquivalentTo(new List<(string PartitionKey, string DocumentId)>
            {
                ("PartitionKey", "DocumentId"),
                ("Key", "Id")
            });
    }

    [Test]
    public void ContainsAPart_ShouldReturnTrueWhenPartIsFound()
    {
        var input = new List<string> { "hello world", "test string", "sample" };

        bool result = input.ContainsAPart("test");

        result.Should().BeTrue();
    }

    [Test]
    public void ContainsAPart_ShouldReturnFalseWhenPartIsNotFound()
    {
        var input = new List<string> { "hello world", "sample" };

        bool result = input.ContainsAPart("missing");

        result.Should().BeFalse();
    }

    [Test]
    public void ToCommaSeparatedString_ShouldHandleSpacesCorrectly()
    {
        var input = new List<string> { "one", "two", "three" };

        string result = input.ToCommaSeparatedString(includeSpace: true);

        result.Should().Be("one, two, three");
    }

    [Test]
    public void ToCommaSeparatedString_ShouldHandleNoSpacesCorrectly()
    {
        var input = new List<string> { "one", "two", "three" };

        string result = input.ToCommaSeparatedString(includeSpace: false);

        result.Should().Be("one,two,three");
    }

    [Test]
    public void ToLower_ShouldConvertAllStringsToLowercase()
    {
        var input = new List<string> { "ONE", "Two", "three" };

        IEnumerable<string> result = input.ToLower();

        result.Should().BeEquivalentTo(new List<string> { "one", "two", "three" });
    }

    [Test]
    public void ToUpper_ShouldConvertAllStringsToUppercase()
    {
        var input = new List<string> { "one", "Two", "three" };

        IEnumerable<string> result = input.ToUpper();

        result.Should().BeEquivalentTo(new List<string> { "ONE", "TWO", "THREE" });
    }

    [Test]
    public void ToHashSetIgnoreCase_ShouldCreateCaseInsensitiveHashSet()
    {
        var input = new List<string> { "Hello", "hello", "WORLD", "world" };

        HashSet<string> result = input.ToHashSetIgnoreCase();

        result.Should().BeEquivalentTo(new HashSet<string> { "Hello", "WORLD" });
    }

    [Test]
    public void ExceptNullOrEmpty_ShouldRemoveEmptyStrings()
    {
        var input = new List<string?> { "one", "", null, "two" };

        IEnumerable<string> result = input.ExceptNullOrEmpty();

        result.Should().BeEquivalentTo(new List<string> { "one", "two" });
    }

    [Test]
    public void ExceptNullOrWhiteSpace_ShouldRemoveWhiteSpaceStrings()
    {
        var input = new List<string?> { "one", "  ", null, "two" };

        IEnumerable<string> result = input.ExceptNullOrWhiteSpace();

        result.Should().BeEquivalentTo(new List<string> { "one", "two" });
    }

    [Test]
    public void DistinctIgnoreCase_ShouldReturnDistinctStringsIgnoringCase()
    {
        var input = new List<string> { "one", "One", "TWO", "two", "three" };

        IEnumerable<string> result = input.DistinctIgnoreCase();

        result.Should().BeEquivalentTo(new List<string> { "one", "TWO", "three" });
    }

    [Test]
    public void StartsWithIgnoreCase_ShouldReturnTrueWhenPrefixMatches()
    {
        var input = new List<string> { "apple", "banana", "cherry" };

        bool result = input.StartsWithIgnoreCase("ban");

        result.Should().BeTrue();
    }

    [Test]
    public void StartsWithIgnoreCase_ShouldReturnFalseWhenPrefixDoesNotMatch()
    {
        var input = new List<string> { "apple", "banana", "cherry" };

        bool result = input.StartsWithIgnoreCase("gra");

        result.Should().BeFalse();
    }

    [Test]
    public void EndsWithIgnoreCase_ShouldReturnTrueWhenSuffixMatches()
    {
        var input = new List<string> { "apple", "banana", "cherry" };

        bool result = input.EndsWithIgnoreCase("rry");

        result.Should().BeTrue();
    }

    [Test]
    public void EndsWithIgnoreCase_ShouldReturnFalseWhenSuffixDoesNotMatch()
    {
        var input = new List<string> { "apple", "banana", "cherry" };

        bool result = input.EndsWithIgnoreCase("gra");

        result.Should().BeFalse();
    }

    [Test]
    public void ContainsIgnoreCase_ShouldReturnTrueWhenValueMatches()
    {
        var input = new List<string> { "apple", "banana", "cherry" };

        bool result = input.ContainsIgnoreCase("BANANA");

        result.Should().BeTrue();
    }

    [Test]
    public void ContainsIgnoreCase_ShouldReturnFalseWhenValueDoesNotMatch()
    {
        var input = new List<string> { "apple", "banana", "cherry" };

        bool result = input.ContainsIgnoreCase("grape");

        result.Should().BeFalse();
    }
}
