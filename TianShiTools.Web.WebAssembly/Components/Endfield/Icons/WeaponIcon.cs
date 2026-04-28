using Microsoft.FluentUI.AspNetCore.Components;

namespace TianShiTools.Web.WebAssembly.Components.Endfield.Icons;

public class WeaponIcon() : Icon("weapon_icon", IconVariant.Filled, IconSize.Size20,
    $"<img alt='weapon_icon' src='{RemoteAssets.WeaponIcon}' style='width:1.5rem' />")
{
}