using Microsoft.FluentUI.AspNetCore.Components;

namespace TianShiTools.Web.WebAssembly.Components.Endfield.Icons;

public class WikiIcon() : Icon("wiki_icon", IconVariant.Filled, IconSize.Size20,
    $"<img alt='wiki_icon' src='{RemoteAssets.WikiIcon}' style='width:1.5rem' />")
{
}
