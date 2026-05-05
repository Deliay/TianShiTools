using System.Collections.Immutable;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace TianShiTools.Web.WebAssembly.Components.Texts;

public delegate void RenderHelper(Match match, RenderTreeBuilder builder, Func<int> op,
    ImmutableSortedDictionary<string, string?> args);

public partial class RichTextRender : ComponentBase
{
    [GeneratedRegex("<color=(.*?)>")]
    private static partial Regex GetColorPrefixRegex();
    
    private static readonly Regex MatchColorRegex = GetColorPrefixRegex();
    
    [GeneratedRegex("<mark=(.*?)>")]
    private static partial Regex GetMarkRegex();
    
    private static readonly Regex MatchMarkRegex = GetMarkRegex();
    
    [GeneratedRegex("<image=\"(.*?)\"\\s?(scale=([0-9.]+))?>")]
    private static partial Regex GetImageRegex();
    
    private static readonly Regex MatchImageRegex = GetImageRegex();
    
    [GeneratedRegex(@"(<(@|#)?(.*?)>)|(<\/.*?>)|(\n)")]
    private static partial Regex GetMatchTagRegex();

    private static readonly Regex MatchTagRegex = GetMatchTagRegex();
    
}