# OperatorPreview.razor 迁移计划

## 概述

将 `TianShiTools.Web/Components/Pages/OperatorPreview.razor` 及其依赖的所有组件迁移到 `TianShiTools.Web.WebAssembly` 项目中。

### 迁移规则

| 原始 | 变换后 |
|------|--------|
| `@inject TextTable XXX` | `@inject KnownNetworkTextTable XXX` |
| `@inject XXXTable XXX` | `@inject NetworkDataTable<XXXTable, XXXTableList> XXX` |
| `Table[key]` | `await Table.GetValueAsync(key)` |
| `Table.RealCharacters` | `await Table.GetAllAsync()` |
| `@rendermode InteractiveServer` | **删除** |
| `@using TianShiTools.Web.Components.Endfield.Skills` | `@using TianShiTools.Web.WebAssembly.Components.Skills` |
| `src="assets/@(context.Avatar).webp"` (AttributeType) | `src="@(RemoteAssets.GetAttributeIconUrl(context))"` |

---

## 迁移文件清单 (共29个文件)

### 布局组件 (3个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Layout/ListContentPanelLayout.razor` | `Components/Layout/ListContentPanelLayout.razor` |
| `Components/Layout/GroupedList.razor` | `Components/Layout/GroupedList.razor` |
| `Components/Layout/GroupedListRarityItem.razor` | `Components/Layout/GroupedListRarityItem.razor` |

### 通用组件 (4个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/CommonRarity.razor` | `Components/Common/CommonRarity.razor` |
| `Components/Fluent/FluentTitleBadge.razor` | `Components/Common/FluentTitleBadge.razor` |
| `Components/Endfield/Items/SelectorItem.razor` | `Components/Shared/SelectorItem.razor` |
| `Components/Endfield/Items/TipsIcon.razor` | `Components/Shared/TipsIcon.razor` |

### Items组件 (4个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/Items/ItemIcon.razor` | `Components/Items/ItemIcon.razor` |
| `Components/Endfield/Items/ItemList.razor` | `Components/Items/ItemList.razor` |
| `Components/Endfield/Items/ItemPanel.razor` | `Components/Items/ItemPanel.razor` |
| `Components/Endfield/Items/ItemTooltip.razor` | `Components/Items/ItemTooltip.razor` |

### Skills组件 (1个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/Skills/SkillGroupIcon.razor` | `Components/Skills/SkillGroupIcon.razor` |

### Activities组件 (1个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/Activities/RewardPanel.razor` | `Components/Activities/RewardPanel.razor` |

### Weapons组件 (1个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/Weapons/WeaponSkillPanel.razor` | `Components/Weapons/WeaponSkillPanel.razor` |

### Operators组件 (11个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/Operators/OperatorPanel.razor` | `Components/Operators/OperatorPanel.razor` |
| `Components/Endfield/Operators/OperatorLibraryPanel.razor` | `Components/Operators/OperatorLibraryPanel.razor` |
| `Components/Endfield/Operators/OperatorGridSelector.razor` | `Components/Operators/OperatorGridSelector.razor` |
| `Components/Endfield/Operators/OperatorRaritySelector.razor` | `Components/Operators/OperatorRaritySelector.razor` |
| `Components/Endfield/Operators/OperatorProfessnionSelector.razor` | `Components/Operators/OperatorProfessnionSelector.razor` |
| `Components/Endfield/Operators/OperatorSelectorItem.razor` | `Components/Operators/OperatorSelectorItem.razor` |
| `Components/Endfield/Operators/OperatorPersona.razor` | `Components/Operators/OperatorPersona.razor` |
| `Components/Endfield/Operators/TalentCategoryLabel.razor` | `Components/Operators/TalentCategoryLabel.razor` |
| `Components/Endfield/Operators/TalentImage.razor` | `Components/Operators/TalentImage.razor` |
| `Components/Endfield/Operators/TalentLabel.razor` | `Components/Operators/TalentLabel.razor` |
| `Components/Endfield/Operators/OperatorPanelTalents.razor` | `Components/Operators/OperatorPanelTalents.razor` |
| `Components/Endfield/Operators/OperatorPanelSkill.razor` | `Components/Operators/OperatorPanelSkill.razor` |

