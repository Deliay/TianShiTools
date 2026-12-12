using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace BydTools.VFS.Pck;

/// <summary>
/// Sector type in a PCK (AKPK) archive header.
/// </summary>
public enum PckSectorType
{
    Bank,
    Sound,
    External,
}

/// <summary>
/// Language entry parsed from a PCK header.
/// </summary>
public record PckLanguage(uint Id, string Name);

/// <summary>
/// A file entry parsed from a PCK archive.
/// </summary>
/// <param name="FileId">Wwise file/sound ID (uint32 or uint64 for externals).</param>
/// <param name="Size">File data size in bytes.</param>
/// <param name="Offset">Absolute byte offset within the PCK file.</param>
/// <param name="LanguageId">Associated language ID (0 = SFX / language-independent).</param>
/// <param name="SectorType">Which sector this entry belongs to.</param>
public record PckFileEntry(
    ulong FileId,
    uint Size,
    long Offset,
    uint LanguageId,
    PckSectorType SectorType
);

/// <summary>
/// Complete parsed result of a PCK archive header.
/// </summary>
public class PckContent(Dictionary<uint, PckLanguage> languages, Dictionary<ulong, PckFileEntry> entries, bool encrypted)
{
    [JsonConstructor]
    public PckContent(IEnumerable<PckLanguage>? languages, IEnumerable<PckFileEntry>? entries, bool encrypted)
        : this(BuildLanguageDictionary(languages), BuildEntryDictionary(entries), encrypted)
    {
    }

    private static Dictionary<uint, PckLanguage> BuildLanguageDictionary(IEnumerable<PckLanguage>? languages)
    {
        var dict = new Dictionary<uint, PckLanguage>();
        if (languages is null) return dict;
        foreach (var lang in languages)
            dict[lang.Id] = lang;
        return dict;
    }

    private static Dictionary<ulong, PckFileEntry> BuildEntryDictionary(IEnumerable<PckFileEntry>? entries)
    {
        var dict = new Dictionary<ulong, PckFileEntry>();
        if (entries is null) return dict;
        foreach (var entry in entries)
            dict[entry.FileId] = entry;
        return dict;
    }

    public bool Encrypted => encrypted;
    public bool TryGetLanguage(uint id, [NotNullWhen(true)]out PckLanguage? language) => languages.TryGetValue(id, out language);
    public bool TryGetEntry(ulong id, [NotNullWhen(true)]out PckFileEntry? entry) => entries.TryGetValue(id, out entry);
    
    public bool HasEntry(ulong id) => entries.ContainsKey(id);
    public bool HasLanguage(uint id) => languages.ContainsKey(id);

    public PckFileEntry this[ulong index] => entries[index];
    
    public IEnumerable<PckFileEntry> Entries => entries.Values;
    public IEnumerable<PckLanguage> Languages => languages.Values;
}
