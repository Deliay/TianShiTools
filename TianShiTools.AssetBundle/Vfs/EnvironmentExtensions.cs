namespace TianShiTools.AssetBundle.Vfs;

public static class EnvironmentExtensions
{
    extension(Environment)
    {
        public static string EndfieldDirectory => Environment.GetEnvironmentVariable("ENDFIELD_DATA_PATH") ??
                                                    throw new ArgumentException("ENDFIELD_DATA_PATH is not set");
    }
}