### 页面 (1个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Pages/OperatorPreview.razor` | `Components/Pages/OperatorPreview.razor` |

### 辅助类 (1个)
| 源路径 | 目标路径 |
|--------|----------|
| `Components/Endfield/StringTemplateHelper.cs` | `Components/Shared/StringTemplateHelper.cs` |

---

## 迁移顺序

### 第1批：无依赖基础组件 (5个)
```
1. CommonRarity.razor
2. FluentTitleBadge.razor
3. SelectorItem.razor
4. TipsIcon.razor
5. StringTemplateHelper.cs
```
**特点**：无 @inject 依赖，直接复制

---

### 第2批：布局组件 (3个)
```
6. ListContentPanelLayout.razor
7. GroupedList.razor
8. GroupedListRarityItem.razor
```
**特点**：无 @inject 依赖，GroupedListRarityItem 依赖 CommonRarity

---

### 第3批：Items组件 (4个)
```
9. ItemIcon.razor        # @inject NetworkDataTable<ItemTable, ItemList>
10. ItemList.razor        # 无注入
11. ItemPanel.razor       # @inject NetworkDataTable<ItemTable, ItemList> + ItemTypeTable
12. ItemTooltip.razor     # @inject ItemTable + SystemJumpTable + UsableItemChestTable + RewardPanel
```

---

### 第4批：Activities/Weapons/Skills (3个)
```
13. RewardPanel.razor          # @inject NetworkDataTable<RewardTable, RewardList>
14. WeaponSkillPanel.razor     # @inject WeaponBasicTable + SkillPatchTable + KnownNetworkTextTable
15. SkillGroupIcon.razor       # @inject NetworkDataTable<CharGrowthTable, CharGrowthList>
```
**特点**：WeaponSkillPanel 的 @using 路径改为 `TianShiTools.Web.WebAssembly.Components.Skills`

---

### 第5批：Operators selectors (4个)
```
16. TalentCategoryLabel.razor     # @inject KnownNetworkTextTable
17. OperatorRaritySelector.razor   # @inject KnownNetworkTextTable
18. OperatorProfessnionSelector.razor # @inject KnownNetworkTextTable + CharProfessionTable
19. OperatorSelectorItem.razor     # @inject NetworkDataTable<CharacterTable, CharacterList>
```

---

### 第6批：Operators persons/talents (3个)
```
20. OperatorPersona.razor          # @inject NetworkDataTable<CharacterTable, CharacterList>
21. TalentImage.razor              # @inject CharGrowthTable + SpaceshipSkillTable + SpaceshipCharSkillTable
22. TalentLabel.razor             # @inject PotentialTalentEffectTable + CharGrowthTable + SpaceshipSkillTable + SpaceshipCharSkillTable
```

---

### 第7批：Operators panels (4个)
```
23. OperatorAttributeSelector.razor  # 已有，仅检查是否需要更新
24. OperatorGridSelector.razor       # @inject CharacterTable + CharProfessionTable
25. OperatorPanelTalents.razor       # @inject KnownNetworkTextTable
26. OperatorPanelSkill.razor        # @inject CharacterTable + CharGrowthTable + SkillPatchTable + KnownNetworkTextTable
                                  # @using 改为 TianShiTools.Web.WebAssembly.Components.Skills
```

---

### 第8批：主组件和页面 (3个)
```
27. OperatorLibraryPanel.razor      # 无注入，组合子组件
28. OperatorPanel.razor             # 11个注入，最复杂
29. OperatorPreview.razor           # 入口页面
```

---

## @inject 变换速查表

