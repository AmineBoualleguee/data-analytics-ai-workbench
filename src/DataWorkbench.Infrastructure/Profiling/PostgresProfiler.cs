using DataWorkbench.Application.Profiling;
using DataWorkbench.Domain.Profiling;
using DataWorkbench.Infrastructure.Database;
using Npgsql;

namespace DataWorkbench.Infrastructure.Profiling;

/// <summary>
/// Profiles a table with pure SQL aggregates — no row ever leaves Postgres. Per-column
/// counts and distributional statistics come from a single scan (percentile_cont,
/// stddev_samp); histograms use width_bucket; duplicates and top values are cheap follow-up
/// queries. Runs on the owner connection because profiling a freshly loaded table happens
/// on the trusted path, not the untrusted query path.
/// </summary>
public sealed class PostgresProfiler(OwnerDataSource owner) : IProfiler
{
    private const int HistogramBuckets = 20;
    private const int TopValueLimit = 10;

    public async Task<DatasetProfile> ProfileAsync(string schema, string table, CancellationToken cancellationToken)
    {
        await using var connection = await owner.Value.OpenConnectionAsync(cancellationToken);

        var columns = await IntrospectColumnsAsync(connection, schema, table, cancellationToken);
        var aggregates = await ReadAggregatesAsync(connection, schema, table, columns, cancellationToken);
        var duplicateRows = await CountDuplicateRowsAsync(connection, schema, table, cancellationToken);

        var profiles = new List<ColumnProfile>(columns.Count);
        foreach (var (column, aggregate) in columns.Zip(aggregates))
        {
            NumericStats? numeric = null;
            if (column.Kind == ProfileKind.Numeric && aggregate.Min is { } min && aggregate.Max is { } max)
            {
                var histogram = await BuildHistogramAsync(
                    connection, schema, table, column.Name, min, max, cancellationToken);
                numeric = new NumericStats(
                    min, max, aggregate.Mean ?? 0, aggregate.StdDev,
                    aggregate.P25 ?? 0, aggregate.Median ?? 0, aggregate.P75 ?? 0, histogram);
            }

            var topValues = await TopValuesAsync(
                connection, schema, table, column.Name, aggregate.Total, cancellationToken);

            profiles.Add(new ColumnProfile(
                column.Name, column.Kind, aggregate.Total, aggregate.NullCount,
                aggregate.DistinctCount, aggregate.UntrimmedCount, topValues, numeric));
        }

        var rowCount = aggregates.Count > 0 ? aggregates[0].Total : await CountRowsAsync(connection, schema, table, cancellationToken);
        var flags = QualityFlagEvaluator.Evaluate(rowCount, duplicateRows, profiles);
        return new DatasetProfile(schema, table, rowCount, duplicateRows, profiles, flags);
    }

