using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TianShiTools.Database.Cloudflare.Api.Indexing;

namespace TianShiTools.Database.Cloudflare.Api.Streaming;

/// <summary>
/// Pure streaming <see cref="Utf8JsonReader"/> / <see cref="Utf8JsonWriter"/> processors
/// that operate over chunked 64 KiB pooled buffers instead of materializing entire DataTable
/// or I18n <see cref="JsonDocument"/> DOM trees into RAM.
/// </summary>
public static class StreamingJsonProcessor
{
    private const int ChunkSize = 64 * 1024;

    private readonly record struct PathSegment(string? PropertyName, int ArrayIndex);

    /// <summary>
    /// Streams a top-level JSON object and yields <c>(key, value)</c> string pairs with O(1) memory.
    /// </summary>
    public static async IAsyncEnumerable<(string Key, string? Value)> EnumerateTopLevelStringPairsAsync(
        Stream jsonStream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        var state = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        var leftover = 0;
        var isFinalBlock = false;
        var depth = 0;
        string? currentKey = null;

        try
        {
            while (true)
            {
                if (!isFinalBlock)
                {
                    if (leftover == buffer.Length)
                    {
                        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, larger, 0, leftover);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    var read = await jsonStream.ReadAsync(buffer.AsMemory(leftover, buffer.Length - leftover), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0)
                        isFinalBlock = true;
                    else
                        leftover += read;
                }

                var pairs = new List<(string, string?)>();
                var consumed = ProcessStringPairsChunk(
                    buffer.AsSpan(0, leftover),
                    isFinalBlock,
                    ref state,
                    ref depth,
                    ref currentKey,
                    pairs);

                foreach (var pair in pairs)
                    yield return pair;

                if (consumed > 0)
                {
                    leftover -= consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }

                if (isFinalBlock && leftover == 0)
                    break;
                if (isFinalBlock && consumed == 0)
                    break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static int ProcessStringPairsChunk(
        ReadOnlySpan<byte> span,
        bool isFinalBlock,
        ref JsonReaderState state,
        ref int depth,
        ref string? currentKey,
        List<(string, string?)> output)
    {
        var reader = new Utf8JsonReader(span, isFinalBlock, state);
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    depth++;
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    depth--;
                    break;
                case JsonTokenType.PropertyName when depth == 1:
                    currentKey = reader.GetString();
                    break;
                case JsonTokenType.String when depth == 1 && currentKey is not null:
                    output.Add((currentKey, reader.GetString()));
                    currentKey = null;
                    break;
                case JsonTokenType.Null when depth == 1 && currentKey is not null:
                    output.Add((currentKey, null));
                    currentKey = null;
                    break;
                case JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False when depth == 1 && currentKey is not null:
                    output.Add((currentKey, Encoding.UTF8.GetString(reader.ValueSpan)));
                    currentKey = null;
                    break;
            }
        }

        state = reader.CurrentState;
        return (int)reader.BytesConsumed;
    }

    /// <summary>
    /// Streams a JSON object and writes a JSON array of its top-level keys to <paramref name="output"/>.
    /// </summary>
    public static async Task<bool> ExtractTopLevelKeysAsync(
        Stream jsonStream,
        Stream output,
        CancellationToken cancellationToken = default)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        var state = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        var leftover = 0;
        var isFinalBlock = false;
        var depth = 0;
        var startedRootObject = false;

        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();

        try
        {
            while (true)
            {
                if (!isFinalBlock)
                {
                    if (leftover == buffer.Length)
                    {
                        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, larger, 0, leftover);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    var read = await jsonStream.ReadAsync(buffer.AsMemory(leftover, buffer.Length - leftover), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0) isFinalBlock = true;
                    else leftover += read;
                }

                var consumed = ExtractKeysChunk(
                    buffer.AsSpan(0, leftover),
                    isFinalBlock,
                    ref state,
                    ref depth,
                    ref startedRootObject,
                    writer);

                if (writer.BytesPending >= 32 * 1024)
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

                if (consumed > 0)
                {
                    leftover -= consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }

                if (isFinalBlock && (leftover == 0 || consumed == 0))
                    break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return startedRootObject;
    }

    private static int ExtractKeysChunk(
        ReadOnlySpan<byte> span,
        bool isFinalBlock,
        ref JsonReaderState state,
        ref int depth,
        ref bool startedRootObject,
        Utf8JsonWriter writer)
    {
        var reader = new Utf8JsonReader(span, isFinalBlock, state);
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    if (depth == 0) startedRootObject = true;
                    depth++;
                    break;
                case JsonTokenType.StartArray:
                    depth++;
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    depth--;
                    break;
                case JsonTokenType.PropertyName when depth == 1:
                    writer.WriteStringValue(reader.ValueSpan);
                    break;
            }
        }

        state = reader.CurrentState;
        return (int)reader.BytesConsumed;
    }

