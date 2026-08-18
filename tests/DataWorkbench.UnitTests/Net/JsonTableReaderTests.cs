using DataWorkbench.Domain.Net;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Net;

public sealed class JsonTableReaderTests
{
    [Fact]
    public void Reads_an_array_of_objects_with_a_union_of_keys()
    {
        var (headers, rows) = JsonTableReader.Read("""[{"a":1,"b":"x"},{"a":2,"c":true}]""");

        headers.Should().Equal("a", "b", "c");
        rows[0].Should().Equal("1", "x", null);       // missing "c" is null
        rows[1].Should().Equal("2", null, "true");    // missing "b" is null
    }

    [Fact]
    public void Renders_scalars_to_text_and_nulls_to_null()
    {
        var (_, rows) = JsonTableReader.Read("""[{"n":42,"f":1.5,"t":true,"z":null,"s":"hi"}]""");

        rows[0].Should().Equal("42", "1.5", "true", null, "hi");
    }

    [Fact]
    public void Reads_a_single_object_as_one_row()
    {
        var (headers, rows) = JsonTableReader.Read("""{"city":"London","orders":10}""");

        headers.Should().Equal("city", "orders");
        rows.Should().HaveCount(1);
        rows[0].Should().Equal("London", "10");
    }

    [Fact]
    public void Reads_an_array_wrapped_in_an_object()
    {
        var (headers, rows) = JsonTableReader.Read("""{"data":[{"a":1},{"a":2}],"page":1}""");

        headers.Should().Equal("a");
        rows.Should().HaveCount(2);
    }

    [Fact]
    public void Keeps_nested_json_as_raw_text()
    {
        var (_, rows) = JsonTableReader.Read("""[{"meta":{"k":1}}]""");

        rows[0][0].Should().Contain("\"k\"");
    }

    [Fact]
    public void Rejects_an_array_of_non_objects()
    {
        var act = () => JsonTableReader.Read("[1,2,3]");

        act.Should().Throw<FormatException>();
    }
}
