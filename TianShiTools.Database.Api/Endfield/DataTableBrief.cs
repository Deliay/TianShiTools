using System.Text.Json;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api.Endfield;

public static class DataTableBrief
{
    private static object ExtractCharacterBrief(object obj)
    {
        var character = (JsonElement)obj;

        return new
        {
            charId = character.GetProperty("charId"),
            name = character.GetProperty("name"),
            rarity = character.GetProperty("rarity"),
            charTypeId = character.GetProperty("charTypeId"),
            profession = character.GetProperty("profession"),
            weaponType = character.GetProperty("weaponType"),
            sortOrder = character.GetProperty("sortOrder"),
            mainAttrType = character.GetProperty("mainAttrType"),
            subAttrType = character.GetProperty("subAttrType"),
        };
    }
    private static object ExtractWeaponBrief(object obj)
    {
        var character = (JsonElement)obj;

        return new
        {
            weaponId = character.GetProperty("weaponId"),
            rarity = character.GetProperty("rarity"),
            weaponType = character.GetProperty("weaponType"),
        };
    }
    private static object ExtractItemBrief(object obj)
    {
        var character = (JsonElement)obj;

        return new
        {
            id = character.GetProperty("id"),
            iconId = character.GetProperty("iconId"),
            name = character.GetProperty("name"),
            rarity = character.GetProperty("rarity"),
            showingType = character.GetProperty("showingType"),
            type = character.GetProperty("type"),
            sortId1 = character.GetProperty("sortId1"),
            sortId2 = character.GetProperty("sortId2"),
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

    extension(TableManager tables)
    {
        public IEnumerable<object> TableBriefItems(string table)
        {
            return tables.GetTableValues(table).Select(item => Extract(table, item));
        }
    }
}