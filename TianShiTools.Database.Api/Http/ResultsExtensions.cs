using System.Text.Json;
using Microsoft.Net.Http.Headers;

namespace TianShiTools.Database.Api.Http;

public static class ResultsExtensions
{
    extension(Results)
    {
        public static IResult JsonAsFile<T>(T data, string? fileName, string? etag = null)
        {
            return Results.Stream(
                (stream) => JsonSerializer.SerializeAsync(stream, data), 
                "application/json",
                fileName,
                lastModified: DateTimeOffset.MinValue,
                entityTag: etag is { Length: > 0 } ? EntityTagHeaderValue.Parse($"\"{etag}\"") : null);
        }
    }
}
