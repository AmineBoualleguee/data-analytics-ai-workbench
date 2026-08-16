using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;

namespace DataWorkbench.ArchitectureTests;

/// <summary>
/// Enforces the dependency rule: Domain &lt;- Application &lt;- Infrastructure &lt;- Web.
/// Each layer may reference only the layers to its left. These are compile-time facts,
/// but a reference added by accident compiles fine, so we assert them explicitly.
/// </summary>
public sealed class LayeringTests
{
    private const string Domain = "DataWorkbench.Domain";
    private const string Application = "DataWorkbench.Application";
    private const string Infrastructure = "DataWorkbench.Infrastructure";
    private const string Web = "DataWorkbench.Web";

    private static readonly Assembly DomainAssembly = DataWorkbench.Domain.AssemblyReference.Assembly;
    private static readonly Assembly ApplicationAssembly = DataWorkbench.Application.AssemblyReference.Assembly;
    private static readonly Assembly InfrastructureAssembly = DataWorkbench.Infrastructure.AssemblyReference.Assembly;
    private static readonly Assembly WebAssembly = typeof(Program).Assembly;

    [Fact]
    public void Domain_should_not_depend_on_any_other_layer()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(Application, Infrastructure, Web)
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            "Domain is the innermost layer and must not know about {0}",
            Fail(result));
    }

    [Fact]
    public void Application_should_not_depend_on_Infrastructure_or_Web()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(Infrastructure, Web)
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            "Application defines contracts; concrete adapters live in Infrastructure. Offenders: {0}",
            Fail(result));
    }

    [Fact]
    public void Infrastructure_should_not_depend_on_Web()
    {
        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOn(Web)
            .GetResult();

        result.IsSuccessful.Should().BeTrue(
            "Infrastructure must not reach up into the presentation layer. Offenders: {0}",
            Fail(result));
    }

    private static string Fail(TestResult result) =>
        result.FailingTypeNames is { Count: > 0 }
            ? string.Join(", ", result.FailingTypeNames)
            : "(none)";
}