    /// <summary>
    /// Streams a JSON object and extracts the single top-level property matching <paramref name="targetKey"/>
    /// directly into <paramref name="output"/> without parsing the rest of the file into DOM.
    /// </summary>
    public static async Task<bool> ExtractTopLevelPropertyAsync(
        Stream jsonStream,
        string targetKey,
        Stream output,
        CancellationToken cancellationToken = default)
    {
        var targetUtf8 = Encoding.UTF8.GetBytes(targetKey);
        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        var state = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        var leftover = 0;
        var isFinalBlock = false;
        var depth = 0;
        var capturing = false;
        var found = false;

        await using var writer = new Utf8JsonWriter(output);

        try
        {
            while (!found)
            {
                if (!isFinalBlock)
                {
                    if (leftover == buffer.Length)
                    {
                        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, larger, 0, leftover);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    var read = await jsonStream.ReadAsync(buffer.AsMemory(leftover, buffer.Length - leftover), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0) isFinalBlock = true;
                    else leftover += read;
                }

                var consumed = ExtractPropertyChunk(
                    buffer.AsSpan(0, leftover),
                    isFinalBlock,
                    targetUtf8,
                    ref state,
                    ref depth,
                    ref capturing,
                    ref found,
                    writer);

                if (writer.BytesPending >= 32 * 1024)
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

                if (consumed > 0)
                {
                    leftover -= consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }

                if (isFinalBlock && (leftover == 0 || consumed == 0))
                    break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (found)
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

        return found;
    }

    private static int ExtractPropertyChunk(
        ReadOnlySpan<byte> span,
        bool isFinalBlock,
        ReadOnlySpan<byte> targetUtf8,
        ref JsonReaderState state,
        ref int depth,
        ref bool capturing,
        ref bool found,
        Utf8JsonWriter writer)
    {
        var reader = new Utf8JsonReader(span, isFinalBlock, state);
        while (reader.Read())
        {
            if (capturing)
            {
                WriteCurrentToken(ref reader, writer);
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                {
                    depth++;
                }
                else if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
                {
                    depth--;
                    if (depth == 1)
                    {
                        capturing = false;
                        found = true;
                        break;
                    }
                }
                else if (depth == 1)
                {
                    // Primitive top-level property value
                    capturing = false;
                    found = true;
                    break;
                }

                continue;
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    depth++;
                    break;
                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    depth--;
                    break;
                case JsonTokenType.PropertyName when depth == 1 && reader.ValueTextEquals(targetUtf8):
                    capturing = true;
                    break;
            }
        }

        state = reader.CurrentState;
        return (int)reader.BytesConsumed;
    }

    /// <summary>
    /// Streams a DataTable JSON and extracts brief summary objects for supported tables
    /// (<c>CharacterTable</c>, <c>WeaponBasicTable</c>, <c>ItemTable</c>) without loading full DOM.
    /// </summary>
    public static async Task<bool> ExtractBriefListAsync(
        Stream jsonStream,
        string tableName,
        Stream output,
        CancellationToken cancellationToken = default)
    {
        HashSet<string>? allowedFields = tableName switch
        {
            "CharacterTable" => ["charId", "name", "rarity", "charTypeId", "profession", "weaponType", "sortOrder", "mainAttrType", "subAttrType"],
            "WeaponBasicTable" => ["weaponId", "rarity", "weaponType"],
            "ItemTable" => ["id", "iconId", "name", "rarity", "showingType", "type", "sortId1", "sortId2"],
            _ => null,
        };

        if (allowedFields is null)
            return false;

        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        var state = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        var leftover = 0;
        var isFinalBlock = false;
        var depth = 0;
        var copyFieldDepth = -1;
        var count = 0;

        await using var writer = new Utf8JsonWriter(output);
        writer.WriteStartArray();

        try
        {
            while (true)
            {
                if (!isFinalBlock)
                {
                    if (leftover == buffer.Length)
                    {
                        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, larger, 0, leftover);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    var read = await jsonStream.ReadAsync(buffer.AsMemory(leftover, buffer.Length - leftover), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0) isFinalBlock = true;
                    else leftover += read;
                }

                var consumed = ExtractBriefChunk(
                    buffer.AsSpan(0, leftover),
                    isFinalBlock,
                    allowedFields,
                    ref state,
                    ref depth,
                    ref copyFieldDepth,
                    ref count,
                    writer);

                if (writer.BytesPending >= 32 * 1024)
                    await writer.FlushAsync(cancellationToken).ConfigureAwait(false);

                if (consumed > 0)
                {
                    leftover -= consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }

                if (isFinalBlock && (leftover == 0 || consumed == 0))
                    break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        writer.WriteEndArray();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return count > 0;
    }

    private static int ExtractBriefChunk(
        ReadOnlySpan<byte> span,
        bool isFinalBlock,
        HashSet<string> allowedFields,
        ref JsonReaderState state,
        ref int depth,
        ref int copyFieldDepth,
        ref int count,
        Utf8JsonWriter writer)
    {
        var reader = new Utf8JsonReader(span, isFinalBlock, state);
        while (reader.Read())
        {
            if (copyFieldDepth >= 0)
            {
                WriteCurrentToken(ref reader, writer);
                if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                {
                    depth++;
                }
                else if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
                {
                    depth--;
                    if (depth == copyFieldDepth)
                        copyFieldDepth = -1;
                }
                else if (depth == copyFieldDepth)
                {
                    copyFieldDepth = -1;
                }

                continue;
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    depth++;
                    if (depth == 2)
                    {
                        writer.WriteStartObject();
                        count++;
                    }
                    break;
                case JsonTokenType.EndObject:
                    if (depth == 2)
                        writer.WriteEndObject();
                    depth--;
                    break;
                case JsonTokenType.StartArray:
                    depth++;
                    break;
                case JsonTokenType.EndArray:
                    depth--;
                    break;
                case JsonTokenType.PropertyName when depth == 2:
                    var propName = reader.GetString();
                    if (propName is not null && allowedFields.Contains(propName))
                    {
                        writer.WritePropertyName(propName);
                        copyFieldDepth = depth;
                    }
                    break;
            }
        }

        state = reader.CurrentState;
        return (int)reader.BytesConsumed;
    }

    /// <summary>
    /// Streams any JSON (full table or single record) and collects all <c>id</c> values inside
    /// two-property I18n reference objects <c>{"id": number, "text": string}</c>.
    /// </summary>
    public static async Task<HashSet<long>> CollectI18nRefIdsAsync(
        Stream jsonStream,
        CancellationToken cancellationToken = default)
    {
        var refIds = new HashSet<long>();
        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        var state = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        var leftover = 0;
        var isFinalBlock = false;

        // Track lightweight per-object state on a stack
        var objStack = new List<I18nObjCandidate>(16);

        try
        {
            while (true)
            {
                if (!isFinalBlock)
                {
                    if (leftover == buffer.Length)
                    {
                        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, larger, 0, leftover);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    var read = await jsonStream.ReadAsync(buffer.AsMemory(leftover, buffer.Length - leftover), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0) isFinalBlock = true;
                    else leftover += read;
                }

                var consumed = CollectI18nRefIdsChunk(
                    buffer.AsSpan(0, leftover),
                    isFinalBlock,
                    ref state,
                    objStack,
                    refIds);

                if (consumed > 0)
                {
                    leftover -= consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }

                if (isFinalBlock && (leftover == 0 || consumed == 0))
                    break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return refIds;
    }

    private struct I18nObjCandidate
    {
        public bool IsObject;
        public bool Invalid;
        public int PropCount;
        public bool HasId;
        public bool HasText;
        public long Id;
        public byte PendingProp; // 1 = id, 2 = text, 3 = other
    }

    private static int CollectI18nRefIdsChunk(
        ReadOnlySpan<byte> span,
        bool isFinalBlock,
        ref JsonReaderState state,
        List<I18nObjCandidate> stack,
        HashSet<long> refIds)
    {
        var reader = new Utf8JsonReader(span, isFinalBlock, state);
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    if (stack.Count > 0 && stack[^1].IsObject)
                    {
                        var parent = stack[^1];
                        parent.Invalid = true;
                        stack[^1] = parent;
                    }
                    stack.Add(new I18nObjCandidate { IsObject = true });
                    break;

                case JsonTokenType.StartArray:
                    if (stack.Count > 0 && stack[^1].IsObject)
                    {
                        var parent = stack[^1];
                        parent.Invalid = true;
                        stack[^1] = parent;
                    }
                    stack.Add(new I18nObjCandidate { IsObject = false });
                    break;

                case JsonTokenType.EndObject:
                    if (stack.Count > 0)
                    {
                        var top = stack[^1];
                        stack.RemoveAt(stack.Count - 1);
                        if (top.IsObject && !top.Invalid && top.PropCount == 2 && top.HasId && top.HasText && top.Id != 0)
                        {
                            refIds.Add(top.Id);
                        }
                    }
                    break;

                case JsonTokenType.EndArray:
                    if (stack.Count > 0)
                        stack.RemoveAt(stack.Count - 1);
                    break;

                case JsonTokenType.PropertyName when stack.Count > 0 && stack[^1].IsObject:
                    var cur = stack[^1];
                    cur.PropCount++;
                    if (cur.PropCount > 2)
                    {
                        cur.Invalid = true;
                        cur.PendingProp = 3;
                    }
                    else if (reader.ValueTextEquals("id"u8))
                    {
                        cur.PendingProp = 1;
                    }
                    else if (reader.ValueTextEquals("text"u8))
                    {
                        cur.PendingProp = 2;
                    }
                    else
                    {
                        cur.Invalid = true;
                        cur.PendingProp = 3;
                    }
                    stack[^1] = cur;
                    break;

                case JsonTokenType.Number when stack.Count > 0 && stack[^1].IsObject:
                    var numCur = stack[^1];
                    if (numCur.PendingProp == 1 && reader.TryGetInt64(out var parsedId))
                    {
                        numCur.HasId = true;
                        numCur.Id = parsedId;
                    }
                    else
                    {
                        numCur.Invalid = true;
                    }
                    numCur.PendingProp = 0;
                    stack[^1] = numCur;
                    break;

                case JsonTokenType.String when stack.Count > 0 && stack[^1].IsObject:
                    var strCur = stack[^1];
                    if (strCur.PendingProp == 2)
                    {
                        strCur.HasText = true;
                    }
                    else
                    {
                        strCur.Invalid = true;
                    }
                    strCur.PendingProp = 0;
                    stack[^1] = strCur;
                    break;

                default:
                    if (stack.Count > 0 && stack[^1].IsObject && stack[^1].PendingProp != 0)
                    {
                        var otherCur = stack[^1];
                        otherCur.Invalid = true;
                        otherCur.PendingProp = 0;
                        stack[^1] = otherCur;
                    }
                    break;
            }
        }

        state = reader.CurrentState;
        return (int)reader.BytesConsumed;
    }

    /// <summary>
    /// Streams an <c>I18nTextTable_{locale}.json</c> file and adds all IDs whose text matches <paramref name="regex"/>.
    /// </summary>
    public static async Task ScanMatchingI18nIdsAsync(
        Stream i18nJsonStream,
        Regex regex,
        HashSet<long> matchedIds,
        CancellationToken cancellationToken = default)
    {
        await foreach (var (idKey, text) in EnumerateTopLevelStringPairsAsync(i18nJsonStream, cancellationToken))
        {
            if (text is not null && regex.IsMatch(text) && long.TryParse(idKey, out var id))
            {
                matchedIds.Add(id);
            }
        }
    }

    /// <summary>
    /// Streams a DataTable JSON and locates all JSONPath entries containing an <c>"id"</c> property
    /// in <paramref name="matchedIds"/> with constant memory overhead.
    /// </summary>
    public static async Task SearchI18nIdsInTableAsync(
        Stream tableJsonStream,
        string tableName,
        HashSet<long> matchedIds,
        List<CloudflareI18nSearchResult> results,
        CancellationToken cancellationToken = default)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(ChunkSize);
        var state = new JsonReaderState(new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip });
        var leftover = 0;
        var isFinalBlock = false;

        var containerStack = new List<SearchFrame>(16);
        var pathBuilder = new StringBuilder(128);
        string? pendingProp = null;

        try
        {
            while (true)
            {
                if (!isFinalBlock)
                {
                    if (leftover == buffer.Length)
                    {
                        var larger = ArrayPool<byte>.Shared.Rent(buffer.Length * 2);
                        Buffer.BlockCopy(buffer, 0, larger, 0, leftover);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    var read = await tableJsonStream.ReadAsync(buffer.AsMemory(leftover, buffer.Length - leftover), cancellationToken)
                        .ConfigureAwait(false);
                    if (read == 0) isFinalBlock = true;
                    else leftover += read;
                }

                var consumed = SearchTableChunk(
                    buffer.AsSpan(0, leftover),
                    isFinalBlock,
                    tableName,
                    matchedIds,
                    ref state,
                    containerStack,
                    ref pendingProp,
                    pathBuilder,
                    results);

                if (consumed > 0)
                {
                    leftover -= consumed;
                    if (leftover > 0)
                        Buffer.BlockCopy(buffer, consumed, buffer, 0, leftover);
                }

                if (isFinalBlock && (leftover == 0 || consumed == 0))
                    break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private struct SearchFrame
    {
        public bool IsArray;
        public string? PropertyName;
        public int ArrayIndex;
        public int NextChildIndex;
    }

    private static int SearchTableChunk(
        ReadOnlySpan<byte> span,
        bool isFinalBlock,
        string tableName,
        HashSet<long> matchedIds,
        ref JsonReaderState state,
        List<SearchFrame> stack,
        ref string? pendingProp,
        StringBuilder pathBuilder,
        List<CloudflareI18nSearchResult> results)
    {
        var reader = new Utf8JsonReader(span, isFinalBlock, state);
        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                    PushContainer(stack, isArray: false, ref pendingProp);
                    break;

                case JsonTokenType.StartArray:
                    PushContainer(stack, isArray: true, ref pendingProp);
                    break;

                case JsonTokenType.EndObject:
                case JsonTokenType.EndArray:
                    if (stack.Count > 0)
                        stack.RemoveAt(stack.Count - 1);
                    pendingProp = null;
                    break;

                case JsonTokenType.PropertyName:
                    pendingProp = reader.GetString();
                    break;

                case JsonTokenType.Number:
                    if (string.Equals(pendingProp, "id", StringComparison.Ordinal)
                        && stack.Count > 1
                        && reader.TryGetInt64(out var id)
                        && matchedIds.Contains(id))
                    {
                        results.Add(new CloudflareI18nSearchResult(tableName, BuildSearchPath(stack, pathBuilder), id));
                    }
                    AdvanceArrayParent(stack, ref pendingProp);
                    break;

                default:
                    AdvanceArrayParent(stack, ref pendingProp);
                    break;
            }
        }

        state = reader.CurrentState;
        return (int)reader.BytesConsumed;
    }

    private static void PushContainer(List<SearchFrame> stack, bool isArray, ref string? pendingProp)
    {
        if (stack.Count > 0 && stack[^1].IsArray)
        {
            var parent = stack[^1];
            var idx = parent.NextChildIndex++;
            stack[^1] = parent;
            stack.Add(new SearchFrame { IsArray = isArray, PropertyName = null, ArrayIndex = idx });
        }
        else
        {
            stack.Add(new SearchFrame { IsArray = isArray, PropertyName = pendingProp, ArrayIndex = -1 });
        }

        pendingProp = null;
    }

    private static void AdvanceArrayParent(List<SearchFrame> stack, ref string? pendingProp)
    {
        if (stack.Count > 0 && stack[^1].IsArray)
        {
            var parent = stack[^1];
            parent.NextChildIndex++;
            stack[^1] = parent;
        }
        pendingProp = null;
    }

    private static string BuildSearchPath(List<SearchFrame> stack, StringBuilder sb)
    {
        sb.Clear();
        sb.Append('$');
        // Skip index 0 (root object)
        for (var i = 1; i < stack.Count; i++)
        {
            var frame = stack[i];
            if (frame.PropertyName is not null)
                sb.Append('.').Append(frame.PropertyName);
            else if (frame.ArrayIndex >= 0)
                sb.Append('[').Append(frame.ArrayIndex).Append(']');
        }
        return sb.ToString();
    }

    private static void WriteCurrentToken(ref Utf8JsonReader reader, Utf8JsonWriter writer)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
                writer.WriteStartObject();
                break;
            case JsonTokenType.EndObject:
                writer.WriteEndObject();
                break;
            case JsonTokenType.StartArray:
                writer.WriteStartArray();
                break;
            case JsonTokenType.EndArray:
                writer.WriteEndArray();
                break;
            case JsonTokenType.PropertyName:
                writer.WritePropertyName(reader.ValueSpan);
                break;
            case JsonTokenType.String:
                writer.WriteStringValue(reader.GetString());
                break;
            case JsonTokenType.Number:
                writer.WriteRawValue(reader.ValueSpan, skipInputValidation: true);
                break;
            case JsonTokenType.True:
                writer.WriteBooleanValue(true);
                break;
            case JsonTokenType.False:
                writer.WriteBooleanValue(false);
                break;
            case JsonTokenType.Null:
                writer.WriteNullValue();
                break;
        }
    }
}
