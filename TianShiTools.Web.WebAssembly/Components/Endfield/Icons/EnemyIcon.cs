using Microsoft.FluentUI.AspNetCore.Components;

namespace TianShiTools.Web.WebAssembly.Components.Endfield.Icons;

public class EnemyIcon() : Icon("enemy_icon", IconVariant.Filled, IconSize.Size20,
    $"<img alt='enemy_icon' src='{RemoteAssets.EnemyIcon}' style='width:2rem;margin-left:-5px;margin-top:5px;' />")
{
}
