using System.Text;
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
                entityTag: etag is { Length: > 0 } ? EntityTagHeaderValue.Parse($"\"{etag}\"") : null);
        }
        
        public static IResult TextAsFile(string data, string? fileName, string? etag = null)
        {
            return Results.Bytes(
                Encoding.UTF8.GetBytes(data),
                fileName,
                entityTag: etag is { Length: > 0 } ? EntityTagHeaderValue.Parse($"\"{etag}\"") : null);
        }
        
        public static IResult StreamAsFile(Stream stream, string? fileName, string? etag = null, string? contentType = null)
        {
            return Results.Stream(
                stream,
                contentType: contentType,
                fileDownloadName: fileName,
                entityTag: etag is { Length: > 0 } ? EntityTagHeaderValue.Parse($"\"{etag}\"") : null);
        }
    }
}
