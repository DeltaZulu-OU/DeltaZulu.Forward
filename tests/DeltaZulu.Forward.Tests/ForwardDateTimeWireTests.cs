using System.Buffers;
using System.Globalization;
using MessagePack;

namespace DeltaZulu.Forward.Tests;

[TestClass]
public sealed class ForwardDateTimeWireTests
{
    [TestMethod]
    [DataRow("2026-01-15T08:09:10.1234567-05:00")]
    [DataRow("2026-07-23T12:34:56.1234567+02:00")]
    [DataRow("0001-01-01T14:00:00.0000000+14:00")]
    [DataRow("9999-12-31T09:59:59.9999999-14:00")]
    public void OffsetTag4Text_ReadsAsUtcAndReencodesCanonically(string text)
    {
        var expected = DateTimeOffset.ParseExact(text, "o", CultureInfo.InvariantCulture);
        var bytes = EncodeTag4(text);
        var reader = new MessagePackReader(bytes);
        var value = ForwardObjectFormatter.Instance.Deserialize(ref reader, ForwardMessagePackOptions.Instance);
        var utc = Assert.IsInstanceOfType<DateTime>(value);
        Assert.AreEqual(DateTimeKind.Utc, utc.Kind);
        Assert.AreEqual(expected.UtcTicks, utc.Ticks);
        Assert.IsTrue(reader.End);

        var buffer = new ArrayBufferWriter<byte>();
        var writer = new MessagePackWriter(buffer);
        ForwardObjectFormatter.Instance.Serialize(ref writer, utc, ForwardMessagePackOptions.Instance);
        writer.Flush();
        var canonicalReader = new MessagePackReader(buffer.WrittenMemory);
        Assert.AreEqual(2, canonicalReader.ReadArrayHeader());
        Assert.AreEqual((byte)4, canonicalReader.ReadByte());
        var canonical = canonicalReader.ReadString();
        Assert.AreEqual(expected.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture), canonical);
        var canonicalInstant = DateTimeOffset.ParseExact(canonical!, "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.AreEqual(TimeSpan.Zero, canonicalInstant.Offset);
        Assert.AreEqual(expected.UtcTicks, canonicalInstant.UtcTicks);
        Assert.IsTrue(canonicalReader.End);
    }

    [TestMethod]
    [DataRow("2026-01-15T08:09:10.1234567")]
    [DataRow("2026-01-15T08:09:10.1234567+15:00")]
    [DataRow("0001-01-01T00:00:00.0000000+01:00")]
    [DataRow("2026-02-31T08:09:10.1234567+00:00")]
    [DataRow("not-a-timestamp")]
    public void InvalidTag4Text_IsRejected(string text)
    {
        Assert.ThrowsExactly<FormatException>(() => Decode(EncodeTag4(text)));
    }

    [TestMethod]
    public void NullBatchOrRecords_AreRejectedDuringMetadataNormalization()
    {
        Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(new byte[] { 0xc0 }));
        foreach (var records in new IReadOnlyList<ForwardLogRecord>[] { null!, new ForwardLogRecord[] { null! } })
        {
            var bytes = MessagePackSerializer.Serialize(new ForwardLogBatch
            {
                BatchId = Guid.NewGuid(),
                Records = records
            }, ForwardMessagePackOptions.Instance);
            Assert.ThrowsExactly<MessagePackSerializationException>(() => ForwardLogBatchCodec.Decode(bytes));
        }
    }

    private static object? Decode(ReadOnlyMemory<byte> bytes)
    {
        var reader = new MessagePackReader(bytes);
        return ForwardObjectFormatter.Instance.Deserialize(ref reader, ForwardMessagePackOptions.Instance);
    }

    private static ReadOnlyMemory<byte> EncodeTag4(string text)
    {
        var buffer = new ArrayBufferWriter<byte>();
        var writer = new MessagePackWriter(buffer);
        writer.WriteArrayHeader(2);
        writer.Write((byte)4);
        writer.Write(text);
        writer.Flush();
        return buffer.WrittenMemory;
    }
}