| 原始 | 变换后 |
|------|--------|
| `@inject TextTable XXX` | `@inject KnownNetworkTextTable XXX` |
| `@inject CharacterTable XXX` | `@inject NetworkDataTable<CharacterTable, CharacterList> XXX` |
| `@inject CharacterTagTable XXX` | `@inject NetworkDataTable<CharacterTagTable, CharacterTagList> XXX` |
| `@inject CharProfessionTable XXX` | `@inject NetworkDataTable<CharProfessionTable, CharProfessionList> XXX` |
| `@inject AttributeShowConfigTable XXX` | `@inject NetworkDataTable<AttributeShowConfigTable, AttributeShowConfigList> XXX` |
| `@inject CharTypeTable XXX` | `@inject NetworkDataTable<CharTypeTable, CharTypeList> XXX` |
| `@inject BlocDataTable XXX` | `@inject NetworkDataTable<BlocDataTable, BlocDataList> XXX` |
| `@inject CharBattleTagTable XXX` | `@inject NetworkDataTable<CharBattleTagTable, CharBattleTagList> XXX` |
| `@inject CharGrowthTable XXX` | `@inject NetworkDataTable<CharGrowthTable, CharGrowthList> XXX` |
| `@inject CharWpnRecommendTable XXX` | `@inject NetworkDataTable<CharWpnRecommendTable, CharWpnRecommendList> XXX` |
| `@inject SkillPatchTable XXX` | `@inject NetworkDataTable<SkillPatchTable, SkillPatchList> XXX` |
| `@inject ItemTable XXX` | `@inject NetworkDataTable<ItemTable, ItemList> XXX` |
| `@inject ItemTypeTable XXX` | `@inject NetworkDataTable<ItemTypeTable, ItemTypeList> XXX` |
| `@inject WeaponBasicTable XXX` | `@inject NetworkDataTable<WeaponBasicTable, WeaponBasicList> XXX` |
| `@inject RewardTable XXX` | `@inject NetworkDataTable<RewardTable, RewardList> XXX` |
| `@inject SystemJumpTable XXX` | `@inject NetworkDataTable<SystemJumpTable, SystemJumpList> XXX` |
| `@inject UsableItemChestTable XXX` | `@inject NetworkDataTable<UsableItemChestTable, UsableItemChestList> XXX` |
| `@inject SpaceshipSkillTable XXX` | `@inject NetworkDataTable<SpaceshipSkillTable, SpaceshipSkillList> XXX` |
| `@inject SpaceshipCharSkillTable XXX` | `@inject NetworkDataTable<SpaceshipCharSkillTable, SpaceshipCharSkillList> XXX` |
| `@inject PotentialTalentEffectTable XXX` | `@inject NetworkDataTable<PotentialTalentEffectTable, PotentialTalentEffectList> XXX` |

---

## 目录结构最终状态

```
TianShiTools.Web.WebAssembly/Components/
├── _Imports.razor                    # 已存在
├── Pages/
│   └── OperatorPreview.razor         # 新增
├── Common/
│   ├── CommonRarity.razor            # 新增
│   └── FluentTitleBadge.razor        # 新增
├── Shared/
│   ├── SelectorItem.razor            # 新增
│   ├── TipsIcon.razor               # 新增
│   └── StringTemplateHelper.cs      # 新增
├── Layout/
│   ├── ListContentPanelLayout.razor  # 新增
│   ├── GroupedList.razor            # 新增
│   └── GroupedListRarityItem.razor  # 新增
├── Items/
│   ├── ItemIcon.razor               # 新增
│   ├── ItemList.razor              # 新增
│   ├── ItemPanel.razor             # 新增
│   └── ItemTooltip.razor           # 新增
├── Skills/
│   └── SkillGroupIcon.razor         # 新增
├── Activities/
│   └── RewardPanel.razor           # 新增
├── Weapons/
│   └── WeaponSkillPanel.razor      # 新增
├── Operators/
│   ├── OperatorPanel.razor         # 新增
│   ├── OperatorLibraryPanel.razor  # 新增
│   ├── OperatorGridSelector.razor   # 新增
│   ├── OperatorRaritySelector.razor # 新增
│   ├── OperatorProfessnionSelector.razor # 新增
│   ├── OperatorSelectorItem.razor   # 新增
│   ├── OperatorPersona.razor        # 新增
│   ├── TalentCategoryLabel.razor    # 新增
│   ├── TalentImage.razor          # 新增
│   ├── TalentLabel.razor          # 新增
│   ├── OperatorPanelTalents.razor  # 新增
│   ├── OperatorPanelSkill.razor    # 新增
│   └── OperatorAttributeSelector.razor # 已有
├── Texts/
│   ├── I18NText.razor              # 已有
│   ├── RichTextRender.razor        # 已有
│   ├── RichTextTag.razor           # 已有
│   └── RichTextOverlay.razor       # 已有
└── RemoteAssets.cs                   # 已有
```

