using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api.Endfield;

public static class DataTableBrief
{
    private static object ExtractCharacterBrief(object obj)
    {
        var character = (Character)obj;

        return new
        {
            character.charId,
            character.name,
            character.rarity,
            character.charTypeId,
            character.profession,
            character.weaponType,
            character.sortOrder,
            character.mainAttrType,
            character.subAttrType,
        };
    }
    private static object ExtractWeaponBrief(object obj)
    {
        var character = (WeaponBasicData)obj;

        return new
        {
            character.weaponId,
            character.rarity,
            character.weaponType,
        };
    }
    private static object ExtractItemBrief(object obj)
    {
        var character = (ItemData)obj;

        return new
        {
            character.id,
            character.iconId,
            character.name,
            character.rarity,
            character.showingType,
            character.type,
            character.sortId1,
            character.sortId2,
        };
    }
    
    public static object Extract(string table, object source)
    {
        return table switch
        {
            nameof(CharacterTable) => ExtractCharacterBrief(source),
            nameof(WeaponBasicTable) => ExtractWeaponBrief(source),
            nameof(ItemTable) => ExtractItemBrief(source),
            _ => throw new ArgumentException($"No brief fields defined for table {table}"),
        };
    }

    extension(DataTableList tables)
    {
        public IEnumerable<object> TableBriefItems(string table)
        {
            return tables.GetTableValues(table).Select(item => Extract(table, item));
        }
    }
}