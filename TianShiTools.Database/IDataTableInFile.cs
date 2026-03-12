using System.Text.Json;

namespace TianShiTools.Database;

public interface IDataTableInFile<TSelf> where TSelf : IDataTableInFile<TSelf>
{
    public static abstract ValueTask<TSelf> LoadFromTableCfgFolder(string dir,
        CancellationToken cancellationToken = default);
}
