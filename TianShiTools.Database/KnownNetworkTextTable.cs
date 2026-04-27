using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database;

public class KnownNetworkTextTable(NetworkDataTable<TextTable, I18nRef> table)
{
    public I18nRef GetWeaponTypeI18N(WeaponType index) => _values[$"LUA_WEAPON_TYPE_{(int)index}"];
    public I18nRef MailAttach => _values["ui_common_mail_mail_attach"];
    public I18nRef WeaponRarity => _values["LUA_EQUIP_FILTER_GROUP_TITLE_RARITY"];
    public I18nRef WeaponType => _values["LUA_WIKI_FILTER_GROUP_NAME_WEAPON_TYPE"];
    public I18nRef ClassInfo => _values["ui_char_info_controller_profession"];
    public I18nRef OperatorAttribute => _values["LUA_CHAR_INFO_OVERVIEW_ATTRIBUTE_TITLE"];
    public I18nRef SubAttribute => _values["ui_common_filter_attribute_sub_attr"];
    public I18nRef MainAttribute => _values["ui_char_info_full_attribute_main_attr"];
    public I18nRef Weapon => _values["ui_weapon_exhibit_overview_all_weapon"];
    public I18nRef Operator => _values["ui_common_watch_char"];
    public I18nRef OperatorElite => _values["ui_char_info_talent_eliterize"];
    public I18nRef OperatorDetail => _values["key_hint_char_open_detail"];
    public I18nRef BattlePass => _values["ui_common_watch_battle_pass"];
    public I18nRef Activity => _values["ui_common_watch_activity"];
    public I18nRef Battle => _values["ui_set_gamesetting_battle"];
    public I18nRef OperatorUpgrade => _values["ui_char_formation_char_upgrade"];
    public I18nRef Wiki => _values["ui_wiki_name"];
    public I18nRef Simulator => _values["ui_AdventurePanel_title_blackbox"];
    public I18nRef WeaponAttack => _values["LUA_CHAR_INFO_FULL_ATTRIBUTE_ATK_WEAPON"];
    public I18nRef WeaponLevel => _values["LUA_DEPOT_SORT_OPTION_WEAPON_LV"];
    public I18nRef WeaponFilter => _values["ui_wpn_gem_item_list_filter"];
    public I18nRef LevelDot => _values["LUA_WEP_RECOMMEND_LV_FORMAT"];
    public I18nRef WeaponUpgrade => _values["ui_wpn_exhibit_upgrade_popup_weapon_upgrade"];
    public I18nRef WeaponRequirements => _values["ui_wpn_exhibit_preview_mat_required"];
    public I18nRef WeaponBreakthrough => _values["ui_wpn_exhibit_break_popup_weapon_break"];
    public I18nRef WeaponExhibitBreakthrough => _values["LUA_WEAPON_EXHIBIT_BREAKTHROUGH"];
    public I18nRef WeaponBreakthroughLevel => _values["LUA_WIKI_SKILL_LEVEL_FORMAT"];
    public I18nRef WeaponDocumentBasicInfo => _values["ui_weapon_exhibit_document_basic_info"];
    public I18nRef WeaponSkill => _values["ui_wpn_skill_node_wpn_skill"];
    public I18nRef Exp => _values["LUA_COMMON_ITEM_TOAST_EXP_NAME"];
    public I18nRef TotalPay => _values["ui_domainshop_buy_cost"];
    public I18nRef OperatorTalent => _values["LUA_CHAR_INFO_TALENT_SKILL_NAME"];
    public I18nRef WeaponRecommend => _values["LUA_RECOMMENDED_TIPS_PANEL_TITLE"];
    public I18nRef WeaponStableGroup1 => _values["LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_1"];
    public I18nRef WeaponStableGroup2 => _values["LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_2"];
    public I18nRef WeaponStableGroup3 => _values["LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_3"];
    public I18nRef NodeReward => _values["ui_AdventureStagePanel_preview"];
    public I18nRef AllRewards => _values["ui_BattlePassAdvancedPlanBuyPanel_reward_total"];
    public I18nRef PreviewRewards => _values["ui_dungeon_reward_popup_reward_info"];
    public I18nRef DayFormat => _values["TIME_FORMAT_DAY"];
    public I18nRef SkillPanel => _values["ui_char_info_cultivate"];
    public I18nRef SkillType => _values["LUA_DEPOT_FILTER_GROUP_TITLE_SKILL_TYPE"];
    public I18nRef OperatorSkill => _values["ui_char_info_skill"];
    public I18nRef OperatorSpaceshipSkill => _values["ui_char_info_talent_fac_skill"];
    public I18nRef OperatorTalentSkill => _values["ui_char_info_talent_char_talent"];
    public I18nRef OperatorAttributeUpgrade => _values["ui_char_upgrade_attribute_stage_up"];
    public I18nRef OperatorEquipStable => _values["ui_char_info_talent_equip_suit"];
    public I18nRef GameSettingCommon => _values["ui_set_gamesetting_common"];
    public I18nRef UpgradeResources => _values["ui_recycling_upgradepanel_reward_upgraded"];
    public I18nRef CurrentLevel => _values["ui_recycling_upgradepanel_currenlevel"];
    public I18nRef Level => _values["ui_wpn_exhibit_upgrade_popup_level"];
    public I18nRef Add => _values["virtual_mouse_hint_add"];

