namespace TianShiTools.Database.Endfield.Data;

public readonly record struct WikiGroupData(
    string groupId,
    I18nRef groupName,
    string iconId);

public readonly record struct WikiGroupList(
    WikiGroupData[] list);

public class WikiGroupTable : DataTable<WikiGroupTable, WikiGroupList> {}

public readonly record struct WikiEntryData(
    I18nRef desc,
    string groupId,
    string id,
    int order,
    string prtsId,
    string refItemId,
    string refMonsterTemplateId);

public class WikiEntryDataTable : DataTable<WikiEntryDataTable, WikiEntryData> {}