---

## 风险点

1. **OperatorPanel** - 11个注入依赖，改造工作量最大
2. **TalentLabel/TalentImage** - switch 语句中大量异步调用，逻辑复杂
3. **ItemTooltip** - 循环依赖风险（ItemPanel → ItemTooltip → RewardPanel → ItemList → ItemPanel）
4. **OperatorGridSelector** - `Characters` 属性需要从同步改为异步

---

## 迁移细节

### 1. CommonRarity.razor

```diff
- 无 @inject 依赖，直接复制
+ 直接复制到 Components/Common/CommonRarity.razor
```

**注意**：无任何修改，直接复制源文件即可。

---

### 2. FluentTitleBadge.razor

```diff
- 无 @inject 依赖，直接复制
+ 直接复制到 Components/Common/FluentTitleBadge.razor
```

**注意**：无任何修改，直接复制源文件即可。

---

### 3. SelectorItem.razor

```diff
- 无 @inject 依赖，直接复制
+ 直接复制到 Components/Shared/SelectorItem.razor
```

**注意**：无任何修改，直接复制源文件即可。

---

### 4. TipsIcon.razor

```diff
- 无 @inject 依赖，直接复制
+ 直接复制到 Components/Shared/TipsIcon.razor
```

**注意**：无任何修改，直接复制源文件即可。

---

### 5. StringTemplateHelper.cs

```diff
- 直接复制
+ 复制到 Components/Shared/StringTemplateHelper.cs
+ 命名空间改为 TianShiTools.Web.WebAssembly.Components
```

**源文件命名空间**：`TianShiTools.Web.Components.Endfield`
**目标命名空间**：`TianShiTools.Web.WebAssembly.Components`

---

### 6. ListContentPanelLayout.razor

```diff
- 直接复制
+ 复制到 Components/Layout/ListContentPanelLayout.razor
```

**注意**：无 @inject 依赖，直接复制即可。

---

### 7. GroupedList.razor

```diff
- 直接复制
+ 复制到 Components/Layout/GroupedList.razor
```

**注意**：泛型组件，无 @inject 依赖，直接复制即可。

---

### 8. GroupedListRarityItem.razor

```diff
- 直接复制
+ 复制到 Components/Layout/GroupedListRarityItem.razor
+ 检查 @using 是否需要 CommonRarity 路径
```

**依赖**：`CommonRarity` 组件（已在第1批迁移）

---

### 9. ItemIcon.razor

```diff
// 原始
@inject ItemTable Items
<img alt="@Item.id" src="assets/@(Item.iconId).webp" ...>

// 变换后
@inject NetworkDataTable<ItemTable, ItemList> Items
+ 需要在 OnInitializedAsync 中获取 Item
```

**代码变更**：
```csharp
// 原始
private ItemData Item => Items[ItemId];

// 变换后
private ItemData? _item;
private ItemData Item => _item ??= Items[ItemId]; // 同步访问不行，需改为异步
```

**建议改为**：
```csharp
private ItemData? _item;
protected override async Task OnInitializedAsync()
{
    _item = await Items.GetValueAsync(ItemId);
}
```

---

### 10. ItemList.razor

```diff
- 无注入依赖
+ 直接复制到 Components/Items/ItemList.razor
```

**注意**：使用 `ItemPanel` 子组件（已在第3批迁移）

---

### 11. ItemPanel.razor

```diff
// 原始
@inject ItemTable Items
@inject ItemTypeTable ItemTypes
private ItemData Item => Items[ItemId];

// 变换后
@inject NetworkDataTable<ItemTable, ItemList> Items
@inject NetworkDataTable<ItemTypeTable, ItemTypeList> ItemTypes
```

