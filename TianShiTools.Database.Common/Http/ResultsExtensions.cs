using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace TianShiTools.Database.Common.Http;

public static class ResultsExtensions
{
    private static EntityTagHeaderValue? CreateETag(string? etag)
        => etag is { Length: > 0 } ? new EntityTagHeaderValue($"\"{etag}\"") : null;

    extension(Results)
    {
        public static IResult JsonAsFile<T>(T data, string? fileName, string? etag = null, CancellationToken cancellationToken = default)
        {
            return Results.Stream(
                (stream) => JsonSerializer.SerializeAsync(stream, data, cancellationToken: cancellationToken),
                "application/json",
                fileName,
                entityTag: CreateETag(etag));
        }

        public static IResult TextAsFile(string data, string? fileName, string? etag = null)
        {
            return Results.Bytes(
                Encoding.UTF8.GetBytes(data),
                contentType: "text/plain; charset=utf-8",
                fileDownloadName: fileName,
                entityTag: CreateETag(etag));
        }

        public static IResult StreamAsFile(Stream stream, string? fileName, string? etag = null, string? contentType = null)
        {
            return Results.Stream(
                stream,
                contentType: contentType,
                fileDownloadName: fileName,
                entityTag: CreateETag(etag));
        }
    }
}
