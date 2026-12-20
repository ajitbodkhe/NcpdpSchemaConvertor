using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Ncpdp.Converter.Api;

public sealed record ConvertRequest(string? Xml, string? TargetVersion);

public sealed record DetectRequest(string? Xml);

/// <summary>POST /api/convert and POST /api/detect (REQ-15, REQ-17, AD-10).</summary>
public sealed class ConvertFunctions(IMessageConverter converter, ILogger<ConvertFunctions> logger)
{
    [Function("Convert")]
    public async Task<IActionResult> Convert(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "convert")] HttpRequest request)
    {
        var body = await ReadBody<ConvertRequest>(request);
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
        var body = await ReadBody<DetectRequest>(request);
        return Json(converter.Detect(body?.Xml ?? string.Empty));
    }

    internal static JsonResult Json(object value) => new(value, ConverterJson.Options) { StatusCode = StatusCodes.Status200OK };

    private static BadRequestObjectResult BadRequest() => new(new { error = "Request body must be JSON with a non-empty 'xml' string." });

    private static async Task<T?> ReadBody<T>(HttpRequest request) where T : class
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(request.Body, ConverterJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