**代码变更**：
```csharp
// 原始
private ItemData Item => Items[ItemId];

// 变换后 - 需要异步获取
private ItemData? _item;
private ItemData Item => _item!;
protected override async Task OnInitializedAsync()
{
    _item = await Items.GetValueAsync(ItemId);
}
```

---

### 12. ItemTooltip.razor

```diff
// 原始
@inject ItemTable Items
@inject SystemJumpTable JumpTable
@inject UsableItemChestTable ItemChests
<RewardPanel RewardIds="@chest.rewardIdList"/>
<WeaponSkillPanel WeaponId="@Item.id"/>

// 变换后
@inject NetworkDataTable<ItemTable, ItemList> Items
@inject NetworkDataTable<SystemJumpTable, SystemJumpList> JumpTable
@inject NetworkDataTable<UsableItemChestTable, UsableItemChestList> ItemChests
+ @using TianShiTools.Web.WebAssembly.Components.Activities
+ @using TianShiTools.Web.WebAssembly.Components.Weapons
```

**代码变更**：
```csharp
// 原始
private ItemData Item => Items[ItemId];

// 变换后
private ItemData? _item;
private ItemData Item => _item!;
protected override async Task OnInitializedAsync()
{
    _item = await Items.GetValueAsync(ItemId);
}
```

---

### 13. RewardPanel.razor

```diff
// 原始
@inject RewardTable RewardTable
var allRewards = RewardIds.Where(...).Select(rewardId => RewardTable[rewardId!]).ToList();

// 变换后
@inject NetworkDataTable<RewardTable, RewardList> RewardTable
```

**注意**：RewardPanel 使用 `@{ ... }` 代码块获取数据，需要改造为组件生命周期方法

**代码变更**：
```csharp
// 原始
@inject RewardTable RewardTable
@{
    var allRewards = RewardIds.Where(rewardId => rewardId is { Length: > 0 })
        .Select(rewardId => RewardTable[rewardId!]).ToList();
}

// 变换后 - 需要在 @code 中定义属性
@code {
    [Parameter] public required IEnumerable<string?> RewardIds { get; set; }
    [Parameter] public bool HiddenAmount { get; set; } = false;

    private List<ItemStack> _fixedReward = [];
    private List<ItemStack> _probReward = [];

    protected override async Task OnParametersSetAsync()
    {
        var allRewards = RewardIds.Where(rewardId => rewardId is { Length: > 0 });
        var rewardTasks = allRewards.Select(async rewardId => await RewardTable.GetValueAsync(rewardId!));
        var rewardList = await Task.WhenAll(rewardTasks);

        _fixedReward = rewardList.SelectMany(r => r.itemBundles).ToList();
        _probReward = rewardList.SelectMany(r => r.probItemBundles).ToList();
    }
}
```

---

### 14. WeaponSkillPanel.razor

```diff
// 原始
@inject WeaponBasicTable WeaponTable
@inject SkillPatchTable Skills
@inject TextTable Texts
@using TianShiTools.Web.Components.Endfield.Skills

// 变换后
@inject NetworkDataTable<WeaponBasicTable, WeaponBasicList> WeaponTable
@inject NetworkDataTable<SkillPatchTable, SkillPatchList> Skills
@inject KnownNetworkTextTable Texts
@using TianShiTools.Web.WebAssembly.Components.Skills
```

**代码变更**：
```csharp
// 原始
private WeaponBasicData Weapon => WeaponTable[WeaponId];
private IEnumerable<SkillPatchData> WeaponSkills => Weapon.weaponSkillList.Select(...);

// 变换后
private WeaponBasicData? _weapon;
private WeaponBasicData Weapon => _weapon!;
protected override async Task OnInitializedAsync()
{
    _weapon = await WeaponTable.GetValueAsync(WeaponId);
}
```

---

### 15. SkillGroupIcon.razor

```diff
// 原始
@inject CharGrowthTable Growths
private CharacterGrowth Growth => Growths[CharacterId];

// 变换后
@inject NetworkDataTable<CharGrowthTable, CharGrowthList> Growths
```

