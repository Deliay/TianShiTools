namespace TianShiTools.Database.Common.Endfield.GameVersion;

public interface IVersionProvider
{
    string CurrentVersion { get; }
    bool IsReady { get; }
}
