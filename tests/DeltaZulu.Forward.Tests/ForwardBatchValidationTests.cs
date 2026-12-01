using MessagePack;

namespace DeltaZulu.Forward.Tests;

[TestClass]
public sealed class ForwardBatchValidationTests
{
    private static ForwardLogRecord Record() => new()
    {
        DeliveryId = "d", AgentId = "a", SourceType = "file", SourceName = "log",
        RecordId = "r", CreatedAt = DateTimeOffset.UnixEpoch,
        Fields = new Dictionary<string, object?> { ["v"] = 1 }
    };

    [TestMethod]
    public void InvalidRequiredFieldsRejectedByBothCodecs()
    {
        var record = Record();
        foreach (var invalid in new[] { record with { Fields = null! }, record with { RecordId = null! } })
        {
            var batch = new ForwardLogBatch { BatchId = Guid.NewGuid(), Records = [invalid] };
            Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(invalid));
            Assert.ThrowsExactly<ArgumentException>(() => ForwardLogBatchCodec.Encode(batch));
            Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(
                MessagePackSerializer.Serialize(batch, ForwardMessagePackOptions.Instance)));
        }
    }

    [TestMethod]
    public void BatchRejectsTrailingBytes()
    {
        var batch = new ForwardLogBatch { BatchId = Guid.NewGuid(), Records = [Record()] };
        byte[] bytes = [.. ForwardLogBatchCodec.Encode(batch), 0xc0];
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(bytes));
    }
}
