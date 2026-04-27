using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Components;

public static class RemoteAssets
{
    private const string AssetsRoot = "https://endfield-assets.fffdan.com/vfs/Bundle/file/";
    
    public static string GetAttributeIconUrl(AttributeType attributeType)
    {
        return $"{AssetsRoot}assets/beyond/dynamicassets/gameplay/ui/sprites/attributeicon/icon_attribute_{attributeType.ToString().ToLower()}.png";
    }
}