    private static readonly IEnumerable<string> _keys =
    [
        "LUA_WEAPON_TYPE_1",
        "LUA_WEAPON_TYPE_2",
        "LUA_WEAPON_TYPE_3",
        "LUA_WEAPON_TYPE_5",
        "LUA_WEAPON_TYPE_6",
        "ui_common_mail_mail_attach",
        "LUA_EQUIP_FILTER_GROUP_TITLE_RARITY",
        "LUA_WIKI_FILTER_GROUP_NAME_WEAPON_TYPE",
        "ui_char_info_controller_profession",
        "LUA_CHAR_INFO_OVERVIEW_ATTRIBUTE_TITLE",
        "ui_common_filter_attribute_sub_attr",
        "ui_char_info_full_attribute_main_attr",
        "ui_weapon_exhibit_overview_all_weapon",
        "ui_common_watch_char",
        "ui_char_info_talent_eliterize",
        "key_hint_char_open_detail",
        "ui_common_watch_battle_pass",
        "ui_common_watch_activity",
        "ui_set_gamesetting_battle",
        "ui_char_formation_char_upgrade",
        "ui_wiki_name",
        "ui_AdventurePanel_title_blackbox",
        "LUA_CHAR_INFO_FULL_ATTRIBUTE_ATK_WEAPON",
        "LUA_DEPOT_SORT_OPTION_WEAPON_LV",
        "ui_wpn_gem_item_list_filter",
        "LUA_WEP_RECOMMEND_LV_FORMAT",
        "ui_wpn_exhibit_upgrade_popup_weapon_upgrade",
        "ui_wpn_exhibit_preview_mat_required",
        "ui_wpn_exhibit_break_popup_weapon_break",
        "LUA_WEAPON_EXHIBIT_BREAKTHROUGH",
        "LUA_WIKI_SKILL_LEVEL_FORMAT",
        "ui_weapon_exhibit_document_basic_info",
        "ui_wpn_skill_node_wpn_skill",
        "LUA_COMMON_ITEM_TOAST_EXP_NAME",
        "ui_domainshop_buy_cost",
        "LUA_CHAR_INFO_TALENT_SKILL_NAME",
        "LUA_RECOMMENDED_TIPS_PANEL_TITLE",
        "LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_1",
        "LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_2",
        "LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_3",
        "ui_AdventureStagePanel_preview",
        "ui_BattlePassAdvancedPlanBuyPanel_reward_total",
        "ui_dungeon_reward_popup_reward_info",
        "TIME_FORMAT_DAY",
        "ui_char_info_cultivate",
        "LUA_DEPOT_FILTER_GROUP_TITLE_SKILL_TYPE",
        "ui_char_info_skill",
        "ui_char_info_talent_fac_skill",
        "ui_char_info_talent_char_talent",
        "ui_char_upgrade_attribute_stage_up",
        "ui_char_info_talent_equip_suit",
        "ui_set_gamesetting_common",
        "ui_recycling_upgradepanel_reward_upgraded",
        "ui_recycling_upgradepanel_currenlevel",
        "ui_wpn_exhibit_upgrade_popup_level",
        "virtual_mouse_hint_add",
    ];

    private readonly Dictionary<string, I18nRef> _values = [];

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        foreach (var key in _keys)
        {
            try
            {
                _values[key] = await table.GetValueAsync(key, cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to load key '{key}': {ex.Message}");
            }
        }
    }
}