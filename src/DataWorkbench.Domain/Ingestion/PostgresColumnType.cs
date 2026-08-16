namespace DataWorkbench.Domain.Ingestion;

/// <summary>
/// The set of Postgres types the ingester will infer. Deliberately small: a wrong guess
/// fails the whole load, so anything uncertain falls back to <see cref="Text"/>, which
/// always works.
/// </summary>
public enum PostgresColumnType
{
    Text,
    Bigint,
    DoublePrecision,
    Boolean,
    Date,
    TimestampTz,
}

public static class PostgresColumnTypeExtensions
{
    /// <summary>The DDL type name used in <c>CREATE TABLE</c>.</summary>
    public static string ToSqlType(this PostgresColumnType type) => type switch
    {
        PostgresColumnType.Text => "text",
        PostgresColumnType.Bigint => "bigint",
        PostgresColumnType.DoublePrecision => "double precision",
        PostgresColumnType.Boolean => "boolean",
        PostgresColumnType.Date => "date",
        PostgresColumnType.TimestampTz => "timestamptz",
        _ => "text",
    };
}
