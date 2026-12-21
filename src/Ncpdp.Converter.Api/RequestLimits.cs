using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Ncpdp.Converter.Api;

/// <summary>
/// The largest request body the API reads, in bytes. A larger body gets 413 without being read into
/// memory, so one oversized request cannot exhaust the host. The MAX_REQUEST_BYTES setting overrides
/// the default.
/// </summary>
public sealed record RequestLimits(long MaxRequestBytes)
{
    public const string Setting = "MAX_REQUEST_BYTES";
    public const long DefaultMaxRequestBytes = 1024 * 1024;

    public static RequestLimits FromSetting(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new RequestLimits(DefaultMaxRequestBytes);
        }

        if (!long.TryParse(value.Trim(), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var bytes) || bytes <= 0)
        {
            throw new InvalidOperationException($"{Setting}={value} is not a positive whole number of bytes.");
        }

        return new RequestLimits(bytes);
    }

    /// <summary>
    /// Reads the whole body, or returns null when it is larger than the limit. Checks Content-Length
    /// first, then counts bytes as they arrive, for chunked requests that send no length.
    /// </summary>
    public async Task<MemoryStream?> ReadBodyAsync(HttpRequest request)
    {
        if (request.ContentLength > MaxRequestBytes)
        {
            return null;
        }

        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await request.Body.ReadAsync(chunk)) > 0)
        {
            if (buffer.Length + read > MaxRequestBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        return buffer;
    }

    public ObjectResult TooLarge() => new(new { error = $"Request body is larger than the {MaxRequestBytes}-byte limit." })
    {
        StatusCode = StatusCodes.Status413PayloadTooLarge,
    };
}
