using System.Globalization;
using MessagePack;

namespace DeltaZulu.Forward.Tests;

[TestClass]
public sealed class ForwardLogRecordCodecTests
{
    private static ForwardLogRecord MakeRecord(IReadOnlyDictionary<string, object?> fields) => new()
    {
        DeliveryId = "delivery-1",
        AgentId = "agent-1",
        SourceType = "file",
        SourceName = "/var/log/auth.log",
        RecordId = "record-1",
        CreatedAt = DateTimeOffset.ParseExact("2026-07-23T12:34:56.1234567+02:00", "o", CultureInfo.InvariantCulture),
        Fields = fields,
        ParserId = "parser-1",
        ParserVersion = 2,
        CollectionTier = ForwardCollectionTier.Linux,
        NullReasons = new Dictionary<string, ForwardNullReason> { ["unavailable"] = ForwardNullReason.AccessDenied }
    };

    [TestMethod]
    public void RecordRoundTrip_PreservesTaggedValuesAndProvenance()
    {
        const string literal = "2026-01-15T08:09:10.1234567-05:00";
        var instant = DateTimeOffset.ParseExact(literal, "o", CultureInfo.InvariantCulture);
        var guid = Guid.NewGuid();
        var original = MakeRecord(new Dictionary<string, object?>
        {
            ["bool"] = true,
            ["long"] = long.MinValue,
            ["int"] = int.MinValue,
            ["real"] = 1.25,
            ["text"] = literal,
            ["time"] = instant,
            ["duration"] = TimeSpan.FromTicks(-1),
            ["guid"] = guid,
            ["decimal"] = 123.4500m,
            ["null"] = null,
            ["map"] = new Dictionary<string, object?> { ["time"] = instant, ["literal"] = literal },
            ["array"] = new object?[] { instant, literal, null }
        });
        var decoded = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(original));
        Assert.AreEqual(original.RecordId, decoded.RecordId);
        Assert.AreEqual(original.DeliveryId, decoded.DeliveryId);
        Assert.AreEqual(original.SourceName, decoded.SourceName);
        Assert.AreEqual(original.CreatedAt.UtcTicks, decoded.CreatedAt.UtcTicks);
        Assert.AreEqual(TimeSpan.Zero, decoded.CreatedAt.Offset);
        Assert.AreEqual(original.ParserId, decoded.ParserId);
        Assert.AreEqual(original.ParserVersion, decoded.ParserVersion);
        Assert.AreEqual(original.CollectionTier, decoded.CollectionTier);
        Assert.AreEqual(ForwardNullReason.AccessDenied, decoded.NullReasons!["unavailable"]);
        Assert.AreEqual(true, Assert.IsInstanceOfType<bool>(decoded.Fields["bool"]));
        Assert.AreEqual(long.MinValue, Assert.IsInstanceOfType<long>(decoded.Fields["long"]));
        Assert.AreEqual(int.MinValue, Assert.IsInstanceOfType<int>(decoded.Fields["int"]));
        Assert.AreEqual(1.25, Assert.IsInstanceOfType<double>(decoded.Fields["real"]));
        Assert.AreEqual(literal, Assert.IsInstanceOfType<string>(decoded.Fields["text"]));
        var utc = Assert.IsInstanceOfType<DateTime>(decoded.Fields["time"]);
        Assert.AreEqual(DateTimeKind.Utc, utc.Kind);
        Assert.AreEqual(instant.UtcTicks, utc.Ticks);
        Assert.AreEqual(TimeSpan.FromTicks(-1), Assert.IsInstanceOfType<TimeSpan>(decoded.Fields["duration"]));
        Assert.AreEqual(guid, Assert.IsInstanceOfType<Guid>(decoded.Fields["guid"]));
        Assert.AreEqual("123.4500", Assert.IsInstanceOfType<decimal>(decoded.Fields["decimal"]).ToString(CultureInfo.InvariantCulture));
        Assert.IsNull(decoded.Fields["null"]);
        var map = Assert.IsInstanceOfType<IReadOnlyDictionary<string, object?>>(decoded.Fields["map"]);
        Assert.AreEqual(instant.UtcDateTime, Assert.IsInstanceOfType<DateTime>(map["time"]));
        Assert.AreEqual(literal, map["literal"]);
        var array = Assert.IsInstanceOfType<IReadOnlyList<object?>>(decoded.Fields["array"]);
        Assert.AreEqual(instant.UtcDateTime, Assert.IsInstanceOfType<DateTime>(array[0]));
        Assert.AreEqual(literal, array[1]);
        Assert.IsNull(array[2]);