**代码变更**：
```csharp
// 原始
private CharacterGrowth Growth => Growths[CharacterId];
private CharacterSkillGroup Group => Growth.skillGroupMap[SkillGroupId];

// 变换后
private CharacterGrowth? _growth;
private CharacterGrowth Growth => _growth!;
protected override async Task OnInitializedAsync()
{
    _growth = await Growths.GetValueAsync(CharacterId);
}
```

---

### 16. TalentCategoryLabel.razor

```diff
// 原始
@inject TextTable Texts

// 变换后
@inject KnownNetworkTextTable Texts
```

**注意**：直接替换注入即可，无其他逻辑变更。

---

### 17. OperatorRaritySelector.razor

```diff
// 原始
@inject TextTable Texts

// 变换后
@inject KnownNetworkTextTable Texts
```

**注意**：直接替换注入即可，无其他逻辑变更。

---

### 18. OperatorProfessnionSelector.razor

```diff
// 原始
@inject TextTable Texts
@inject CharProfessionTable ProfTable

// 变换后
@inject KnownNetworkTextTable Texts
@inject NetworkDataTable<CharProfessionTable, CharProfessionList> ProfTable
```

**代码变更**：
```csharp
// 原始
private string GetAvatar(ProfessionType type) => $"assets/{type.Avatar}.webp";

// 变换后 - 保持不变，ProfTable 仅用于 I18NText
```

---

### 19. OperatorSelectorItem.razor

```diff
// 原始
@inject CharacterTable Characters

// 变换后
@inject NetworkDataTable<CharacterTable, CharacterList> Characters
```

**代码变更**：
```csharp
// 原始
private Character Character => Characters[CharacterId];

// 变换后
private Character? _character;
private Character Character => _character!;
protected override async Task OnInitializedAsync()
{
    _character = await Characters.GetValueAsync(CharacterId);
}
```

---

### 20. OperatorPersona.razor

```diff
// 原始
@inject CharacterTable Characters

// 变换后
@inject NetworkDataTable<CharacterTable, CharacterList> Characters
```

**代码变更**：
```csharp
// 原始
private Character Character => Characters[CharacterId];

// 变换后
private Character? _character;
private Character Character => _character!;
protected override async Task OnInitializedAsync()
{
    _character = await Characters.GetValueAsync(CharacterId);
}
```

---

### 21. TalentImage.razor

```diff
// 原始
@inject CharGrowthTable Growths
@inject SpaceshipSkillTable SpaceshipSkills
@inject SpaceshipCharSkillTable SpaceshipCharSkills

// 变换后
@inject NetworkDataTable<CharGrowthTable, CharGrowthList> Growths
@inject NetworkDataTable<SpaceshipSkillTable, SpaceshipSkillList> SpaceshipSkills
@inject NetworkDataTable<SpaceshipCharSkillTable, SpaceshipCharSkillList> SpaceshipCharSkills
```

**代码变更**：复杂的 switch 语句需要改造

```csharp
// 原始
private CharacterTalentNode Context => Growths[CharacterId].talentNodeMap[NodeId];
private CharacterGrowth Growth => Growths[CharacterId];

// 变换后
private CharacterTalentNode? _context;
private CharacterGrowth? _growth;
private CharacterTalentNode Context => _context!;
private CharacterGrowth Growth => _growth!;

protected override async Task OnInitializedAsync()
{
    _growth = await Growths.GetValueAsync(CharacterId);
    _context = _growth.talentNodeMap[NodeId];
}

// switch 中的异步访问需要预加载
switch (Context.nodeType)
{
    case TalentNodeType.FactorySkill:
        var factorySkillNode = Context.factorySkillNodeInfo;
        var charSkillList = SpaceshipCharSkills[CharacterId];  // 原始同步
        // 需要改为
        var charSkillList = await SpaceshipCharSkills.GetValueAsync(CharacterId);
}
```

---

### 22. TalentLabel.razor

