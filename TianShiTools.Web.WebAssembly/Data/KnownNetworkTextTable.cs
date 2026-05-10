using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Web.WebAssembly.Worker;

namespace TianShiTools.Web.WebAssembly.Data;

public class KnownNetworkTextTable(NetworkDataTable<TextTable, I18nRef> table, BackgroundLoaderService backgroundLoaderService)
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
    public I18nRef WeaponWiki => _values["ui_wiki_common_wpn"];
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
    public I18nRef Enemy => _values["ui_wiki_common_eny"];
    public I18nRef EnemyAbility => _values["ui_dungeon_enemy_popup_info_list"];
    public I18nRef Tools => _values["ui_fac_overlook_mode_button_storage"];
    public I18nRef PoiseValue => _values["guide_text_training_11_mediaGuide_title_1"];
    public I18nRef Duration => _values["ui_fac_settlement_defence_ending_buff_lasting"];
    public I18nRef Critical => _values["LUA_STATS_NAME_CRITICALDAMAGE"];
    public I18nRef AttackRange => _values["guide_title_place_battle_turret_2"];
    public I18nRef Weight => _values["LUA_STATS_NAME_WEIGHT"];
    public I18nRef Attack => _values["LUA_STATS_NAME_ATK"];
    public I18nRef Attribute => _values["LUA_CHAR_INFO_OVERVIEW_ATTRIBUTE_TITLE"];
    public I18nRef AttributeStats => _values["key_hint_char_pro_and_element"];
    public I18nRef FactoryRecipe => _values["ui_fac_common_formula"];
    public I18nRef Material => _values["ui_wiki_common_mat"];
    public I18nRef ManualCraft => _values["ui_common_inventory_handwork"];
    public I18nRef HubCraft => _values["ui_fac_sp_hub_building_manufacture_title"];
    public I18nRef FactoryBriefingProduce => _values["ui_fac_sp_hub_briefing_produce"];

    public I18nRef ComboSkill => _values["LUA_CHAR_INFO_COMBO_SKILL_NAME"];
    public I18nRef UltimateSkill => _values["LUA_CHAR_INFO_ULTIMATE_SKILL_NAME"];
    public I18nRef NormalSkill => _values["LUA_CHAR_INFO_NORMAL_SKILL_NAME"];
    public I18nRef NormalAttack => _values["LUA_CHAR_INFO_NORMAL_ATTACK_NAME"];

    public I18nRef BpLevelName => _values["ui_battlepass_title_level_name"];
    public I18nRef BpFreeTrack => _values["ui_battlepassmain_track_title_0"];
    public I18nRef BpOriTrack => _values["ui_battlepassmain_track_title_1"];
    public I18nRef BpBuyTrackTitle => _values["LUA_BATTLEPASS_BUY_TRACK_PREVIEW_INFO_SUBTITLE"];
    public I18nRef BpOriTrackTitle => _values["LUA_BATTLEPASS_ORI_TRACK_PREVIEW_TITLE"];
    public I18nRef BpOriTrackBuyTitle => _values["LUA_BATTLEPASS_ORI_TRACK_BUY_TITLE"];

    private readonly Dictionary<string, I18nRef> _values = new();

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        await backgroundLoaderService.WaitTableInitialized(table);
        
        
        foreach (var staticKey in PreLoadTextKeys.StaticKeys)
        {
            _values[staticKey] = await table.GetValueAsync(staticKey, cancellationToken);
        }
        
        foreach (var weaponType in Enum.GetValues<WeaponType>())
        {
            var key = $"LUA_WEAPON_TYPE_{(int)weaponType}";
            _values[key] = await table.GetValueAsync(key, cancellationToken);
        }
    }
}