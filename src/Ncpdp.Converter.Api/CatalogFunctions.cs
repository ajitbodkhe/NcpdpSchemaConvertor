using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;

namespace Ncpdp.Converter.Api;

public sealed record SampleInfo(string Id, string Version, string FileName);

/// <summary>GET /api/versions, GET /api/samples, GET /api/samples/{id} (REQ-22).</summary>
public sealed class CatalogFunctions(MessageConverter converter, RepositoryRoot root)
{
    [Function("Versions")]
    public IActionResult Versions(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "versions")] HttpRequest request) =>
        ConvertFunctions.Json(converter.Loader.LoadEnvelope().SupportedVersions);

    /// <summary>
    /// GET /api/samples lists the samples; GET /api/samples/{id} returns one as XML. One function
    /// serves both because the host matches the catch-all route for an empty id as well.
    /// </summary>
    [Function("Samples")]
    public async Task<IActionResult> Samples(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "samples/{*id}")] HttpRequest request,
        string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return ConvertFunctions.Json(ListSamples());
        }

        // Only ids from the list are served, so the id can never point outside samples/.
        var sample = ListSamples().FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.Ordinal));
        if (sample is null)
        {
            return new NotFoundResult();
        }

        var xml = await File.ReadAllTextAsync(Path.Combine(SamplesRoot, sample.Version, sample.FileName));
        return new ContentResult { Content = xml, ContentType = "application/xml; charset=utf-8", StatusCode = 200 };
    }

    private string SamplesRoot => Path.Combine(root.Path, "samples");

    private List<SampleInfo> ListSamples()
    {
        if (!Directory.Exists(SamplesRoot))
        {
            return [];
        }

        return Directory.EnumerateDirectories(SamplesRoot)
            .SelectMany(dir => Directory.EnumerateFiles(dir, "*.xml"))
            .Select(file => new SampleInfo(
                $"{Path.GetFileName(Path.GetDirectoryName(file))}/{Path.GetFileNameWithoutExtension(file)}",
                Path.GetFileName(Path.GetDirectoryName(file))!,
                Path.GetFileName(file)))
            .OrderBy(s => s.Id, StringComparer.Ordinal)
            .ToList();
    }
}
