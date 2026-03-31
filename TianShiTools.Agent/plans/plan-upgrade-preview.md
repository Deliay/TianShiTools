# 升级资源模拟实施计划

## 1. 页面创建与布局
- 在 `TianShiTools.Web/Components/Pages` 文件夹创建 `UpgradePreview.razor` 页面
- 路由设置为 `/simulator/upgrade`
- 使用12 Grid布局，左侧8列（资源计划汇总），右侧4列（材料花费汇总）
- 引入 Fluent UI Blazor 组件库

## 2. 弹窗实现
- 使用 `DialogService` 实现弹窗功能
- 确保项目已正确引用 Fluent UI Blazor 的 DialogService

## 3. 资源计划汇总（左侧）
### 3.1 通用组件
- 在 `TianShiTools.Web/Components/Simulators/Upgrade` 文件夹中创建组件：
  - `ResourcePlanList.razor`：资源计划列表容器，支持两种类型（武器培养计划和角色培养计划）
  - 实现新增按钮（作为列表第一项的虚拟项目）
  - 为每个项目提供编辑和删除功能

### 3.2 武器培养计划
- 在 `TianShiTools.Web/Components/Simulators/Upgrade` 文件夹中创建：
  - `WeaponPlanDialog.razor`：武器培养计划对话框
  - `WeaponPlanCard.razor`：武器计划卡片组件
- 对话框包含：
  - 武器选择器（使用 `WeaponGridSelector.razor`）
  - 突破等级输入框
  - 目标等级输入框
- 实现武器卡片展示（显示武器名称、图标、突破等级）
- 集成武器升级资源计算逻辑（参考 `WeaponUpgradePanel.razor`）
- 验证武器突破规则（20/40/60/80级需突破，参考 `GameplayWeapon.cs`）

### 3.3 干员培养计划
- 在 `TianShiTools.Web/Components/Simulators/Upgrade` 文件夹中创建：
  - `OperatorPlanDialog.razor`：干员培养计划对话框
  - `OperatorPlanCard.razor`：干员计划卡片组件
- 对话框包含：
  - 干员选择器（使用 `OperatorGridSelector.razor`）
  - 突破等级和等级输入
  - 天赋选择（排除精英化天赋）
  - 技能升级滑块（1-12级）
- 实现干员卡片展示
- 集成干员升级资源计算逻辑（参考 `OperatorPanel.razor`）
- 实现经验值卡牌使用规则：
  - 等级<60：`item_expcard_stage1_high` (10000), `item_expcard_stage1_mid` (1000), `item_expcard_stage1_low` (200)
  - 等级≥60：`item_expcard_stage2_high` (10000), `item_expcard_stage2_low` (1000)
- 实现干员突破逻辑：
  - 20/40/60/80级需突破精英化技能
  - 突破后最高等级：40/60/80/90级
  - 等级提升自动调整突破等级，等级降低不影响突破等级

## 4. 材料花费汇总（右侧）
- 使用 `FluentTabs` 组件实现三个标签页

### 4.1 整体资源概览
- 汇总所有资源计划项目所需的 ItemStack
- 使用 `ItemList` 组件展示

### 4.2 参与活动资源
- 使用 `FluentAutoComplete` 让用户选择参加的活动
- 集成活动奖励计算逻辑（参考 `GenericMultiStageActivity.razor` 的 `AllRewards` 逻辑）
- 展示所选活动可获得的资源

### 4.3 资源概算
- 计算参与活动资源与整体资源的差值
- 分两部分展示：
  - 不足的 ItemStack（需额外获取）
  - 盈余的 ItemStack（培养完成后剩余）
- 使用 `FluentTabs` 动态展示（仅当有内容时显示对应标签页）

## 5. 数据流与状态管理
- 设计资源计划数据结构（武器计划、干员计划）
- 实现资源计算服务（武器升级、干员升级、活动奖励）
- 管理页面状态（计划列表、选中的活动、计算结果）

## 6. 集成与测试
- 集成现有组件（WeaponGridSelector、OperatorGridSelector）
- 验证资源计算准确性
- 测试页面交互流程
- 确保响应式布局在不同屏幕尺寸下正常显示