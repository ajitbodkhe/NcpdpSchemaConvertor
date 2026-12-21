using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Ncpdp.Converter.Api;

public sealed record ConvertRequest(string? Xml, string? TargetVersion);

public sealed record DetectRequest(string? Xml);

/// <summary>POST /api/convert and POST /api/detect (REQ-15, REQ-17, AD-10).</summary>
public sealed class ConvertFunctions(IMessageConverter converter, RequestLimits limits, ILogger<ConvertFunctions> logger)
{
    [Function("Convert")]
    public async Task<IActionResult> Convert(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "convert")] HttpRequest request)
    {
        var (tooLarge, body) = await ReadBody<ConvertRequest>(request);
        if (tooLarge)
        {
            return limits.TooLarge();
        }

        if (body is null || string.IsNullOrEmpty(body.Xml))
        {
            return BadRequest();
        }

        var result = converter.Convert(body.Xml, body.TargetVersion);
        logger.LogInformation(
            "Conversion {Outcome} transaction={Transaction} direction={Source}-to-{Target} reasons=[{Reasons}]",
            result.Outcome, result.Transaction, result.SourceVersion, result.TargetVersion,
            string.Join(",", result.Reasons.Select(r => r.Code)));

        return Json(result);
    }

    [Function("Detect")]
    public async Task<IActionResult> Detect(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "detect")] HttpRequest request)
    {
        // contract.yaml defines no 400 for /detect: a missing, empty or unparseable body is empty input,
        // which the converter reports as a MalformedXml reason.
        var (tooLarge, body) = await ReadBody<DetectRequest>(request);
        if (tooLarge)
        {
            return limits.TooLarge();
        }

        return Json(converter.Detect(body?.Xml ?? string.Empty));
    }

    internal static JsonResult Json(object value) => new(value, ConverterJson.Options) { StatusCode = StatusCodes.Status200OK };

    private static BadRequestObjectResult BadRequest() => new(new { error = "Request body must be JSON with a non-empty 'xml' string." });

    /// <summary>TooLarge when the body is over the limit (413); otherwise Body, null when it is not valid JSON.</summary>
    private async Task<(bool TooLarge, T? Body)> ReadBody<T>(HttpRequest request) where T : class
    {
        await using var stream = await limits.ReadBodyAsync(request);
        if (stream is null)
        {
            return (true, null);
        }

        try
        {
            return (false, await JsonSerializer.DeserializeAsync<T>(stream, ConverterJson.Options));
        }
        catch (JsonException)
        {
            return (false, null);
        }
    }
}
