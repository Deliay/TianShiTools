namespace TianShiTools.Database.Endfield.Data;

public enum GemTermType
{
    PrimAttrTerm = 0,
    SecAttrTerm = 1,
    SkillTerm = 2,
}

public readonly record struct GemData(
    string gemTermId,
    bool isSkillTerm,
    int sortOrder,
    I18nRef tagDesc,
    string tagIcon,
    string tagId,
    I18nRef tagName,
    GemTermType termType
);

public class GemTable : DataTable<GemTable, GemData> {}

public class GemTagIdTable : DataTable<GemTagIdTable, string> {}
