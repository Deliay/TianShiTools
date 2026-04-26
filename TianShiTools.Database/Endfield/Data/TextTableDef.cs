namespace TianShiTools.Database.Endfield.Data;

public static class TextTableDef
{
    public static I18nRef WeaponTypeRef(WeaponType index) => new(0, $"LUA_WEAPON_TYPE_{(int)index}");

    public static I18nRef MailAttach => new(0, "ui_common_mail_mail_attach");
    public static I18nRef WeaponRarity => new(0, "LUA_EQUIP_FILTER_GROUP_TITLE_RARITY");
    public static I18nRef WeaponType => new(0, "LUA_WIKI_FILTER_GROUP_NAME_WEAPON_TYPE");
    public static I18nRef ClassInfo => new(0, "ui_char_info_controller_profession");
    public static I18nRef OperatorAttribute => new(0, "LUA_CHAR_INFO_OVERVIEW_ATTRIBUTE_TITLE");
    public static I18nRef SubAttribute => new(0, "ui_common_filter_attribute_sub_attr");
    public static I18nRef MainAttribute => new(0, "ui_char_info_full_attribute_main_attr");
    public static I18nRef Weapon => new(0, "ui_weapon_exhibit_overview_all_weapon");
    public static I18nRef Operator => new(0, "ui_common_watch_char");
    public static I18nRef OperatorElite => new(0, "ui_char_info_talent_eliterize");
    public static I18nRef OperatorDetail => new(0, "key_hint_char_open_detail");
    public static I18nRef BattlePass => new(0, "ui_common_watch_battle_pass");
    public static I18nRef Activity => new(0, "ui_common_watch_activity");
    public static I18nRef Battle => new(0, "ui_set_gamesetting_battle");
    public static I18nRef OperatorUpgrade => new(0, "ui_char_formation_char_upgrade");
    public static I18nRef Wiki => new(0, "ui_wiki_name");
    public static I18nRef Simulator => new(0, "ui_AdventurePanel_title_blackbox");
    public static I18nRef WeaponAttack => new(0, "LUA_CHAR_INFO_FULL_ATTRIBUTE_ATK_WEAPON");
    public static I18nRef WeaponLevel => new(0, "LUA_DEPOT_SORT_OPTION_WEAPON_LV");
    public static I18nRef WeaponFilter => new(0, "ui_wpn_gem_item_list_filter");
    public static I18nRef LevelDot => new(0, "LUA_WEP_RECOMMEND_LV_FORMAT");
    public static I18nRef WeaponUpgrade => new(0, "ui_wpn_exhibit_upgrade_popup_weapon_upgrade");
    public static I18nRef WeaponRequirements => new(0, "ui_wpn_exhibit_preview_mat_required");
    public static I18nRef WeaponBreakthrough => new(0, "ui_wpn_exhibit_break_popup_weapon_break");
    public static I18nRef WeaponExhibitBreakthrough => new(0, "LUA_WEAPON_EXHIBIT_BREAKTHROUGH");
    public static I18nRef WeaponBreakthroughLevel => new(0, "LUA_WIKI_SKILL_LEVEL_FORMAT");
    public static I18nRef WeaponDocumentBasicInfo => new(0, "ui_weapon_exhibit_document_basic_info");
    public static I18nRef WeaponSkill => new(0, "ui_wpn_skill_node_wpn_skill");
    public static I18nRef Exp => new(0, "LUA_COMMON_ITEM_TOAST_EXP_NAME");
    public static I18nRef TotalPay => new(0, "ui_domainshop_buy_cost");
    public static I18nRef OperatorTalent => new(0, "LUA_CHAR_INFO_TALENT_SKILL_NAME");
    public static I18nRef WeaponRecommend => new(0, "LUA_RECOMMENDED_TIPS_PANEL_TITLE");
    public static I18nRef WeaponStableGroup1 => new(0, "LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_1");
    public static I18nRef WeaponStableGroup2 => new(0, "LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_2");
    public static I18nRef WeaponStableGroup3 => new(0, "LUA_RECOMMENDED_TIPS_PANEL_GROUP_NAME_3");
    public static I18nRef NodeReward => new(0, "ui_AdventureStagePanel_preview");
    public static I18nRef AllRewards => new(0, "ui_BattlePassAdvancedPlanBuyPanel_reward_total");
    public static I18nRef PreviewRewards => new(0, "ui_dungeon_reward_popup_reward_info");
    public static I18nRef DayFormat => new(0, "TIME_FORMAT_DAY");
    public static I18nRef SkillPanel => new(0, "ui_char_info_cultivate");
    public static I18nRef SkillType => new(0, "LUA_DEPOT_FILTER_GROUP_TITLE_SKILL_TYPE");
    public static I18nRef OperatorSkill => new(0, "ui_char_info_skill");
    public static I18nRef OperatorSpaceshipSkill => new(0, "ui_char_info_talent_fac_skill");
    public static I18nRef OperatorTalentSkill => new(0, "ui_char_info_talent_char_talent");
    public static I18nRef OperatorAttributeUpgrade => new(0, "ui_char_upgrade_attribute_stage_up");
    public static I18nRef OperatorEquipStable => new(0, "ui_char_info_talent_equip_suit");
    public static I18nRef GameSettingCommon => new(0, "ui_set_gamesetting_common");
    public static I18nRef UpgradeResources => new(0, "ui_recycling_upgradepanel_reward_upgraded");
    public static I18nRef CurrentLevel => new(0, "ui_recycling_upgradepanel_currenlevel");
    public static I18nRef Level => new(0, "ui_wpn_exhibit_upgrade_popup_level");
    public static I18nRef Add => new(0, "virtual_mouse_hint_add");
}
