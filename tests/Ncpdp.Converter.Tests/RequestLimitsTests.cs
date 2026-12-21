using Microsoft.AspNetCore.Http;
using Ncpdp.Converter.Api;

namespace Ncpdp.Converter.Tests;

/// <summary>
/// The request-size limit (MAX_REQUEST_BYTES, 413 in contract.yaml components/responses/TooLarge):
/// reading the setting, reading a body up to the limit, and refusing a larger one without reading it.
/// </summary>
public class RequestLimitsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_setting_gives_the_default_of_one_mebibyte(string? value)
    {
        Assert.Equal(1048576, RequestLimits.FromSetting(value).MaxRequestBytes);
        Assert.Equal(1048576, RequestLimits.DefaultMaxRequestBytes);
    }

    [Theory]
    [InlineData("2048", 2048)]
    [InlineData(" 2048 ", 2048)]
    [InlineData("1", 1)]
    public void Setting_sets_the_limit(string value, long expected)
    {
        Assert.Equal(expected, RequestLimits.FromSetting(value).MaxRequestBytes);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("1e6")]
    [InlineData("1MB")]
    [InlineData("abc")]
    public void Invalid_setting_stops_startup_with_the_setting_named(string value)
    {
        var error = Assert.Throws<InvalidOperationException>(() => RequestLimits.FromSetting(value));
        Assert.Contains("MAX_REQUEST_BYTES", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Body_at_the_limit_is_read_whole(bool sendLength)
    {
        var limits = new RequestLimits(100);
        var bytes = Enumerable.Range(0, 100).Select(i => (byte)i).ToArray();

        await using var body = await limits.ReadBodyAsync(Request(bytes, sendLength ? bytes.Length : null));

        Assert.NotNull(body);
        Assert.Equal(bytes, body.ToArray());
        Assert.Equal(0, body.Position);
    }

    [Fact]
    public async Task Body_over_the_limit_without_a_length_is_refused()
    {
        // A chunked request sends no Content-Length: the bytes are counted as they arrive.
        var limits = new RequestLimits(100);

        var body = await limits.ReadBodyAsync(Request(new byte[101], contentLength: null));

        Assert.Null(body);
    }

    [Fact]
    public async Task Body_over_the_limit_is_counted_across_reads()
    {
        // Larger than one 80 KiB read buffer, so the limit is checked across several reads.
        var limits = new RequestLimits(200_000);

        Assert.NotNull(await limits.ReadBodyAsync(Request(new byte[200_000], contentLength: null)));
        Assert.Null(await limits.ReadBodyAsync(Request(new byte[200_001], contentLength: null)));
    }

    [Fact]
    public async Task Declared_length_over_the_limit_is_refused_without_reading_the_body()
    {
        var limits = new RequestLimits(100);
        var context = new DefaultHttpContext();
        context.Request.ContentLength = 101;
        context.Request.Body = new UnreadableStream();

        var body = await limits.ReadBodyAsync(context.Request);

        Assert.Null(body);
    }

    [Fact]
    public void Too_large_is_413_with_an_error_naming_the_limit()
    {
        var result = new RequestLimits(1048576).TooLarge();

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, result.StatusCode);
        var error = result.Value?.GetType().GetProperty("error")?.GetValue(result.Value) as string;
        Assert.NotNull(error);
        Assert.Contains("1048576", error);
    }

    private static HttpRequest Request(byte[] bytes, long? contentLength)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(bytes);
        context.Request.ContentLength = contentLength;
        return context.Request;
    }

    /// <summary>Fails the test if anything reads it: proves an oversized body is never read.</summary>
    private sealed class UnreadableStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("The body was read.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The body was read.");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
