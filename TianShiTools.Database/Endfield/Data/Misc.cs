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
}
