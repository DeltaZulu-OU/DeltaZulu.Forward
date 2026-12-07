using System.Collections;

namespace DeltaZulu.Forward;

/// <summary>
/// Normalizes <see cref="ForwardLogRecord.Fields" /> values down to the ten KQL scalar
/// types (contract <c>FWD-CONTRACT-v1</c> §1) plus dynamic maps/arrays and
/// <see langword="null" />. Widening/aliased CLR inputs (e.g. <see cref="short" />,
/// <see cref="float" />, <see cref="DateTime" />) are converted to their canonical scalar;
/// anything that does not fit the allowed set is rejected with
/// <see cref="NotSupportedException" /> rather than passed through silently.
/// </summary>
internal static class ForwardValueNormalizer
{
    /// <summary>Returns a copy of <paramref name="batch" /> with every record's fields normalized.</summary>
    public static ForwardLogBatch NormalizeBatch(ForwardLogBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        ArgumentNullException.ThrowIfNull(batch.Records);
        var records = new List<ForwardLogRecord>(batch.Records.Count);
        foreach (var record in batch.Records)
        {
            records.Add(NormalizeRecord(record));
        }

        return batch with { CreatedAt = batch.CreatedAt.ToUniversalTime(), Records = records };
    }

    /// <summary>Normalizes an individual record using the same scalar rules as a batch.</summary>
    public static ForwardLogRecord NormalizeRecord(ForwardLogRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!ForwardLogRecordCodec.HasRequiredFields(record))
        {
            throw new ArgumentException("A Forward record must contain its required fields.", nameof(record));
        }
        var normalized = record with {
            CreatedAt = record.CreatedAt.ToUniversalTime(),
            Fields = NormalizeFields(record.Fields),
            Enrichment = record.Enrichment is null ? null : NormalizeFields(record.Enrichment)
        };
        if ((ForwardConversionLossValidator.GetError(normalized) ?? ForwardSchemaProvenanceValidator.GetError(normalized)) is { } error)
        {
            throw new ArgumentException(error, nameof(record));
        }
        return normalized;
    }

    private static IReadOnlyDictionary<string, object?> NormalizeFields(IReadOnlyDictionary<string, object?> fields)
    {
        var normalized = new Dictionary<string, object?>(fields.Count,
            MessagePack.MessagePackSecurity.UntrustedData.GetEqualityComparer<string>());
        foreach (var pair in fields)
        {
            normalized[pair.Key] = Normalize(pair.Value);
        }

        return normalized;
    }

    /// <summary>Normalizes a single field value, throwing if it cannot be represented on the wire.</summary>
    public static object? Normalize(object? value) => value switch
    {
        null => null,
        bool b => b,
        long l => l,
        int i => i,
        short s => (long)s,
        sbyte sb => (long)sb,
        byte by => (long)by,
        ushort us => (long)us,
        uint ui => (long)ui,
        ulong ul => checked((long)ul),
        double d => d,
        float f => (double)f,
        string str => str,
        DateTimeOffset dto => dto.UtcDateTime,
        DateTime dt => NormalizeDateTime(dt),
        TimeSpan ts => ts,
        Guid g => g,
        decimal dec => dec,
        IReadOnlyDictionary<string, object?> map => NormalizeFields(map),
        IEnumerable enumerable => NormalizeArray(enumerable),
        _ => throw new NotSupportedException(
            $"Field value of type '{value.GetType()}' is not a supported KQL scalar, dynamic map, or dynamic array.")
    };

    private static DateTime NormalizeDateTime(DateTime dt)
    {
        if (dt.Kind == DateTimeKind.Utc)
        {
            return dt;
        }

        if (dt.Kind != DateTimeKind.Local)
        {
            throw new NotSupportedException("An unspecified DateTime does not identify a UTC instant.");
        }

        // Match the KQL datetime contract without a dependency on the Kusto parser.
        var wallClock = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
        var zone = TimeZoneInfo.Local;
        if (zone.IsInvalidTime(wallClock) || zone.IsAmbiguousTime(wallClock))
        {
            throw new NotSupportedException("An ambiguous or invalid local DateTime does not identify a UTC instant.");
        }

        var ticks = wallClock.Ticks - zone.GetUtcOffset(wallClock).Ticks;
        if (ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks)
        {
            throw new NotSupportedException("The local DateTime is outside the representable UTC range.");
        }

        return new DateTime(ticks, DateTimeKind.Utc);
    }

    private static IReadOnlyList<object?> NormalizeArray(IEnumerable enumerable)
    {
        var list = new List<object?>();
        foreach (var item in enumerable)
        {
            list.Add(Normalize(item));
        }

        return list;
    }
}