    private static async Task<List<ColumnMeta>> IntrospectColumnsAsync(
        NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT column_name, data_type
            FROM information_schema.columns
            WHERE table_schema = @schema AND table_name = @table
            ORDER BY ordinal_position
            """,
            connection);
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("table", table);

        var columns = new List<ColumnMeta>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(new ColumnMeta(reader.GetString(0), Categorise(reader.GetString(1))));
        }

        return columns;
    }

    private static ProfileKind Categorise(string dataType) => dataType switch
    {
        "bigint" or "integer" or "smallint" or "numeric" or "double precision" or "real" => ProfileKind.Numeric,
        "boolean" => ProfileKind.Boolean,
        "date" or "timestamp with time zone" or "timestamp without time zone" or "time with time zone" or "time without time zone"
            => ProfileKind.Temporal,
        _ => ProfileKind.Text,
    };

    private static async Task<List<ColumnAggregate>> ReadAggregatesAsync(
        NpgsqlConnection connection, string schema, string table, List<ColumnMeta> columns, CancellationToken cancellationToken)
    {
        if (columns.Count == 0)
        {
            return [];
        }

        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";

        var selects = new List<string> { "count(*)" };
        var plans = new List<AggregatePlan>();
        foreach (var column in columns)
        {
            var q = builder.QuoteIdentifier(column.Name);
            var plan = new AggregatePlan { NullOrdinal = selects.Count };
            selects.Add($"count(*) - count({q})");
            plan.DistinctOrdinal = selects.Count;
            selects.Add($"count(DISTINCT {q})");

            if (column.Kind == ProfileKind.Numeric)
            {
                plan.MinOrdinal = Add(selects, $"min({q})::double precision");
                plan.MaxOrdinal = Add(selects, $"max({q})::double precision");
                plan.MeanOrdinal = Add(selects, $"avg({q})::double precision");
                plan.StdDevOrdinal = Add(selects, $"stddev_samp({q})::double precision");
                plan.P25Ordinal = Add(selects, $"percentile_cont(0.25) WITHIN GROUP (ORDER BY {q})::double precision");
                plan.MedianOrdinal = Add(selects, $"percentile_cont(0.5) WITHIN GROUP (ORDER BY {q})::double precision");
                plan.P75Ordinal = Add(selects, $"percentile_cont(0.75) WITHIN GROUP (ORDER BY {q})::double precision");
            }

            if (column.Kind == ProfileKind.Text)
            {
                plan.UntrimmedOrdinal = Add(selects, $"count(*) FILTER (WHERE {q} IS NOT NULL AND {q} <> btrim({q}))");
            }

            plans.Add(plan);
        }

        await using var command = new NpgsqlCommand(
            $"SELECT {string.Join(", ", selects)} FROM {qualifiedName}", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);

        var total = reader.GetInt64(0);
        var aggregates = new List<ColumnAggregate>(columns.Count);
        foreach (var plan in plans)
        {
            aggregates.Add(new ColumnAggregate
            {
                Total = total,
                NullCount = reader.GetInt64(plan.NullOrdinal),
                DistinctCount = reader.GetInt64(plan.DistinctOrdinal),
                Min = Double(reader, plan.MinOrdinal),
                Max = Double(reader, plan.MaxOrdinal),
                Mean = Double(reader, plan.MeanOrdinal),
                StdDev = Double(reader, plan.StdDevOrdinal),
                P25 = Double(reader, plan.P25Ordinal),
                Median = Double(reader, plan.MedianOrdinal),
                P75 = Double(reader, plan.P75Ordinal),
                UntrimmedCount = plan.UntrimmedOrdinal is { } o ? reader.GetInt64(o) : 0,
            });
        }

        return aggregates;
    }

    private static async Task<IReadOnlyList<HistogramBucket>> BuildHistogramAsync(
        NpgsqlConnection connection, string schema, string table, string column,
        double min, double max, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        var q = builder.QuoteIdentifier(column);

        // A constant column is a single bucket; width_bucket rejects an empty range.
        if (max <= min)
        {
            await using var single = new NpgsqlCommand(
                $"SELECT count({q}) FROM {qualifiedName}", connection);
            var count = (long)(await single.ExecuteScalarAsync(cancellationToken))!;
            return [new HistogramBucket(1, min, max, count)];
        }

        await using var command = new NpgsqlCommand(
            $"""
             SELECT least(width_bucket({q}::double precision, @min, @max, @buckets), @buckets) AS bucket,
                    count(*)
             FROM {qualifiedName}
             WHERE {q} IS NOT NULL
             GROUP BY bucket
             """,
            connection);
        command.Parameters.AddWithValue("min", min);
        command.Parameters.AddWithValue("max", max);
        command.Parameters.AddWithValue("buckets", HistogramBuckets);

        var counts = new long[HistogramBuckets + 1];
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                counts[reader.GetInt32(0)] = reader.GetInt64(1);
            }
        }

        var width = (max - min) / HistogramBuckets;
        var buckets = new List<HistogramBucket>(HistogramBuckets);
        for (var i = 1; i <= HistogramBuckets; i++)
        {
            buckets.Add(new HistogramBucket(i, min + ((i - 1) * width), min + (i * width), counts[i]));
        }

        return buckets;
    }

    private static async Task<IReadOnlyList<TopValue>> TopValuesAsync(
        NpgsqlConnection connection, string schema, string table, string column,
        long total, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        var q = builder.QuoteIdentifier(column);

        await using var command = new NpgsqlCommand(
            $"""
             SELECT {q}::text, count(*)
             FROM {qualifiedName}
             WHERE {q} IS NOT NULL
             GROUP BY {q}
             ORDER BY count(*) DESC, {q}
             LIMIT @limit
             """,
            connection);
        command.Parameters.AddWithValue("limit", TopValueLimit);

        var values = new List<TopValue>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var value = reader.IsDBNull(0) ? null : reader.GetString(0);
            var count = reader.GetInt64(1);
            values.Add(new TopValue(value, count, total == 0 ? 0 : (double)count / total));
        }

        return values;
    }

    private static async Task<long> CountDuplicateRowsAsync(
        NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        await using var command = new NpgsqlCommand(
            $"SELECT (SELECT count(*) FROM {qualifiedName}) - (SELECT count(*) FROM (SELECT DISTINCT * FROM {qualifiedName}) d)",
            connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<long> CountRowsAsync(
        NpgsqlConnection connection, string schema, string table, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlCommandBuilder();
        var qualifiedName = $"{builder.QuoteIdentifier(schema)}.{builder.QuoteIdentifier(table)}";
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {qualifiedName}", connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static int Add(List<string> selects, string expression)
    {
        selects.Add(expression);
        return selects.Count - 1;
    }

    private static double? Double(NpgsqlDataReader reader, int? ordinal) =>
        ordinal is { } o && !reader.IsDBNull(o) ? reader.GetDouble(o) : null;

    private sealed record ColumnMeta(string Name, ProfileKind Kind);

    private sealed class AggregatePlan
    {
        public int NullOrdinal { get; set; }
        public int DistinctOrdinal { get; set; }
        public int? MinOrdinal { get; set; }
        public int? MaxOrdinal { get; set; }
        public int? MeanOrdinal { get; set; }
        public int? StdDevOrdinal { get; set; }
        public int? P25Ordinal { get; set; }
        public int? MedianOrdinal { get; set; }
        public int? P75Ordinal { get; set; }
        public int? UntrimmedOrdinal { get; set; }
    }

    private sealed class ColumnAggregate
    {
        public long Total { get; init; }
        public long NullCount { get; init; }
        public long DistinctCount { get; init; }
        public long UntrimmedCount { get; init; }
        public double? Min { get; init; }
        public double? Max { get; init; }
        public double? Mean { get; init; }
        public double? StdDev { get; init; }
        public double? P25 { get; init; }
        public double? Median { get; init; }
        public double? P75 { get; init; }
    }
}
