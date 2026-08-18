using DataWorkbench.Application.Connectors;
using Serilog.Core;
using Serilog.Events;

namespace DataWorkbench.Infrastructure.Logging;

/// <summary>
/// A Serilog destructuring policy that masks the password on <see cref="DatabaseCredentials"/>
/// whenever it is logged, structured or otherwise. Because this app accepts user database
/// passwords it is not secret-free, so a mistaken <c>{@Credentials}</c> anywhere must never
/// leak one. Registered in the logger pipeline; enforced by a test.
/// </summary>
public sealed class CredentialsDestructuringPolicy : IDestructuringPolicy
{
    public const string Mask = "***";

    public bool TryDestructure(object value, ILogEventPropertyValueFactory propertyValueFactory, out LogEventPropertyValue result)
    {
        if (value is not DatabaseCredentials credentials)
        {
            result = null!;
            return false;
        }

        result = new StructureValue(
            [
                new LogEventProperty("Provider", new ScalarValue(credentials.Provider)),
                new LogEventProperty("Host", new ScalarValue(credentials.Host)),
                new LogEventProperty("Database", new ScalarValue(credentials.Database)),
                new LogEventProperty("Username", new ScalarValue(credentials.Username)),
                new LogEventProperty("Password", new ScalarValue(Mask)),
            ],
            nameof(DatabaseCredentials));
        return true;
    }
}
