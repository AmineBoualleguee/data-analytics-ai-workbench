using DataWorkbench.Application.Connectors;
using DataWorkbench.Infrastructure.Logging;
using FluentAssertions;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace DataWorkbench.UnitTests.Logging;

public sealed class CredentialsDestructuringPolicyTests
{
    [Fact]
    public void The_password_never_reaches_a_sink()
    {
        var sink = new CapturingSink();
        using var logger = new LoggerConfiguration()
            .Destructure.With(new CredentialsDestructuringPolicy())
            .WriteTo.Sink(sink)
            .CreateLogger();

        var credentials = new DatabaseCredentials
        {
            Provider = DatabaseProvider.Postgres,
            Host = "db.internal",
            Database = "sales",
            Username = "reader",
            Password = "hunter2-super-secret",
        };

        logger.Information("Connecting with {@Credentials}", credentials);

        var rendered = sink.Single.RenderMessage();
        rendered.Should().NotContain("hunter2-super-secret");
        rendered.Should().Contain(CredentialsDestructuringPolicy.Mask);

        var structure = (StructureValue)sink.Single.Properties["Credentials"];
        var password = structure.Properties.Single(p => p.Name == "Password").Value.ToString().Trim('"');
        password.Should().Be(CredentialsDestructuringPolicy.Mask);
    }

    private sealed class CapturingSink : ILogEventSink
    {
        private LogEvent? _event;

        public LogEvent Single => _event ?? throw new InvalidOperationException("No event captured.");

        public void Emit(LogEvent logEvent) => _event = logEvent;
    }
}
