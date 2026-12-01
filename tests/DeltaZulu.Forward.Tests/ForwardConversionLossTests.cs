using MessagePack;

namespace DeltaZulu.Forward.Tests;

[TestClass]
public sealed class ForwardConversionLossTests
{
    private static ForwardLogRecord Record() => new()
    {
        DeliveryId = "delivery", AgentId = "agent", SourceType = "file", SourceName = "log",
        RecordId = "record", CreatedAt = DateTimeOffset.UnixEpoch,
        Fields = new Dictionary<string, object?>
        {
            ["overflow"] = null, ["narrowed"] = 9007199254740992d,
            ["narrowedDecimal"] = 1.25m,
            ["unrepresentable"] = null, ["malformed"] = null, ["ordinaryNull"] = null
        },
        NullReasons = new Dictionary<string, ForwardNullReason>
        {
            ["uncollected"] = ForwardNullReason.AccessDenied
        }
    };

    private static ForwardConversionLoss Loss(string reason, string type) =>
        new() { Reason = reason, DeclaredType = type };

    private static ForwardLogBatch Batch(ForwardLogRecord record) =>
        new() { BatchId = Guid.NewGuid(), Records = [record] };

    [TestMethod]
    public void SeparateLossAndAbsenceSurviveIndividualAndBatchCodecs()
    {
        var record = Record() with
        {
            ConversionLosses = new Dictionary<string, ForwardConversionLoss>
            {
                ["overflow"] = Loss("OutOfRange", "long"),
                ["narrowed"] = Loss("Narrowed", "real"),
                ["narrowedDecimal"] = Loss("Narrowed", "decimal"),
                ["unrepresentable"] = Loss("Unrepresentable", "datetime"),
                ["malformed"] = Loss("Malformed", "guid")
            }
        };

        var restored = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(record));
        var delivered = ForwardLogBatchCodec.Decode(ForwardLogBatchCodec.Encode(Batch(restored))).Records[0];
        foreach (var current in new[] { restored, delivered })
        {
            Assert.HasCount(5, current.ConversionLosses!);
            foreach (var pair in record.ConversionLosses!)
            {
                Assert.AreEqual(pair.Value, current.ConversionLosses![pair.Key]);
            }
            Assert.HasCount(1, current.NullReasons!);
            Assert.AreEqual(ForwardNullReason.AccessDenied, current.NullReasons!["uncollected"]);
            Assert.AreEqual(9007199254740992d, current.Fields["narrowed"]);
            Assert.AreEqual(1.25m, current.Fields["narrowedDecimal"]);
            Assert.IsNull(current.Fields["overflow"]);
            Assert.IsNull(current.Fields["unrepresentable"]);
            Assert.IsNull(current.Fields["malformed"]);
            Assert.IsNull(current.Fields["ordinaryNull"]);
            Assert.IsFalse(current.ConversionLosses!.ContainsKey("ordinaryNull"));
        }
    }

    [TestMethod]
    public void AbsentAndEmptyMapsRemainDistinct()
    {
        foreach (var record in new[] { Record(), Record() with
        {
            ConversionLosses = new Dictionary<string, ForwardConversionLoss>()
        } })
        {
            var restored = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(record));
            var delivered = ForwardLogBatchCodec.Decode(ForwardLogBatchCodec.Encode(Batch(record))).Records[0];
            foreach (var current in new[] { restored, delivered })
            {
                if (record.ConversionLosses is null)
                {
                    Assert.IsNull(current.ConversionLosses);
                }
                else
                {
                    Assert.IsNotNull(current.ConversionLosses);
                    Assert.HasCount(0, current.ConversionLosses);
                }
            }
        }
    }

    [TestMethod]
    [DataRow("overflow", "None", "long")]
    [DataRow("overflow", "AccessDenied", "long")]
    [DataRow("overflow", "Unknown", "long")]
    [DataRow("overflow", "Narrowed", "long")]
    [DataRow("narrowed", "Narrowed", "decimal")]
    [DataRow("narrowed", "Narrowed", "string")]
    [DataRow("narrowedDecimal", "Narrowed", "real")]
    [DataRow("narrowed", "OutOfRange", "real")]
    [DataRow("narrowed", "Malformed", "real")]
    [DataRow("narrowed", "Unrepresentable", "real")]
    [DataRow("overflow", "OutOfRange", "unknown")]
    [DataRow("OVERFLOW", "OutOfRange", "long")]
    [DataRow("missing", "Malformed", "guid")]
    public void BothCodecsRejectInconsistentLossEvidence(string field, string reason, string type)
    {
        var record = Record() with
        {
            ConversionLosses = new Dictionary<string, ForwardConversionLoss> { [field] = Loss(reason, type) }
        };
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record));
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogBatchCodec.Encode(Batch(record)));

        var recordBytes = MessagePackSerializer.Serialize(record, ForwardMessagePackOptions.Instance);
        var batchBytes = MessagePackSerializer.Serialize(Batch(record), ForwardMessagePackOptions.Instance);
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(recordBytes));
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(batchBytes));
    }

    [TestMethod]
    public void BothCodecsRejectMissingLossDiagnostic()
    {
        var record = Record() with
        {
            ConversionLosses = new Dictionary<string, ForwardConversionLoss> { ["overflow"] = null! }
        };
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record));
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogBatchCodec.Encode(Batch(record)));
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(
            MessagePackSerializer.Serialize(record, ForwardMessagePackOptions.Instance)));
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(
            MessagePackSerializer.Serialize(Batch(record), ForwardMessagePackOptions.Instance)));
    }
}
