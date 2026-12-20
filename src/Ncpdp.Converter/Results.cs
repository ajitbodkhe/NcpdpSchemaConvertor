using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ncpdp.Converter;

/// <summary>Outcome of a conversion. Serializes as <c>converted</c> / <c>cannotConvert</c>.</summary>
[JsonConverter(typeof(OutcomeJsonConverter))]
public enum Outcome
{
    Converted,
    CannotConvert,
}

/// <summary>Why a message cannot convert. Serializes as its PascalCase name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReasonCode>))]
public enum ReasonCode
{
    MalformedXml,
    UnsupportedVersion,
    InconsistentVersion,
    InputSchemaInvalid,
    NoMapping,
    ConfigInvalid,
    OutputSchemaInvalid,
}

public sealed class OutcomeJsonConverter() : JsonStringEnumConverter<Outcome>(JsonNamingPolicy.CamelCase);

public sealed record ConversionResult(
    Outcome Outcome,
    string? SourceVersion,
    string TargetVersion,
    string? Transaction,
    string? Xml,
    IReadOnlyList<Warning> Warnings,
    IReadOnlyList<Reason> Reasons);

public sealed record Warning(string Code, string Path, string Message);

public sealed record Reason(
    ReasonCode Code,
    string Message,
    int? Line = null,
    int? Column = null,
    string? Path = null,
    string? File = null,
    string? Rule = null);

public sealed record DetectResult(
    string? SourceVersion,
    string? Transaction,
    IReadOnlyList<Reason> Reasons);

/// <summary>JSON options for results: camelCase properties, nulls kept.</summary>
public static class ConverterJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };
}
