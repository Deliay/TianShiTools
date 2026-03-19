using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.Services;

public class EndfieldLanguageProvider(IEnumerable<I18N> languages)
{
    private readonly I18N _i18N = languages.First();
    
    public string this[I18nRef text] => text.IsEmpty ? "" : _i18N[text];
}
