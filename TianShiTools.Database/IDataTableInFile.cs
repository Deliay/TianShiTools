namespace TianShiTools.Database;

public interface IDataTableInFile {}

public interface IDataTableInFile<TSelf> : IDataTableInFile where TSelf : IDataTableInFile<TSelf>
{
    public static abstract ValueTask<TSelf> LoadFromTableCfgFolder(string dir,
        CancellationToken cancellationToken = default);
}
