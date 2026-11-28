using System.Text.Json;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Api.Endfield;

public readonly record struct CharacterBrief(
    JsonElement charId,
    JsonElement name,
    JsonElement rarity,
    JsonElement charTypeId,
    JsonElement profession,
    JsonElement weaponType,
    JsonElement sortOrder,
    JsonElement mainAttrType,
    JsonElement subAttrType);

public readonly record struct WeaponBrief(
    JsonElement weaponId,
    JsonElement rarity,
    JsonElement weaponType);

public readonly record struct ItemBrief(
    JsonElement id,
    JsonElement iconId,
    JsonElement name,
    JsonElement rarity,
    JsonElement showingType,
    JsonElement type,
    JsonElement sortId1,
    JsonElement sortId2);

public static class DataTableBrief
{
    private static CharacterBrief ExtractCharacterBrief(JsonElement character) => new(
        character.GetProperty("charId"u8),
        character.GetProperty("name"u8),
        character.GetProperty("rarity"u8),
        character.GetProperty("charTypeId"u8),
        character.GetProperty("profession"u8),
        character.GetProperty("weaponType"u8),
        character.GetProperty("sortOrder"u8),
        character.GetProperty("mainAttrType"u8),
        character.GetProperty("subAttrType"u8));

    private static WeaponBrief ExtractWeaponBrief(JsonElement weapon) => new(
        weapon.GetProperty("weaponId"u8),
        weapon.GetProperty("rarity"u8),
        weapon.GetProperty("weaponType"u8));

    private static ItemBrief ExtractItemBrief(JsonElement item) => new(
        item.GetProperty("id"u8),
        item.GetProperty("iconId"u8),
        item.GetProperty("name"u8),
        item.GetProperty("rarity"u8),
        item.GetProperty("showingType"u8),
        item.GetProperty("type"u8),
        item.GetProperty("sortId1"u8),
        item.GetProperty("sortId2"u8));

    public static object Extract(string table, object source)
    {
        var element = (JsonElement)source;
        return table switch
        {
            nameof(CharacterTable) => ExtractCharacterBrief(element),
            nameof(WeaponBasicTable) => ExtractWeaponBrief(element),
            nameof(ItemTable) => ExtractItemBrief(element),
            _ => throw new ArgumentException($"No brief fields defined for table {table}"),
        };
    }

    extension(TableManager tables)
    {
        public object TableBriefItems(string table)
        {
            var generic = tables.GetGenericTable(table);
            return ExtractTableBrief(table, generic);
        }

        public async ValueTask<object?> TryGetTableBriefItemsAsync(string table, CancellationToken cancellationToken = default)
        {
            var generic = await tables.TryGetGenericTableAsync(table, cancellationToken);
            return generic is null ? null : ExtractTableBrief(table, generic);
        }
    }

    private static object ExtractTableBrief(string table, GenericTable generic)
    {
        return table switch
        {
            nameof(CharacterTable) => ExtractAll(generic, ExtractCharacterBrief),
            nameof(WeaponBasicTable) => ExtractAll(generic, ExtractWeaponBrief),
            nameof(ItemTable) => ExtractAll(generic, ExtractItemBrief),
            _ => throw new ArgumentException($"No brief fields defined for table {table}"),
        };
    }

    private static List<TBrief> ExtractAll<TBrief>(GenericTable table, Func<JsonElement, TBrief> extractor)
    {
        var list = new List<TBrief>(table.Count);
        foreach (var (_, value) in table)
        {
            list.Add(extractor(value));
        }
        return list;
    }
}