using System.ComponentModel;
using ModelContextProtocol.Server;

namespace TianShiTools.McpServer.Resources;

[McpServerResourceType]
public class EndfieldSkillResources
{
    private readonly HttpClient _http;

    public EndfieldSkillResources(HttpClient http)
    {
        _http = http;
    }

    [McpServerResource(Name = "endfield://guide", Title = "Endfield 数据查询编排指南")]
    [Description("数据模型约定、跨工具工作流编排、领域边界条件")]
    public string GetGuide() => """
# Endfield 数据查询指南

## 数据模型

### 表结构
所有数据表均为 `{ [key: string]: any }` 格式的字典。
表名统一使用 `*Table` 后缀（CharacterTable、ItemTable、WeaponBasicTable 等）。

### 主键规律
表记录以字符串为键，具有有意义的前缀格式：

| 前缀 | 表 | 示例 |
|---|---|---|
| `chr_` | CharacterTable | `chr_0002_endminm` |
| `wpn_` | WeaponBasicTable | `wpn_sword_0003` |
| `item_` | ItemTable | `item_quartz_sand` |
| `buff_` | BuffTable | `buff_common_auto_recover_main_sp` |
| `gem_` | GemTable | `gem_pistol_0001_63` |
| `sk_` / `wpn_attr_` | (武器技能) | `sk_wpn_sword_0003` |

### 文本/国际化机制
所有可本地化文本使用 `{ id: int64, text: "" }` 结构。
`id` 是带符号 64 位整数，对应 I18nTextTable_{LOCALE} 中的键。
直接在表中读到 `"text": ""` 是正常行为——文本通过国际化系统解析。

### 跨表关联
| 源表 | 字段 | 目标 |
|---|---|---|
| CharacterTable | `defaultWeaponId` | WeaponBasicTable |
| CharacterTable | `charBattleTagIds[]` | CharBattleTagTable |
| CharacterTable | `charTypeId` | CharTypeTable |
| CharacterTable | `profileRecord[].recordID` | RecordTable |
| CharacterTable | `profileVoice[].voId` | VoiceIdConflictTable |
| WeaponBasicTable | `weaponSkillList[]` | 武器技能配置 |
| ItemTable | `outcomeItemIds[]` | ItemTable（自引用，合成配方） |
| ItemTable | `iconId` | Bundle 资源（图标贴图路径） |

### Bundle 资源目录结构
```
assets/beyond/
├── initialassets/    （初始资源）
│   └── ui/sprites/
│       ├── keyicon/
│       └── ...
├── dynamicassets/    （动态资源）
│   └── gameplay/
│       └── ui/sprites/
│           ├── itemicon/
│           ├── itemiconbig/
│           ├── skillicon/
│           ├── charroundicon/
│           ├── factory/
│           ├── monstericon/
│           └── ...
└── arts/             （美术资源）
    └── ui/sprites/
```

## 推荐工作流

### 查角色/实体数据
1. 列出表名 → 发现有哪些表可用
2. 查看表内键 → 确认目标 ID 是否存在（如 `chr_0002_endminm`）
3. 获取单条记录 → 拿到完整数据（优先于全表拉取）
4. 如需翻译 → 用记录中的 `{ id, text }` 字段的 int64 id 搜索国际化文本

### 查文本翻译
1. 已知具体 int64 键 → `GetI18nText(CN, -3933099068640728245)`  返回 "紫晶矿"
2. 模糊搜索 → `SearchI18n(table, regex)` 用正则匹配文本
3. 跨表搜索 → 指定 `all` 搜索所有 I18nTextTable

### 查游戏资源
1. 关键字搜资源路径 → `SearchBundle("skillicon", ".png")` 搜索技能图标
2. 获取下载地址 → `GetBundleFileUrl("assets/beyond/dynamicassets/gameplay/ui/sprites/skillicon/icon_combo_skill_seraph_01.png")`
3. 按需浏览目录 → `GetBundleTree("assets/beyond/dynamicassets/gameplay/ui/sprites")`

### 查全表（谨慎使用）
- 单条查询 GetTableRecord 能满足绝大多数场景
- GetTableAll 返回全量数据，只在确认需要全量且上下文足够时使用
- GetTableBrief 可快速预览结构（返回 404 表示该表不支持 brief）

## 边界条件
- 下载文件仅 `.png` 和 `.tga` 格式支持，其他格式返回 404
- 所有表名、键名均大小写敏感
- 搜索结果为空不表数据不存在，可调整正则后重试
- 部分表无 brief 数据（返回 404），属正常行为
""";

    [McpServerResource(Name = "endfield://openapi", Title = "Endfield API 完整规范 (OpenAPI 3.1)")]
    [Description("OpenAPI 规范 JSON，包含所有端点的路径、参数、请求方式和响应格式")]
    public async Task<string> GetOpenApiSpec(CancellationToken cancellationToken)
    {
        return await _http.GetStringAsync("/openapi/v1.json", cancellationToken);
    }
}
