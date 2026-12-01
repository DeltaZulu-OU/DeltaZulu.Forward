using MessagePack;

namespace DeltaZulu.Forward;

/// <summary>
/// A wire projection of the existing DeltaZulu.Kql conversion-loss contract.
/// Forward does not own another loss taxonomy or depend on the Kusto parser.
/// </summary>
public sealed record ForwardConversionLoss
{
    /// <summary>Exact non-None KqlLossReason member name.</summary>
    public required string Reason { get; init; }

    /// <summary>Canonical declared KQL scalar type name, including for a typed null.</summary>
    public required string DeclaredType { get; init; }
}

internal static class ForwardConversionLossValidator
{
    // CON-0015: these are the canonical KqlLossReason names, not collection codes.
    // Current KQL scalar names mirror KqlTypes; the producer owns their semantics.
    internal static string? GetError(ForwardLogRecord record)
    {
        if (record.ConversionLosses is null)
        {
            return null;
        }

        if (record.Fields is null)
        {
            return "Conversion-loss provenance requires a field map.";
        }

        // Match field identity ordinally, independently of the caller's comparer.
        var fields = new Dictionary<string, object?>(record.Fields,
            MessagePackSecurity.UntrustedData.GetEqualityComparer<string>());
        foreach (var (name, loss) in record.ConversionLosses)
        {
            if (string.IsNullOrEmpty(name) || loss is null || !fields.TryGetValue(name, out var value))
            {
                return "Conversion-loss provenance must identify an existing field and contain an explicit diagnostic.";
            }

            if (loss.DeclaredType is not ("bool" or "int" or "long" or "real" or "decimal" or
                "string" or "datetime" or "timespan" or "guid" or "dynamic"))
            {
                return "Conversion-loss provenance requires a canonical declared KQL scalar type.";
            }

            if (loss.Reason is "Narrowed")
            {
                // The current Kql contract reports narrowing only for real and decimal.
                // Verify the retained wire carrier; do not perform another conversion.
                if (!((loss.DeclaredType == "real" && value is double) ||
                    (loss.DeclaredType == "decimal" && value is decimal)))
                {
                    return "Narrowed conversion requires the retained real or decimal carrier.";
                }
            }
            else if (loss.Reason is "OutOfRange" or "Unrepresentable" or "Malformed")
            {
                if (value is not null)
                {
                    return "Failed conversion requires an explicit null field.";
                }
            }
            else
            {
                return "Unknown or non-loss KqlLossReason in sparse conversion-loss provenance.";
            }
        }

        return null;
    }
}
