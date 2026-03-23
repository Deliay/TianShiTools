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

    public I18nRef WeaponRarity => base["LUA_EQUIP_FILTER_GROUP_TITLE_RARITY"];

    public I18nRef WeaponType => base["LUA_WIKI_FILTER_GROUP_NAME_WEAPON_TYPE"];

    public I18nRef Weapon => base["ui_weapon_exhibit_overview_all_weapon"];

    public I18nRef Operator => base["ui_common_watch_char"];

    public I18nRef OperatorDetail => base["key_hint_char_open_detail"];

    public I18nRef BattlePass => base["ui_common_watch_battle_pass"];
    
    public I18nRef Activity => base["ui_common_watch_activity"];

    public I18nRef Battle => base["ui_set_gamesetting_battle"];
    
    public I18nRef OperatorUpgrade => base["ui_char_formation_char_upgrade"];
    
    public I18nRef Wiki => base["ui_wiki_name"];

    public I18nRef Simulator => base["ui_AdventurePanel_title_blackbox"];
}
