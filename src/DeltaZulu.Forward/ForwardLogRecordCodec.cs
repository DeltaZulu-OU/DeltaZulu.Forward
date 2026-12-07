using MessagePack;

namespace DeltaZulu.Forward;

/// <summary>
/// Encodes and decodes an individual record using the same tagged field codec and
/// normalization as Forward batches. The caller owns persistence framing, format
/// identification, versioning and durability; this is not a transport envelope.
/// </summary>
public static class ForwardLogRecordCodec
{
    /// <summary>Normalizes and encodes one record as tagged MessagePack.</summary>
    public static byte[] Encode(ForwardLogRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        if (!HasRequiredFields(record))
        {
            throw new ArgumentException("A Forward record must contain its required fields.", nameof(record));
        }

        return MessagePackSerializer.Serialize(
            ForwardValueNormalizer.NormalizeRecord(record), ForwardMessagePackOptions.Instance);
    }

    /// <summary>Decodes exactly one record and returns UTC creation metadata.</summary>
    public static ForwardLogRecord Decode(ReadOnlyMemory<byte> payload)
    {
        var reader = new MessagePackReader(payload);
        var record = MessagePackSerializer.Deserialize<ForwardLogRecord>(
            ref reader, ForwardMessagePackOptions.Instance);

        if (record is null || !HasRequiredFields(record) || !reader.End)
        {
            throw new MessagePackSerializationException(
                "A Forward record payload must contain exactly one non-null record with its required fields.");
        }

        if ((ForwardConversionLossValidator.GetError(record) ?? ForwardSchemaProvenanceValidator.GetError(record)) is { } error)
        {
            throw new MessagePackSerializationException(error);
        }

        return record with { CreatedAt = record.CreatedAt.ToUniversalTime() };
    }

    internal static bool HasRequiredFields(ForwardLogRecord record) =>
        record.Fields is not null && record.DeliveryId is not null && record.AgentId is not null &&
        record.SourceType is not null && record.SourceName is not null && record.RecordId is not null;
}
