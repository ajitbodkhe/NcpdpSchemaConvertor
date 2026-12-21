using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Ncpdp.Converter.Mapping;

namespace Ncpdp.Converter.Api;

/// <summary>GET /api/mappings, GET /api/mappings/{id}, PUT /api/mappings/{id} (REQ-18 to REQ-20, AD-11).</summary>
public sealed class MappingFunctions(MappingStore store, RequestLimits limits)
{
    /// <summary>
    /// GET /api/mappings lists the files; GET /api/mappings/{id} returns one. One function serves
    /// both because the host matches the catch-all route for an empty id as well.
    /// </summary>
    [Function("Mappings")]
    public IActionResult Get(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "mappings/{*id}")] HttpRequest request,
        string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return ConvertFunctions.Json(store.List());
        }

        var read = store.Read(id);
        return read.Status switch
        {
            MappingStoreStatus.NotFound => new NotFoundResult(),
            MappingStoreStatus.Invalid => Unprocessable(new { reasons = read.Reasons, raw = read.Raw }),
            _ => new ContentResult { Content = read.Raw, ContentType = "application/json; charset=utf-8", StatusCode = 200 },
        };
    }

    [Function("SaveMapping")]
    public async Task<IActionResult> Put(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "mappings/{*id}")] HttpRequest request,
        string? id)
    {
        await using var body = await limits.ReadBodyAsync(request);
        if (body is null)
        {
            return limits.TooLarge();
        }

        using var reader = new StreamReader(body);
        var json = reader.ReadToEnd();
        var saved = store.Save(id, json);
        return saved.Status switch
        {
            MappingStoreStatus.NotFound => new NotFoundResult(),
            MappingStoreStatus.Invalid => Unprocessable(new { reasons = saved.Reasons }),
            MappingStoreStatus.WriteFailed => new ObjectResult(new { error = saved.Reasons[0].Message })
            {
                StatusCode = StatusCodes.Status500InternalServerError,
            },
            _ => new NoContentResult(),
        };
    }

    private static JsonResult Unprocessable(object value) =>
        new(value, ConverterJson.Options) { StatusCode = StatusCodes.Status422UnprocessableEntity };
}
