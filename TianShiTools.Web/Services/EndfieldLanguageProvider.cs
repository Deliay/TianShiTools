using TianShiTools.Database.Endfield.Data;
using TianShiTools.Database.Endfield.Gameplay;

namespace TianShiTools.Web.Services;

public class EndfieldLanguageProvider(Gameplay gameplay)
{
    private I18N _i18N = null!;
    
    public async ValueTask SwitchLanguage(KnownLanguages language, CancellationToken cancellationToken = default)
    {
        _i18N = await gameplay.LoadI18nAsync(language, cancellationToken);
    }

    public async ValueTask InitializeAsync(CancellationToken cancellationToken = default)
    {
        _i18N = await gameplay.LoadI18nAsync(KnownLanguages.CN, cancellationToken);
    }

    public string this[I18nRef text] => _i18N[text];
}
