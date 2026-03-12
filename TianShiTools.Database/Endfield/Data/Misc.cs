namespace TianShiTools.Database.Endfield.Data;

public struct StrIdNumDic(Dictionary<string, int> dic);

public class StrIdNumTable : DataTable<StrIdNumTable, StrIdNumDic> {}

public enum IconBgType
{
    Physical = 0,
    Fire = 2,
    Pulse = 3,
    Cryst = 4,
    Natural = 6,
}
