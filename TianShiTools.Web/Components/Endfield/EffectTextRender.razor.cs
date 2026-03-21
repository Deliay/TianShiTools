using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace TianShiTools.Web.Components.Endfield;

public partial class EffectTextRender : ComponentBase
{
    [GeneratedRegex("<(@|#)(.*?)>(.*?)</>")]
    private static partial Regex GetMatchRegex();

    private static readonly Regex MatchTagRegex = GetMatchRegex();

    [GeneratedRegex(".*<color=(.*?)>.*")]
    private static partial Regex GetColorPrefixRegex();
    
    private static readonly Regex MatchColorRegex = GetColorPrefixRegex();
}