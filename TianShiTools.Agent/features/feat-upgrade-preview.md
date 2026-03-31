需求：升级资源模拟
----

### 概览
升级资源模拟用来模拟升级干员、武器，计算各个升级项目具体需要花费多少资源，并提供可视化界面展示。 
同时，也能计算游戏中各个活动的收入，在总的花费中扣除收入计算玩家需要在活动之外还投入多少资源。

### 页面 
#### 创建新页面
创建新页面：/simulator/upgrade，放置在TianShiTools.Web/Components/Pages文件夹，命名为UpgradePreview.razor。
#### 布局说明
你需要参考之前的布局和组件自己设计前端布局，前端布局分为2部分，左侧为当前资源计划汇总，右侧为花费材料汇总。可以用12 Grid布局，左8，右4。
#### 弹出窗口
使用 https://www.fluentui-blazor.net/DialogService ，相关setup我已经完成，直接可以使用DialogService
#### 组件
新增的组件放置在TianShiTools.Web/Components/Simlulators/Upgrade文件夹中

### 业务
#### 资源计划汇总
资源计划汇总，是可以包含2个种类的长列表：武器培养计划和角色培养。列表每一项占宽度100%，列表第一项用一个虚假的项目做新增按钮。每个项目都可以编辑和删除。

##### 武器培养计划
武器培养的资源cost分为两个部分，第一是升级武器等级，第二部分是武器突破，可以参考WeaponUpgradePanel.razor中，已经有武器升满所需的物品列表。

其中特别说明：
- item_weapon_expcard_high可以提供10000经验值
- item_weapon_expcard_mid提供1000经验值
- item_weapon_expcard_low提供100经验值

针对武器培养，需要弹出制作一个可以填写的dialog，表单让用户选择武器（WeaponGridSelector.razor）、使用输入框填写需要的突破等级和武器的目标等级（参考CharacterBuild.razor）。点击确认后作为一个卡片出现在列表中。并提供编辑的手段。这个卡片预览武器名字及其图标，还有突破等级

武器在升级时达到20，40，60，80级需要进行突破才能继续升级到高于此等级的等级，相关属性的限制规则代码在GameplayWeapon.cs中，可以参考。

武器突破、升级所需的资源如何获取在WeaponPanel.razor有实现。

##### 干员培养计划
干员培养资源分为4部分，干员的等级，干员技能专精，干员天赋。相关逻辑材料的引用在OperatorPanel.razor有实现。
在弹窗中让用户先选择干员(OperatorGridSelector.razor)，选择后可以：
- 输入干员突破等级和等级
- 显示干员的除了精英化天赋外的所有天赋和干员的技能，让用户勾选
- 显示干员的所有技能组，提供slider让用户选择技能升级的等级

在等级<60级允许用下列物品升级干员
- item_expcard_stage1_high 提供 10000干员经验值
- item_expcard_stage1_mid 提供 1000干员经验值
- item_expcard_stage1_low 提供 200干员经验值

在等级>=60允许用下列物品升级干员
- item_expcard_stage2_low 提供 1000干员经验值
- item_expcard_stage2_high 提供 10000干员经验值

干员则在20，40，60，80级需要升级干员天赋中的精英化技能(TalentNodeType.CharBreak)才能继续升级，精英化后最高等级则为40/60/80/90级。其中CharacterBreakCost.breakStage是天赋对应的突破等级，这部分技能不需要用户手动选择。精英化技能这部分天赋的cost在用户改变了突破等级或者角色之后自动更新。 将干员的等级从小改到大也会影响突破等级随之变高，反之从大改小则不影响。

干员技能专精分为1-12级，相关材料需求也在OperatorPanel.razor有实现，可以参考

#### 材料花费汇总
按照「资源计划汇总」中所选的所有项目需要的材料，列为一个<ItemList>展示在右侧，此处使用<FluentTabs>分为三个Tab：
- 整体资源概览
- 参与活动资源
- 资源概算

##### 整体资源概览
按照「资源计划汇总」选择的所有项目所需求的ItemStack进行计算，展示为一个ItemList

##### 参与活动资源
提供一个 100%宽度的FluentAutoComplete选择参加的活动，并在下方展示所选活动可获得的资源，这部分逻辑参考GenericMultiStageActivity.razor的AllRewards逻辑。

##### 资源概算
使用参与活动的资源减掉整体资源概览，会得到2个部分的结果，参加了活动但仍然不足的ItemStack，培养完但仍然盈余的ItemStack，所以这里分为2部分展示。
做一个<FluentTabs>进行展示，如果某个部分没有内容则不展示Tab，如果有则展示，如果全都没有，则什么都不显示。