        var batch = ForwardLogBatchCodec.Decode(ForwardLogBatchCodec.Encode(new ForwardLogBatch
        {
            BatchId = Guid.NewGuid(),
            Records = [decoded]
        }));
        Assert.AreEqual(instant.UtcDateTime, Assert.IsInstanceOfType<DateTime>(batch.Records[0].Fields["time"]));
        Assert.AreEqual(literal, batch.Records[0].Fields["text"]);
    }

    [TestMethod]
    public void SchemaProvenanceSurvivesRecordAndBatchCodecs()
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["port"] = "0042", ["lost"] = null }) with {
            DeclaredFieldTypes = new Dictionary<string, string> { ["port"] = "string", ["lost"] = "long" },
            ConversionLosses = new Dictionary<string, ForwardConversionLoss> {
                ["lost"] = new() { DeclaredType = "long", Reason = "Unrepresentable" }
            },
            SchemaConflicts = [new("port", "string", "int"), new("lost", "long", "string")]
        };
        var decoded = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(record));
        var batch = ForwardLogBatchCodec.Decode(ForwardLogBatchCodec.Encode(new() {
            BatchId = Guid.NewGuid(), Records = [decoded]
        }));
        foreach (var item in new[] { decoded, batch.Records.Single() })
        {
            Assert.AreEqual("0042", item.Fields["port"]);
            Assert.AreEqual("string", item.DeclaredFieldTypes!["port"]);
            Assert.AreEqual("long", item.DeclaredFieldTypes["lost"]);
            Assert.AreEqual(record.ConversionLosses["lost"], item.ConversionLosses!["lost"]);
            Assert.AreSequenceEqual(record.SchemaConflicts, item.SchemaConflicts!);
        }
    }

    [TestMethod]
    [DataRow("port", "int")]
    [DataRow("PORT", "string")]
    [DataRow("port", "unknown")]
    public void SchemaProvenanceRejectsInvalidDeclarationOnBothCodecs(string field, string type)
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["port"] = "0042" }) with {
            DeclaredFieldTypes = new Dictionary<string, string> { [field] = type }
        };
        var batch = new ForwardLogBatch { BatchId = Guid.NewGuid(), Records = [record] };
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record));
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogBatchCodec.Encode(batch));
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(
            MessagePackSerializer.Serialize(record, ForwardMessagePackOptions.Instance)));
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(
            MessagePackSerializer.Serialize(batch, ForwardMessagePackOptions.Instance)));
    }

    [TestMethod]
    public void SchemaProvenanceRejectsInventedConflictAndContradictoryLoss()
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["value"] = null }) with {
            DeclaredFieldTypes = new Dictionary<string, string> { ["value"] = "long" }
        };
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record with {
            SchemaConflicts = [new("value", "int", "string")]
        }));
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record with {
            ConversionLosses = new Dictionary<string, ForwardConversionLoss> {
                ["value"] = new() { DeclaredType = "int", Reason = "OutOfRange" }
            }
        }));
    }

    [TestMethod]
    public void SchemaProvenanceDistinguishesUnreportedAndEmpty()
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["port"] = "0042" });
        var absent = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(record));
        Assert.IsNull(absent.DeclaredFieldTypes);
        Assert.IsNull(absent.SchemaConflicts);
        var empty = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(record with {
            DeclaredFieldTypes = new Dictionary<string, string>(), SchemaConflicts = []
        }));
        Assert.HasCount(0, empty.DeclaredFieldTypes!);
        Assert.HasCount(0, empty.SchemaConflicts!);
    }

    [TestMethod]
    public void IdentityLineageAndSeparateEnrichmentSurviveRecordAndBatch()
    {
        var record = MakeRecord(new Dictionary<string, object?> {
            ["RawEvent"] = "<Event/>", ["ProcessId"] = 42, ["Alias"] = 42, ["Computed"] = 43
        }) with {
            AcquisitionId = "acquisition-1", QueryResultId = "result-1", RawPreserved = true,
            DerivedFieldSources = new Dictionary<string, string?> { ["Alias"] = "ProcessId", ["Computed"] = null },
            Enrichment = new Dictionary<string, object?> { ["ProcessId"] = 7L, ["timestamp"] = DateTimeOffset.UnixEpoch },
            HopCount = 1, QueryFailure = "evaluation-error"
        };
        var first = ForwardLogRecordCodec.Decode(ForwardLogRecordCodec.Encode(record));
        var second = ForwardLogBatchCodec.Decode(ForwardLogBatchCodec.Encode(new() {
            BatchId = Guid.NewGuid(), Records = [first]
        })).Records.Single();
        foreach (var item in new[] { first, second })
        {
            Assert.AreEqual("evaluation-error", item.QueryFailure);
            Assert.AreEqual("acquisition-1", item.AcquisitionId);
            Assert.AreEqual("result-1", item.QueryResultId);
            Assert.AreEqual(true, item.RawPreserved);
            Assert.AreEqual("<Event/>", item.Fields["RawEvent"]);
            Assert.AreEqual(42, item.Fields["ProcessId"]);
            Assert.AreEqual(7L, item.Enrichment!["ProcessId"]);
            Assert.AreEqual(DateTime.UnixEpoch, item.Enrichment["timestamp"]);
            Assert.AreEqual("ProcessId", item.DerivedFieldSources!["Alias"]);
            Assert.IsNull(item.DerivedFieldSources["Computed"]);
        }
    }

    [TestMethod]
    public void IdentityAndLineageRejectInvalidEvidence()
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["value"] = 42 });
        foreach (var invalid in new[] {
            record with { AcquisitionId = "" },
            record with { HopCount = -1 },
            record with { QueryFailure = "unknown" },
            record with { DerivedFieldSources = new Dictionary<string, string?> { ["value"] = null } },
            record with { QueryResultId = "result", DerivedFieldSources = new Dictionary<string, string?> { ["missing"] = null } },
            record with { QueryResultId = "result", DerivedFieldSources = new Dictionary<string, string?> { ["value"] = "missing" } }
        })
        {
            Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(invalid));
            Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(
                MessagePackSerializer.Serialize(invalid, ForwardMessagePackOptions.Instance)));
        }
    }

    [TestMethod]
    public void RecordEncode_RejectsUnspecifiedTimestamp()
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["time"] = new DateTime(2026, 1, 15) });
        Assert.ThrowsExactly<NotSupportedException>(() => ForwardLogRecordCodec.Encode(record));
    }

    [TestMethod]
    public void RecordEncode_RejectsMissingRequiredFields()
    {
        var record = MakeRecord(new Dictionary<string, object?> { ["message"] = "hello" });
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record with { Fields = null! }));
        Assert.ThrowsExactly<ArgumentException>(() => ForwardLogRecordCodec.Encode(record with { RecordId = null! }));
    }

    [TestMethod]
    public void RecordDecode_RejectsNilMissingFieldsAndTrailingBytes()
    {
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(new byte[] { 0xc0 }));
        var record = MakeRecord(new Dictionary<string, object?> { ["message"] = "hello" });
        var missing = MessagePackSerializer.Serialize(record with { Fields = null! }, ForwardMessagePackOptions.Instance);
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(missing));
        byte[] trailing = [.. ForwardLogRecordCodec.Encode(record), 0xc0];
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogRecordCodec.Decode(trailing));
    }
}
