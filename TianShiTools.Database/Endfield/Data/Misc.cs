using System.Text.Json;

namespace TianShiTools.Database.Endfield.Data;

public struct StrIdNumDic(Dictionary<string, int> dic);

public class StrIdNumTable : DataTable<StrIdNumTable, StrIdNumDic> {}

public enum IconBgType
{
    Physical = 0,
    Fire = 2,
    Pulse = 3,
    Cryst = 4,
    Natural = 6,
}

public readonly record struct SystemJumpTableData(
    int bindSystem,
    I18nRef desc,
    string iconId,
    string id,
    string phaseArgs,
    string phaseId
);

public class SystemJumpTable : DataTable<SystemJumpTable, SystemJumpTableData>;

public readonly record struct RichTextStyle(
    string id,
    string[] postDef,
    string[] preDef);

public class RichTextStyleTable : DataTable<RichTextStyleTable, RichTextStyle>;

public readonly record struct HyperlinkText(
    I18nRef desc,
    string iconPath,
    string id,
    string jumpWikiId,
    I18nRef name,
    string richTextId);

public class HyperlinkTextTable : DataTable<HyperlinkTextTable, HyperlinkText>;

public class TextTable : DataTable<TextTable, I18nRef>
{
    public I18nRef this[WeaponType index] => base[$"LUA_WEAPON_TYPE_{(int)index}"];

    public I18nRef MailAttach => base["ui_common_mail_mail_attach"];
    
    public I18nRef WeaponRarity => base["LUA_EQUIP_FILTER_GROUP_TITLE_RARITY"];

    public I18nRef WeaponType => base["LUA_WIKI_FILTER_GROUP_NAME_WEAPON_TYPE"];
    public I18nRef ClassInfo => base["ui_char_info_controller_profession"];
    public I18nRef OperatorAttribute => base["LUA_CHAR_INFO_OVERVIEW_ATTRIBUTE_TITLE"];
    public I18nRef SubAttribute => base["ui_common_filter_attribute_sub_attr"];
    public I18nRef MainAttribute => base["ui_char_info_full_attribute_main_attr"];

    public I18nRef Weapon => base["ui_weapon_exhibit_overview_all_weapon"];

    public I18nRef Operator => base["ui_common_watch_char"];

    public I18nRef OperatorElite => base["ui_char_info_talent_eliterize"];
    
    public I18nRef OperatorDetail => base["key_hint_char_open_detail"];

    public I18nRef BattlePass => base["ui_common_watch_battle_pass"];
    
    public I18nRef Activity => base["ui_common_watch_activity"];

    public I18nRef Battle => base["ui_set_gamesetting_battle"];
    
    public I18nRef OperatorUpgrade => base["ui_char_formation_char_upgrade"];
    
    public I18nRef Wiki => base["ui_wiki_name"];

    public I18nRef Simulator => base["ui_AdventurePanel_title_blackbox"];

    public I18nRef WeaponAttack => base["LUA_CHAR_INFO_FULL_ATTRIBUTE_ATK_WEAPON"];

    public I18nRef WeaponLevel => base["LUA_DEPOT_SORT_OPTION_WEAPON_LV"];

    public I18nRef WeaponFilter => base["ui_wpn_gem_item_list_filter"];
    
    public I18nRef LevelDot => base["LUA_WEP_RECOMMEND_LV_FORMAT"];

    public I18nRef WeaponUpgrade => base["ui_wpn_exhibit_upgrade_popup_weapon_upgrade"];

    public I18nRef WeaponRequirements => base["ui_wpn_exhibit_preview_mat_required"];

    public I18nRef WeaponBreakthrough => base["ui_wpn_exhibit_break_popup_weapon_break"];

    public I18nRef WeaponExhibitBreakthrough => base["LUA_WEAPON_EXHIBIT_BREAKTHROUGH"];

    public I18nRef WeaponBreakthroughLevel => base["LUA_WIKI_SKILL_LEVEL_FORMAT"];

    public I18nRef WeaponDocumentBasicInfo => base["ui_weapon_exhibit_document_basic_info"];

    public I18nRef WeaponSkill => base["ui_wpn_skill_node_wpn_skill"];
    
    public I18nRef Exp => base["LUA_COMMON_ITEM_TOAST_EXP_NAME"];

    public I18nRef TotalPay => base["ui_domainshop_buy_cost"];
    
    public I18nRef OperatorTalent => base["LUA_CHAR_INFO_TALENT_SKILL_NAME"];

    public I18nRef WeaponRecommend => base["LUA_RECOMMENDED_TIPS_PANEL_TITLE"];
    
    public I18nRef WeaponStableGroup1 => base["LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_1"];
    public I18nRef WeaponStableGroup2 => base["LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_2"];
    public I18nRef WeaponStableGroup3 => base["LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_3"];

    public I18nRef NodeReward => base["ui_AdventureStagePanel_preview"];
    public I18nRef AllRewards => base["ui_BattlePassAdvancedPlanBuyPanel_reward_total"];
    public I18nRef PreviewRewards => base["ui_dungeon_reward_popup_reward_info"];

    public I18nRef DayFormat => base["TIME_FORMAT_DAY"];

    public I18nRef SkillPanel => base["ui_char_info_cultivate"];

    public I18nRef SkillType => base["LUA_DEPOT_FILTER_GROUP_TITLE_SKILL_TYPE"];

    public I18nRef OperatorSkill => base["ui_char_info_skill"];

    public I18nRef OperatorSpaceshipSkill => base["ui_char_info_talent_fac_skill"];

    public I18nRef OperatorTalentSkill => base["ui_char_info_talent_char_talent"];

    public I18nRef OperatorAttributeUpgrade => base["ui_char_upgrade_attribute_stage_up"];

    public I18nRef OperatorEquipStable => base["ui_char_info_talent_equip_suit"];

    public I18nRef GameSettingCommon => base["ui_set_gamesetting_common"];

    public I18nRef UpgradeResources => base["ui_recycling_upgradepanel_reward_upgraded"];

    public I18nRef CurrentLevel => base["ui_recycling_upgradepanel_currenlevel"];

    public I18nRef Level => base["ui_wpn_exhibit_upgrade_popup_level"];

    public I18nRef Add => base["virtual_mouse_hint_add"];
}

public readonly record struct BlocData(
    string blocId,
    I18nRef blocName,
    string engName,
    string icon,
    string tagId); 

public class BlocDataTable : DataTable<BlocDataTable, BlocData>;
