using System.ComponentModel;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using ModelContextProtocol.Server;
using TianShiTools.Database;

namespace TianShiTools.McpServer.Tools;

[McpServerToolType]
internal class EndfieldTools
{
    private readonly HttpClient _http;
    private readonly IMemoryCache _cache;
    private static readonly MemoryCacheEntryOptions CacheOptions = new()
    {
        AbsoluteExpiration = DateTimeOffset.MaxValue,
    };

    public EndfieldTools(HttpClient http, IMemoryCache cache)
    {
        _http = http;
        _cache = cache;
    }

    [McpServerTool]
    [Description("获取明日方舟终末地当前游戏版本号，返回格式如 initial_{version}-main_{version}")]
    public async Task<string> GetGameVersion(CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync("game-version", async _ =>
        {
            return await _http.GetStringAsync("/version", cancellationToken);
        }, CacheOptions) ?? "";
    }

    [McpServerTool]
    [Description("获取所有可用的数据表名称列表，返回精简后的表名（不含路径和扩展名）")]
    public async Task<string[]> GetTableNames(CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync("table-names", async _ =>
        {
            var result = await _http.GetFromJsonAsync<string[]>("/vfs/Table", cancellationToken);
            return result?.Select(p => Path.GetFileNameWithoutExtension(p) ?? p).ToArray() ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("获取指定数据表的所有主键列表，主键通常具有有意义的前缀（如 chr_、wpn_、item_、buff_、gem_ 等）")]
    public async Task<string[]> GetTableKeys(
        [Description("数据表名称，例如 CharacterTable")] string table,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"table-keys:{table}", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>($"/table/{table}", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("获取指定数据表中指定主键的单条记录，返回完整的 JSON 对象")]
    public async Task<JsonElement> GetTableRecord(
        [Description("数据表名称，例如 CharacterTable")] string table,
        [Description("记录主键，例如 chr_0002_endminm")] string key,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"table-record:{table}:{key}", async _ =>
        {
            return await _http.GetFromJsonAsync<JsonElement>($"/table/{table}/{key}", cancellationToken);
        }, CacheOptions);
    }

    [McpServerTool]
    [Description("获取指定数据表的完整数据。注意：数据量可能极大，通常优先使用 GetTableRecord 单条查询")]
    public async Task<JsonElement> GetTableAll(
        [Description("数据表名称，例如 CharacterTable")] string table,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"table-all:{table}", async _ =>
        {
            return await _http.GetFromJsonAsync<JsonElement>($"/table/{table}/all", cancellationToken);
        }, CacheOptions);
    }

    [McpServerTool]
    [Description("获取指定数据表的摘要信息（仅部分表支持，返回404则是不支持）")]
    public async Task<JsonElement> GetTableBrief(
        [Description("数据表名称，例如 CharacterTable")] string table,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"table-brief:{table}", async _ =>
        {
            return await _http.GetFromJsonAsync<JsonElement>($"/table/{table}/brief", cancellationToken);
        }, CacheOptions);
    }

    [McpServerTool]
    [Description("获取所有可用的国际化语言代码列表，如 CN（中文）、EN（英文）、JP（日文）等")]
    public async Task<string[]> GetI18nLanguages(CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync("i18n-languages", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>("/i18n", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("根据语言代码和 int64 键值获取对应的国际化文本。键值从数据表记录中的 { id, text } 字段获取，为带符号 64 位整数")]
    public async Task<string> GetI18nText(
        [Description("语言代码，例如 CN、EN、JP")] string locale,
        [Description("国际化文本键值（int64），例如 -3933099068640728245")] string key,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"i18n-text:{locale}:{key}", async _ =>
        {
            return await _http.GetStringAsync($"/i18n/{locale}/{key}", cancellationToken);
        }, CacheOptions) ?? "";
    }

    [McpServerTool]
    [Description("在 I18nTextTable 中搜索文本内容。searchTables 指定要搜索的表名（如 CharacterTable），或 all 搜索所有已加载的国际化表。criteria 为正则表达式")]
    public async Task<string> SearchI18n(
        [Description("要搜索的表名（如 CharacterTable），或 all 搜索所有国际化表")] string searchTables,
        [Description("正则表达式，例如 治疗.*范围")] string criteria,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"i18n-search:{searchTables}:{criteria}", async _ =>
        {
            return await _http.GetStringAsync($"/i18n/search/{searchTables}/{criteria}", cancellationToken);
        }, CacheOptions) ?? "";
    }

    [McpServerTool]
    [Description("获取虚拟文件系统（VFS）中所有可用的块类型。常见类型：Bundle（游戏资源包）、Table（数据表）、Audio（音频）、Video（视频）等")]
    public async Task<string[]> GetVfsBlockTypes(CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync("vfs-block-types", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>("/vfs", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("获取指定VFS块类型下的所有文件列表")]
    public async Task<string[]> GetVfsBlockFiles(
        [Description("块类型名称，例如 Bundle")] string blockType,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"vfs-block-files:{blockType}", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>($"/vfs/{blockType}", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("获取指定目录下的 Bundle 文件目录树结构。路径以 assets/beyond/ 开头，如 assets/beyond/dynamicassets/gameplay/ui/sprites")]
    public async Task<string[]> GetBundleTree(
        [Description("文件夹路径，例如 assets/beyond/dynamicassets/gameplay/ui/sprites")] string folder,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"bundle-tree:{folder}", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>($"/vfs/Bundle/tree/{folder}", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("获取指定文件夹下的所有 Bundle 文件列表")]
    public async Task<string[]> GetBundleFiles(
        [Description("文件夹路径，例如 assets/beyond/dynamicassets/gameplay/ui/sprites/itemicon")] string folder,
        CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync($"bundle-files:{folder}", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>($"/vfs/Bundle/files/{folder}", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("根据 Bundle 文件路径生成可直接下载的 URL。路径格式如 assets/beyond/dynamicassets/gameplay/ui/sprites/skillicon/icon_combo_skill_seraph_01.png")]
    public string GetBundleFileUrl(
        [Description("文件路径，例如 assets/beyond/dynamicassets/gameplay/ui/sprites/skillicon/icon_combo_skill_seraph_01.png")] string filePath)
    {
        return new Uri(_http.BaseAddress!, $"/vfs/Bundle/file/{filePath}").ToString();
    }

    [McpServerTool]
    [Description("在 Bundle 中搜索匹配的文件，支持正则表达式，可选按后缀过滤。结果返回完整的 assets/ 路径")]
    public async Task<string[]> SearchBundle(
        [Description("搜索关键词或正则表达式，例如 skillicon")] string query,
        [Description("可选：按文件后缀过滤，例如 .png")] string? suffix = null,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = $"bundle-search:{query}:{suffix}";
        return await _cache.GetOrCreateAsync(cacheKey, async _ =>
        {
            var url = $"/vfs/Bundle/search/{query}";
            if (!string.IsNullOrEmpty(suffix))
                url += $"?suffix={suffix}";
            return await _http.GetFromJsonAsync<string[]>(url, cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }

    [McpServerTool]
    [Description("获取所有支持从Bundle提取的文件类型列表")]
    public async Task<string[]> GetExtractableTypes(CancellationToken cancellationToken)
    {
        return await _cache.GetOrCreateAsync("extractable-types", async _ =>
        {
            return await _http.GetFromJsonAsync<string[]>("/vfs/extractable_types", cancellationToken) ?? [];
        }, CacheOptions) ?? [];
    }
}
