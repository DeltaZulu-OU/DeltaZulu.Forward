using MessagePack;

namespace DeltaZulu.Forward;

/// <summary>
/// The public batch surface for converting a <see cref="ForwardLogBatch" /> to and from its
/// MessagePack wire representation (<c>FWD-CONTRACT-v1</c> §3). The encoded bytes are the
/// payload of a <see cref="ForwardFrameType.TypedBatch" /> frame, carried inside (not in
/// place of) the outer <see cref="ForwardBatchEnvelope" />.
/// </summary>
public static class ForwardLogBatchCodec
{
    /// <summary>Normalizes and encodes a batch to its MessagePack wire representation.</summary>
    public static byte[] Encode(ForwardLogBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var normalized = ForwardValueNormalizer.NormalizeBatch(batch);
        return MessagePackSerializer.Serialize(normalized, ForwardMessagePackOptions.Instance);
    }

    /// <summary>Decodes a batch from its MessagePack wire representation.</summary>
    public static ForwardLogBatch Decode(ReadOnlyMemory<byte> payload)
    {
        var reader = new MessagePackReader(payload);
        var batch = MessagePackSerializer.Deserialize<ForwardLogBatch>(ref reader, ForwardMessagePackOptions.Instance);
        if (batch is null || batch.Records is null || !reader.End ||
            batch.Records.Any(record => record is null || !ForwardLogRecordCodec.HasRequiredFields(record)))
        {
            throw new MessagePackSerializationException("A Forward typed batch must contain exactly one batch with valid required record fields.");
        }

        foreach (var record in batch.Records)
        {
            if ((ForwardConversionLossValidator.GetError(record) ?? ForwardSchemaProvenanceValidator.GetError(record)) is { } error)
            {
                throw new MessagePackSerializationException(error);
            }
        }

        // Keep metadata's public DateTimeOffset type and existing wire representation.
        // Explicit offset-bearing metadata is interpreted as UTC.
        return batch with
        {
            CreatedAt = batch.CreatedAt.ToUniversalTime(),
            Records = batch.Records.Select(record => record with
            {
                CreatedAt = record.CreatedAt.ToUniversalTime()
            }).ToArray()
        };
    }
}
