using System.Numerics;

namespace TianShiTools.Database.Endfield.Data;

public enum FactoryCraftShowingType
{
    None = 0,
    NormalBuilding = 1,
    Machine = 2,
    ManualFormula = 17,
    BattleBuilding = 19,
}

public record FactoryReceipeItemGroup(ItemStack[] group);

public record MachineCraftData(
    Dictionary<string, int> buffers,
    I18nRef formulaDesc,
    string formulaGroupId,
    string id,
    FactoryReceipeItemGroup[] ingredients,
    string machineId,
    FactoryReceipeItemGroup[] outcomes,
    int progressRound,
    int signal,
    int sortId,
    int totalProgress
);

public class FactoryMachineCraftTable : DataTable<FactoryMachineCraftTable, MachineCraftData> { }

public record ManualCraftData(
    bool defaultUnlock,
    string domainId,
    string id,
    ItemStack[] ingredients,
    string itemId,
    I18nRef name,
    ItemStack[] outcomes,
    int rarity,
    FactoryCraftShowingType showingType,
    int sortId
);

public class FactoryManualCraftTable : DataTable<FactoryManualCraftTable, ManualCraftData> { }

public record HubCraftData(
    string[] belongingGroupIds,
    bool defaultUnlock,
    string id,
    ItemStack[] ingredients,
    ItemStack[] outcomes,
    int rarity,
    FactoryCraftShowingType showingType,
    int sortId,
    int usableLevel
);

public class FactoryHubCraftTable : DataTable<FactoryHubCraftTable, HubCraftData> { }

public record FactoryItemData(
    int buildingBufferStackLimit,
    int[] deliverItemTypeList,
    bool dischargeType,
    string id,
    bool itemState,
    string[] losslessDomainIds,
    string[] showInHubDomainIds,
    bool showInUnloader,
    int subType,
    string[] transferDomainIds,
    int value
);

public class FactoryItemTable : DataTable<FactoryItemTable, FactoryItemData> { }

public readonly record struct PortTrans(
    Vector3 position,
    Vector3 rotation
);

public readonly record struct PortData(
    int index,
    int isOutput,
    bool isPipe,
    PortTrans trans
);

public readonly record struct RangeData(
    int depth,
    int height,
    int width,
    int x,
    int y,
    int z
);

public readonly record struct MachineRenderData(
    string logisticBaseUnit,
    string machineId,
    int machineLevel,
    string machineModeType,
    string machineRenderId,
    string nonLogisticBaseUnit
);

public readonly record struct FactoryBuildingData(
    int bandwidth,
    string bgOnPanel,
    string buildCamState,
    bool canBatchModeTogglePower,
    bool canBatchSelect,
    bool canDelete,
    string defaultRendererTemplate,
    I18nRef delConfirmText,
    I18nRef desc,
    string iconOnPanel,
    string id,
    PortData[] inputPorts,
    int limitType,
    bool liquidEnabled,
    string markInfoId,
    double modelHeight,
    I18nRef name,
    bool needPower,
    bool onlyShowOnMain,
    PortData[] outputPorts,
    int[] placeDomainLimitCnt,
    string[] placeDomains,
    int powerConsume,
    string quickBarType,
    RangeData range,
    string[] recommendDomains,
    Dictionary<string, MachineRenderData> rendererTemplateMap,
    int roadAttachSide,
    int type
);

public class FactoryBuildingTable : DataTable<FactoryBuildingTable, FactoryBuildingData> { }

public record ModeInfo(string groupName, string modeName);

public readonly record struct FactoryMachineCrafterData(
    ModeInfo[] modeMap,
    Dictionary<string, bool> modeUnlockDefaultMap
);

public class FactoryMachineCrafterTable : DataTable<FactoryMachineCrafterTable, FactoryMachineCrafterData> { }

public readonly record struct FactoryBufferBinding(
    int[] bindingPortIndices
);

public readonly record struct FactoryMachineCraftGroupData(
    string[] craftList,
    string formulaGroupIdGroup,
    FactoryBufferBinding[] ingredientBufferBinding,
    int msPerRound,
    FactoryBufferBinding[] outcomeBufferBinding,
    FactoryBufferBinding[] pipeIngredientBufferBinding,
    FactoryBufferBinding[] pipeOutcomeBufferBinding
);

public class FactoryMachineCraftGroupTable : DataTable<FactoryMachineCraftGroupTable, FactoryMachineCraftGroupData> { }

public class FactoryConst : DataTable<FactoryConst, int> { }

public readonly record struct FactoryBlueprintTagTypeData(
    bool allowMultiSelect,
    string id,
    I18nRef name,
    int sortId
);

public class FactoryBlueprintTagTypeTable : DataTable<FactoryBlueprintTagTypeTable, FactoryBlueprintTagTypeData> { }

public readonly record struct FactoryBlueprintTagData(
    string formulaId,
    int id,
    I18nRef name,
    int sortId,
    string type
);

public class FactoryBlueprintTagTable : DataTable<FactoryBlueprintTagTable, FactoryBlueprintTagData> { }

public readonly record struct FactoryFluidReactionData(string id);

public class FactoryFluidReactionTable : DataTable<FactoryFluidReactionTable, FactoryFluidReactionData> { }

public readonly record struct FactoryPowerStationData(
    int msPerRound,
    int powerProvide
);

public class FactoryPowerStationTable : DataTable<FactoryPowerStationTable, FactoryPowerStationData> { }

public readonly record struct FactoryStoragerData(
    int capacity,
    int msTransferCD
);

public class FactoryStoragerTable : DataTable<FactoryStoragerTable, FactoryStoragerData> { }

