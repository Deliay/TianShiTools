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
}