```diff
// 原始
@inject PotentialTalentEffectTable EffectTable
@inject CharGrowthTable Growths
@inject SpaceshipSkillTable SpaceshipSkills
@inject SpaceshipCharSkillTable SpaceshipCharSkills

// 变换后
@inject NetworkDataTable<PotentialTalentEffectTable, PotentialTalentEffectList> EffectTable
@inject NetworkDataTable<CharGrowthTable, CharGrowthList> Growths
@inject NetworkDataTable<SpaceshipSkillTable, SpaceshipSkillList> SpaceshipSkills
@inject NetworkDataTable<SpaceshipCharSkillTable, SpaceshipCharSkillList> SpaceshipCharSkills
```

**代码变更**：与 TalentImage 类似，switch 中的数据访问需要改为异步

---

### 23. OperatorAttributeSelector.razor

**状态**：已在 WebAssembly 中存在

**检查**：对比源文件与目标文件，确认以下变换已完成：
- `@inject TextTable Texts` → `@inject KnownNetworkTextTable Texts`
- `@inject AttributeShowConfigTable AttrShowTable` → `@inject NetworkDataTable<AttributeShowConfigTable, AttributeShowConfigList> AttrShowTable`
- `src="assets/@(context.Avatar).webp"` → `src="@(RemoteAssets.GetAttributeIconUrl(context))"`
- `AttrShowTable[type]` → `await AttrShowTable.GetValueAsync(type)` (在 OnInitializedAsync 中)

---

### 24. OperatorGridSelector.razor

```diff
// 原始
@inject CharacterTable CharacterTable
@inject CharProfessionTable ProfTable
public IEnumerable<Character> Characters => CharacterTable.RealCharacters
    .Where(d => ProfessionTypes is null || ProfessionTypes.Contains(d.profession))
    ...

// 变换后
@inject NetworkDataTable<CharacterTable, CharacterList> CharacterTable
@inject NetworkDataTable<CharProfessionTable, CharProfessionList> ProfTable
```

**代码变更**：
```csharp
// 原始
public IEnumerable<Character> Characters => CharacterTable.RealCharacters
    .Where(d => ProfessionTypes is null || ProfessionTypes.Contains(d.profession))
    .Where(d => Rarities.Contains(d.rarity))
    ...

// 变换后 - 需要异步预加载
private IEnumerable<Character> _characters = [];
private IEnumerable<Character> Characters => _characters;

protected override async Task OnInitializedAsync()
{
    var allChars = await CharacterTable.GetAllAsync();
    _characters = allChars
        .Where(d => ProfessionTypes is null || ProfessionTypes.Contains(d.profession))
        .Where(d => Rarities.Contains(d.rarity))
        ...
}
```

---

### 25. OperatorPanelTalents.razor

```diff
// 原始
@rendermode InteractiveServer
@inject TextTable Texts

// 变换后
删除 @rendermode InteractiveServer
@inject KnownNetworkTextTable Texts
```

**注意**：直接替换即可，无其他逻辑变更。

---

### 26. OperatorPanelSkill.razor

```diff
// 原始
@using TianShiTools.Web.Components.Endfield.Skills
@inject CharacterTable Characters
@inject CharGrowthTable Growths
@inject SkillPatchTable Skills
@inject TextTable Texts

// 变换后
@using TianShiTools.Web.WebAssembly.Components.Skills
@inject NetworkDataTable<CharacterTable, CharacterList> Characters
@inject NetworkDataTable<CharGrowthTable, CharGrowthList> Growths
@inject NetworkDataTable<SkillPatchTable, SkillPatchList> Skills
@inject KnownNetworkTextTable Texts
```

**代码变更**：
```csharp
// 原始
private Character Character => Characters[CharacterId];
private CharacterGrowth Growth => Growths[CharacterId];

// 变换后
private Character? _character;
private CharacterGrowth? _growth;
private Character Character => _character!;
private CharacterGrowth Growth => _growth!;

protected override async Task OnInitializedAsync()
{
    _character = await Characters.GetValueAsync(CharacterId);
    _growth = await Growths.GetValueAsync(CharacterId);
}
```

---

### 27. OperatorLibraryPanel.razor

```diff
- 无 @inject 依赖
+ 直接复制到 Components/Operators/OperatorLibraryPanel.razor
+ 检查子组件引用路径
```

