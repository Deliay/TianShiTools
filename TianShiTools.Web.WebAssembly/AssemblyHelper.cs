using System.Reflection;

namespace TianShiTools.Web.WebAssembly;

public static class AssemblyHelper
{
    public static string GetAssemblyVersion()
    {
        return Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? "Unknown";
    }
}