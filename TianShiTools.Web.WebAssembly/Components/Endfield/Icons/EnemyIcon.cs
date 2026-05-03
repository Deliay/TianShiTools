using Microsoft.FluentUI.AspNetCore.Components;

namespace TianShiTools.Web.WebAssembly.Components.Endfield.Icons;

public class EnemyIcon() : Icon("enemy_icon", IconVariant.Filled, IconSize.Size20,
    $"<img alt='enemy_icon' src='{RemoteAssets.EnemyIcon}' style='width:1.5rem;scale:1.25;' />")
{
}