public readonly record struct FactoryHubData(
    string buildingId,
    int powerGenerate,
    int powerStorageCapacity
);

public class FactoryHubTable : DataTable<FactoryHubTable, FactoryHubData> { }

public readonly record struct FactoryFluidContainerData(
    int capacity,
    string id
);

public class FactoryFluidContainerTable : DataTable<FactoryFluidContainerTable, FactoryFluidContainerData> { }

public readonly record struct FactoryFluidConsumeData(
    string id,
    string[] liquidable,
    int msPerRound
);

public class FactoryFluidConsumeTable : DataTable<FactoryFluidConsumeTable, FactoryFluidConsumeData> { }

public readonly record struct FactorySpecialCraftData(
    I18nRef desc,
    I18nRef name,
    string recipeGroupId,
    int sortId
);

public class FactorySpecialCraftTable : DataTable<FactorySpecialCraftTable, FactorySpecialCraftData> { }

public readonly record struct FactoryBatteryItemData(int batteryEnergy);

public class FactoryBatteryItemTable : DataTable<FactoryBatteryItemTable, FactoryBatteryItemData> { }

public readonly record struct BeltData(
    string buildCamState,
    string iconOnPanel,
    string itemId,
    int msPerRound,
    I18nRef name
);

public readonly record struct FactoryGridBeltData(
    BeltData beltData,
    string id
);

public class FactoryGridBeltTable : DataTable<FactoryGridBeltTable, FactoryGridBeltData> { }

public readonly record struct PipeData(
    string buildCamState,
    string iconOnPanel,
    string itemId,
    int msPerRound,
    I18nRef name,
    int volume
);

public readonly record struct FactoryLiquidPipeData(
    PipeData pipeData,
    string id
);

public class FactoryLiquidPipeTable : DataTable<FactoryLiquidPipeTable, FactoryLiquidPipeData> { }

public readonly record struct FactoryFuelItemData(
    int fuelEnergy,
    string id,
    int powerProvide,
    int progressRound
);

public class FactoryFuelItemTable : DataTable<FactoryFuelItemTable, FactoryFuelItemData> { }

public class FactoryLiquidRouterTable : DataTable<FactoryLiquidRouterTable, FactoryBuildingData> { }

public class FactoryGridRouterTable : DataTable<FactoryGridRouterTable, FactoryBuildingData> { }

public readonly record struct FactoryMachineCraftModeData(
    string iconId,
    I18nRef machineModeTypeDes,
    I18nRef machineModeTypeName,
    int sortId
);

public class FactoryMachineCraftModeTable : DataTable<FactoryMachineCraftModeTable, FactoryMachineCraftModeData> { }

public readonly record struct FactorySmartAlertData(I18nRef id);

public class FactorySmartAlertTable : DataTable<FactorySmartAlertTable, FactorySmartAlertData> { }

public readonly record struct FactoryItem2LogisticIdData(
    string itemId,
    string logisticId,
    int type
);

public class FactoryItem2LogisticIdTable : DataTable<FactoryItem2LogisticIdTable, FactoryItem2LogisticIdData> { }

public class FactoryItemAsMachineCrafterOutcomeTable : DataTable<FactoryItemAsMachineCrafterOutcomeTable, FactoryItemListData> { }

public class FactoryItemAsMachineCrafterIncomeTable : DataTable<FactoryItemAsMachineCrafterIncomeTable, FactoryItemListData> { }

public class FactoryItemAsHubCraftOutcomeTable : DataTable<FactoryItemAsHubCraftOutcomeTable, FactoryItemListData> { }

public class FactoryItemAsManualCraftOutcomeTable : DataTable<FactoryItemAsManualCraftOutcomeTable, FactoryItemListData> { }

public readonly record struct FactoryItemListData(string[] list);

public class FactoryItemAsHubCraftIncomeTable : DataTable<FactoryItemAsHubCraftIncomeTable, FactoryItemListData> { }

public class FactoryResourceItemId2MachineIdTable : DataTable<FactoryResourceItemId2MachineIdTable, FactoryItemListData> { }

public readonly record struct FactoryResourceItemId2TagIdData(
    Dictionary<string, string> craftId2TagId
);

public class FactoryResourceItemId2TagIdTable : DataTable<FactoryResourceItemId2TagIdTable, FactoryResourceItemId2TagIdData> { }

public readonly record struct FactoryBuildingTypeData(
    RangeData rangeExtend,
    int type
);

public class FactoryBuildingTypeTable : DataTable<FactoryBuildingTypeTable, FactoryBuildingTypeData> { }

public readonly record struct FactorySocialBuildingData(
    bool canReport,
    bool isSocialBuilding,
    int nodeType
);

public class FactorySocialBuildingTable : DataTable<FactorySocialBuildingTable, FactorySocialBuildingData> { }

public class FactorySocialBuildingConst : DataTable<FactorySocialBuildingConst, int> { }

public readonly record struct FactoryBuildingItemData(
    string buildingId,
    string itemId
);

public class FactoryBuildingItemTable : DataTable<FactoryBuildingItemTable, FactoryBuildingItemData> { }

public readonly record struct FactoryMachineId2tagIdsData(
    string[] tagIds
);

public class FactoryMachineId2tagIdsTable : DataTable<FactoryMachineId2tagIdsTable, FactoryMachineId2tagIdsData> { }

public readonly record struct FullBottleData(
    string emptyBottleId,
    string id,
    int liquidCapacity,
    string liquidId
);

public class FullBottleTable : DataTable<FullBottleTable, FullBottleData> { }