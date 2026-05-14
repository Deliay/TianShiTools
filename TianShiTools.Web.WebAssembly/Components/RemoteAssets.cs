using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Components;

public static class RemoteAssets
{
    private const string AssetsRoot = "https://endfield-assets.fffdan.com/vfs/Bundle/file/";
    
    public static string GetAttributeIconUrl(AttributeType attributeType)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/attributeicon/icon_attribute_{attributeType.ToString().ToLower()}.png";
    }
    public static string GetProfessionIconUrl(ProfessionType type)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/charprofessionicon/icon_profession_{(int)type}.png";
    }
    public static string GetCharacterRoundIconUrl(in Character character)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/charroundicon/icon_round_{character.RealCharacterId}.png";
    }
    public static string GetCharacterIconUrl(in Character character)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/charicon/icon_{character.RealCharacterId}.png";
    }

    public static string GetItemIcon(string itemId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/itemicon/{itemId}.png";
    }
    

    public static string GetBuildingIcon(string itemId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/itemicon/item_{itemId[5..]}.png";   
    }

    public static string GetBuildingPanelIcon(string itemId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/factory/buildingpanelicon/{itemId}.png";   
    }

    public static string GetItemShowingTypeIcon(string iconId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/inventory/{iconId}.png";
    }

    public static string GetWeaponTypeIcon(WeaponType weaponType)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/weaponexhibit/icon_weapontype_{(int)weaponType:00}.png";
    }

    public static string GetCharacterTypeIcon(in CharacterType charType)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/elementicon/{charType.icon}.png";
    }

    public static string GetCharacterTypeIcon(string talent)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/talenttreeicon/icon_talenttree_{talent}.png";
    }

    public static string GetEliteMarkerIcon(int breakStage)
    {
        return $"{AssetsRoot}assets/beyond/arts/ui/sprites/charinfo/mainnew/icon_elitemarker_{breakStage:00}.png";
    }

    public const string TalentEquipmentIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/charinfo/main/icon_talent_equipment_01.png";
    public const string WeaponIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/inventory/valuable_depot_weapon_icon_shadow.png";
    public const string OperatorIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/watch/watchnew/charinfo_icon.png";
    public const string EventIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/watch/watchnew/checkin_icon.png";
    public const string BattlePassIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/watch/watchnew/battle_pass_icon.png";
    public const string WikiIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/watch/watchnew/wiki_icon.png";
    public const string UpgradePlanIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/interactoptionicon/btn_upgrade_plan_icon.png";
    public const string VfsExplorerIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/puzzletrack/icon_puzzletrack_search.png";
    public const string EnemyIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/map/markicon/icon_map_enemyspawner.png";
    public const string I18nSearchIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/settings/icon_settings_language.png";
    public const string ToolboxIcon = AssetsRoot + "assets/beyond/arts/ui/sprites/factory/main/icon_equipmake_toolbox.png";
    public const string ApiAccessIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/factory/techicon/tech_tundra_2_diffuser_connectable_1.png";
    public const string TableExplorerIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/itemicon/item_grid.png";
    public const string FactoryMenuIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/factory/buildingpanelicon/icon_port_sp_hub_1.png";
    public const string MachineCraftIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/factory/buildingpanelicon/icon_port_cmpt_mc_1.png";
    public const string ManualCraftIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/factory/buildingpanelicon/icon_handcraft_1.png";
    public const string HubCraftIcon = AssetsRoot + "assets/beyond/dynamicassets/gameplay/ui/sprites/factory/buildingpanelicon/icon_port_submit.png";

    public static string GetEnemyIconUrl(string enemyId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/monstericon/{enemyId}.png";
    }

    public static string GetEnemyBigIconUrl(string enemyId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/monstericonbig/{enemyId}.png";
    }

    public static string GetWikiGroupIconUrl(string iconId)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/wiki/groupicon/{iconId}.png";
    }

    public static string GetTalentTreeIcon(string talent)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/talenttreeicon/icon_talenttree_{talent}.png";
    }

    public static string GetSkillIcon(string iconName)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/skillicon/{iconName}.png";
    }
    
    public static string GetSpaceshipIcon(string iconName)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/spaceship/spaceshipskillicon/{iconName}.png";
    }

    public static string GetUISprite(string path)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/{path.ToLower()}.png";
    }

    public static string GetTipsIcon(string icon)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/itemtips/{icon}.png";
    }

    public static string GetBattlePassCardBackgroundUrl(string bussinessCardId)
    {
        return $"{AssetsRoot}assets/beyond/arts/ui/sprites/friend/businesscardbg/{bussinessCardId}.png";
    }
    
    public static string GetBattlePassCardCoverUrl(string bussinessCardId)
    {
        return $"{AssetsRoot}assets/beyond/arts/ui/sprites/watch/playinfo/{bussinessCardId}.png";
    }

    public static string GetActivityIconUrl(string tabImg)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/activity/{tabImg}.png";
    }
}
