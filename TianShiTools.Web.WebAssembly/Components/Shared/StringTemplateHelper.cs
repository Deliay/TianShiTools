using System.Numerics;
using System.Text.RegularExpressions;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Components;

public static partial class StringTemplateHelper
{
    
    [GeneratedRegex(@"\{(.*?)(:.*?)?\}")]
    private static partial Regex GetFormatPatternRegex();
    
    private static readonly Regex FormatPatternRegex = GetFormatPatternRegex();
    
    public static string FormatBlackboard(string format, IEnumerable<AttributeBlackboard> levelBlackboards)
    {
        var allPattern = FormatPatternRegex.Matches(format);
        var allBlackboards = levelBlackboards
            .ToDictionary(k => k.key, v => v.value);

        List<object> blackboardPatterns = [];
        var compositeString = "";
        var lastIndex = 0;
        foreach (var (index, pattern) in allPattern.Index())
        {
            var patternKey = pattern.Groups[1].Value;
            var formatGroup = pattern.Groups[2];
            var formatStr = formatGroup.Success ? formatGroup.Value : string.Empty;
            
            compositeString += format[lastIndex..pattern.Index];
            compositeString += $"{{{index}{formatStr}}}";
            lastIndex = pattern.Index + pattern.Length;
            
            var patternValue = EnjoyExpression.Eval(patternKey, allBlackboards);

            blackboardPatterns.Add(patternValue);
        }
        compositeString += format[lastIndex..];
        
        return string.Format(compositeString, blackboardPatterns.ToArray());
    }

    public static string FormatString(string format, params object[] args)
    {
        return string.Format(format.Replace("%s", "{0}"), args);
    }

    public static string FormatNumber<T>(string format, params T[] args) where T : struct, INumber<T>
    {
        return string.Format(format.Replace("%d", "{0}"), args.Cast<object>().ToArray());
    }

    public static Func<string, string> StringFormatter(params object[] args)
        => str => FormatString(str, args);
    
    public static Func<string, string> NumberFormatter<T>(params T[] args) where T : struct, INumber<T>
        => str => FormatNumber(str, args);
    
    public static Func<string, string> BlackboardFormatter(IEnumerable<AttributeBlackboard> blackboards)
        => str => FormatBlackboard(str, blackboards);

    public static string FormatAttributeShow(AttributeShowConfig config, double value)
    {
        var formattedValue = FormatBlackboard(config.valueFormat, [
            new AttributeBlackboard("value", value, $"{value}")
        ]);
        return !config.showPercent || formattedValue.EndsWith("%") ? formattedValue : $"{formattedValue}%";
    }
}
