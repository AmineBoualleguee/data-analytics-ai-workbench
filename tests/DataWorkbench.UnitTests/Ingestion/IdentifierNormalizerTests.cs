using System.Text;
using DataWorkbench.Domain.Ingestion;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Ingestion;

public sealed class IdentifierNormalizerTests
{
    [Theory]
    [InlineData("First Name", "first_name")]
    [InlineData(" Name ", "name")]                 // surrounding whitespace trimmed
    [InlineData("Order #", "order__")]             // space and '#' each become one underscore
    [InlineData("123abc", "abc")]                  // leading digits stripped
    [InlineData("2020_sales", "_sales")]           // leading digits stripped, underscore kept
    [InlineData("12345", "col")]                   // all digits -> nothing -> fallback
    [InlineData("!!!", "col")]                     // all punctuation -> fallback
    [InlineData("SELECT", "select")]               // reserved word is fine; we always quote
    [InlineData("café", "café")]                    // Unicode letters survive
    public void NormalizeOne_applies_the_rules(string header, string expected)
    {
        IdentifierNormalizer.NormalizeOne(header).Should().Be(expected);
    }

    [Fact]
    public void Normalize_deduplicates_collisions_case_insensitively_by_result()
    {
        var result = IdentifierNormalizer.Normalize(["Name", "name", "NAME"]);

        result.Select(c => c.Normalized).Should().Equal("name", "name_2", "name_3");
    }

    [Fact]
    public void Normalize_keeps_the_original_and_ordinal()
    {
        var result = IdentifierNormalizer.Normalize(["First Name", "Order #"]);

        result[0].Should().BeEquivalentTo(new NormalizedColumn("First Name", "first_name", 0));
        result[1].Should().BeEquivalentTo(new NormalizedColumn("Order #", "order__", 1));
    }

    [Fact]
    public void NormalizeOne_truncates_to_63_bytes_not_characters()
    {
        var header = new string('é', 40); // 'é' is one char but two UTF-8 bytes -> 80 bytes

        var normalized = IdentifierNormalizer.NormalizeOne(header);

        Encoding.UTF8.GetByteCount(normalized).Should().BeLessThanOrEqualTo(IdentifierNormalizer.MaxBytes);
        normalized.Should().Be(new string('é', 31)); // 31 * 2 = 62 bytes; a 32nd would overflow
    }

    [Fact]
    public void Normalize_keeps_deduplicated_names_within_the_byte_limit()
    {
        var longHeader = new string('a', 63);

        var result = IdentifierNormalizer.Normalize([longHeader, longHeader]);

        result[0].Normalized.Should().Be(longHeader);
        result[1].Normalized.Should().EndWith("_2");
        Encoding.UTF8.GetByteCount(result[1].Normalized)
            .Should().BeLessThanOrEqualTo(IdentifierNormalizer.MaxBytes);
    }
}
