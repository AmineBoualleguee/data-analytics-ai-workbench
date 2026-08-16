using System.Reflection;
using FluentAssertions;

namespace DataWorkbench.UnitTests;

/// <summary>
/// The brief forbids paid or trial-licensed components. FluentAssertions moved to a
/// commercial licence at 8.0; 7.x is the last Apache-2.0 release. This test fails the
/// build if a dependency bump ever crosses that line, so the constraint is enforced by
/// the suite rather than by memory.
/// </summary>
public sealed class LicensingGuardTests
{
    [Fact]
    public void FluentAssertions_stays_on_the_last_open_source_major()
    {
        var version = typeof(AssertionExtensions).Assembly
            .GetName().Version;

        version.Should().NotBeNull();
        version!.Major.Should().BeLessThan(
            8,
            "FluentAssertions 8.0+ is under a paid commercial licence; pin to the Apache-2.0 7.x line");
    }
}
