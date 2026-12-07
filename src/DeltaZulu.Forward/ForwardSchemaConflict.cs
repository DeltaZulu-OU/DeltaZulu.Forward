using MessagePack;

namespace DeltaZulu.Forward;

/// <summary>A receiving declaration incompatible with authoritative incoming evidence.</summary>
public sealed record ForwardSchemaConflict(string Field, string IncomingType, string ReceivingType);

internal static class ForwardSchemaProvenanceValidator
{
    internal static bool IsCanonicalType(string? type) =>
        type is "bool" or "int" or "long" or "real" or "decimal" or
            "string" or "datetime" or "timespan" or "guid" or "dynamic";

    internal static string? GetError(ForwardLogRecord record)
    {
        if (record.QueryFailure is not (null or "output-collision" or "evaluation-error" or "output-shape-error"))
            return "Unknown query failure diagnostic.";
        if (record.AcquisitionId is not null && string.IsNullOrWhiteSpace(record.AcquisitionId) ||
            record.QueryResultId is not null && string.IsNullOrWhiteSpace(record.QueryResultId) ||
            record.HopCount is < 0)
            return "Reported identity and hop metadata must be valid.";

        if (record.DerivedFieldSources is { Count: > 0 } && record.QueryResultId is null)
            return "Derived field lineage requires a query-result identity.";
        if (record.DeclaredFieldTypes is null && record.SchemaConflicts is null &&
            record.DerivedFieldSources is null)
            return null;

        var fields = new Dictionary<string, object?>(record.Fields,
            MessagePackSecurity.UntrustedData.GetEqualityComparer<string>());
        var declarations = record.DeclaredFieldTypes is null ? null :
            new Dictionary<string, string>(record.DeclaredFieldTypes,
                MessagePackSecurity.UntrustedData.GetEqualityComparer<string>());
        var losses = record.ConversionLosses is null ? null :
            new Dictionary<string, ForwardConversionLoss>(record.ConversionLosses,
                MessagePackSecurity.UntrustedData.GetEqualityComparer<string>());
        if (record.DerivedFieldSources is not null)
        {
            foreach (var (name, source) in record.DerivedFieldSources)
            {
                if (string.IsNullOrEmpty(name) || !fields.ContainsKey(name) ||
                    source is not null && (!fields.ContainsKey(source) || source == name))
                    return "Derived field lineage must identify present output and direct source fields.";
            }
        }

        if (declarations is not null)
        {
            foreach (var (name, type) in declarations)
            {
                if (string.IsNullOrEmpty(name) || !IsCanonicalType(type) ||
                    !fields.TryGetValue(name, out var value) || !MatchesCarrier(type, value))
                    return "Field declaration requires an existing field with a compatible canonical carrier.";
                if (losses?.TryGetValue(name, out var loss) == true && loss.DeclaredType != type)
                    return "Field declaration contradicts existing conversion-loss evidence.";
            }
        }

        if (record.SchemaConflicts is not null)
        {
            foreach (var conflict in record.SchemaConflicts)
            {
                if (conflict is null || string.IsNullOrEmpty(conflict.Field) ||
                    !IsCanonicalType(conflict.IncomingType) || !IsCanonicalType(conflict.ReceivingType) ||
                    conflict.IncomingType == conflict.ReceivingType)
                    return "Schema conflict requires distinct canonical incoming and receiving declarations.";
                var incoming = declarations?.GetValueOrDefault(conflict.Field)
                    ?? losses?.GetValueOrDefault(conflict.Field)?.DeclaredType;
                if (incoming != conflict.IncomingType)
                    return "Schema conflict must identify authoritative incoming declaration evidence.";
            }
        }
        return null;
    }

    private static bool MatchesCarrier(string type, object? value) => value is null || type switch
    {
        "bool" => value is bool,
        "int" => value is int,
        "long" => value is long,
        "real" => value is double,
        "decimal" => value is decimal,
        "string" => value is string,
        "datetime" => value is DateTime { Kind: DateTimeKind.Utc },
        "timespan" => value is TimeSpan,
        "guid" => value is Guid,
        // The shared field codec already restricts dynamic values recursively.
        "dynamic" => true,
        _ => false
    };
}
