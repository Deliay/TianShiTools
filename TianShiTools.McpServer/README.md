# TianShiTools.McpServer

MCP server for querying **Arknights: Endfield** game data. Provides access to data tables, localized text, and game assets via the [fffdan API](https://endfield-assets.fffdan.com/openapi/v1.json).

## Tools

Wraps the fffdan API as callable MCP tools:

| Category | Tools | Description |
|---|---|---|
| **Game** | `GetGameVersion` | Current game version |
| **DataTable** | `GetTableNames`, `GetTableKeys`, `GetTableRecord`, `GetTableAll`, `GetTableBrief` | Browse and query game data tables |
| **I18n** | `GetI18nLanguages`, `GetI18nText`, `SearchI18n` | Localized text lookup and regex search |
| **Assets** | `GetVfsBlockTypes`, `GetVfsBlockFiles`, `GetBundleTree`, `GetBundleFiles`, `GetBundleFileUrl`, `SearchBundle`, `GetExtractableTypes` | Browse, search, and download game assets |

## Resources

| URI | Description |
|---|---|
| `endfield://guide` | Data model conventions, cross-table relationships, orchestration workflows |
| `endfield://openapi` | Raw OpenAPI 3.1 spec of the underlying API |

## Architecture

```
OpenAPI spec (authoritative)
    │
    ├──→ Tools          Action layer: each endpoint as a callable MCP tool
    │
    ├──→ Resources      Reference layer: guide + OpenAPI spec for LLM discovery
    │
    └──→ SKILL.md       (opencode agent only) Orchestration strategies
```

## Local development

```json
{
  "servers": {
    "TianShiTools.McpServer": {
      "type": "stdio",
      "command": "dotnet",
      "args": ["run", "--project", "<path-to>/TianShiTools.McpServer"]
    }
  }
}
```

## Dependencies

- [ModelContextProtocol](https://www.nuget.org/packages/ModelContextProtocol) — MCP C# SDK
- [TianShiTools.Database](../TianShiTools.Database) — HTTP client with retry handling