**检查**：确保以下子组件引用路径正确：
- `OperatorRaritySelector`
- `OperatorAttributeSelector`
- `OperatorProfessnionSelector`
- `OperatorGridSelector`

---

### 28. OperatorPanel.razor (最复杂)

```diff
// 原始
@rendermode InteractiveServer
@inject CharacterTable Characters
@inject CharacterTagTable CharTags
@inject CharProfessionTable Professions
@inject AttributeShowConfigTable AttributeShowTable
@inject TextTable Texts
@inject CharTypeTable CharTypeTable
@inject BlocDataTable Blocs
@inject CharBattleTagTable BattleTags
@inject CharGrowthTable Growths
@inject CharWpnRecommendTable WpnRecommendations
@inject SkillPatchTable Skills

// 变换后
删除 @rendermode InteractiveServer
@inject NetworkDataTable<CharacterTable, CharacterList> Characters
@inject NetworkDataTable<CharacterTagTable, CharacterTagList> CharTags
@inject NetworkDataTable<CharProfessionTable, CharProfessionList> Professions
@inject NetworkDataTable<AttributeShowConfigTable, AttributeShowConfigList> AttributeShowTable
@inject KnownNetworkTextTable Texts
@inject NetworkDataTable<CharTypeTable, CharTypeList> CharTypeTable
@inject NetworkDataTable<BlocDataTable, BlocDataList> Blocs
@inject NetworkDataTable<CharBattleTagTable, CharBattleTagList> BattleTags
@inject NetworkDataTable<CharGrowthTable, CharGrowthList> Growths
@inject NetworkDataTable<CharWpnRecommendTable, CharWpnRecommendList> WpnRecommendations
@inject NetworkDataTable<SkillPatchTable, SkillPatchList> Skills
```

**代码变更示例**：
```csharp
// 原始
private Character Character => Characters[CharacterId];
private CharacterTag Tags => CharTags[CharacterId];
private CharacterGrowth Growth => Growths[CharacterId];
private CharWpnRecommend WpnRecommend => WpnRecommendations[CharacterId];
private BlocData Bloc => Blocs[Tags.blocId];

// 变换后
private Character? _character;
private CharacterTag? _tags;
private CharacterGrowth? _growth;
private CharWpnRecommend? _wpnRecommend;

private Character Character => _character!;
private CharacterTag Tags => _tags!;
private CharacterGrowth Growth => _growth!;
private CharWpnRecommend WpnRecommend => _wpnRecommend!;

protected override async Task OnInitializedAsync()
{
    _character = await Characters.GetValueAsync(CharacterId);
    _tags = await CharTags.GetValueAsync(CharacterId);
    _growth = await Growths.GetValueAsync(CharacterId);
    _wpnRecommend = await WpnRecommendations.GetValueAsync(CharacterId);
}
```

**其他属性变更**：
```csharp
// AttributeShowTable[Character.mainAttrType] 等访问
// 改为 await AttributeShowTable.GetValueAsync(Character.mainAttrType)
// 需要在 OnInitializedAsync 中预加载或改为异步属性
```

---

### 29. OperatorPreview.razor

```diff
// 原始
@rendermode InteractiveServer
@page "/data/operators"
@inject TextTable Texts

// 变换后
删除 @rendermode InteractiveServer
@page "/data/operators"
@inject KnownNetworkTextTable Texts
```

**注意**：直接替换注入即可，无其他逻辑变更。

---

## 验证检查清单

- [ ] 所有 `@inject` 正确转换为 `NetworkDataTable<,>` 或 `KnownNetworkTextTable`
- [ ] 删除所有 `@rendermode InteractiveServer`
- [ ] 所有 `Table[key]` 改为 `await Table.GetValueAsync(key)`
- [ ] 所有 `Table.RealCharacters` 改为 `await Table.GetAllAsync()`
- [ ] `@using` 路径正确指向 WebAssembly 项目
- [ ] 路由保持 `/data/operators`
- [ ] I18NText, RichTextRender 等已有组件正常工作
- [ ] 项目能编译通过
