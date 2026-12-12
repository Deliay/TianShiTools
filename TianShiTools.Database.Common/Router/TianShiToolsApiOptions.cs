namespace TianShiTools.Database.Common.Router;

public class TianShiToolsApiOptions
{
    public string? Title { get; set; }

    public string Description { get; set; } =
        "本网站为同好爱好者项目，与鹰角网络和 Gryphline 官方无关。所有商标权利均归属其各自所有者。如有侵权，请联系admin@remiliascarlet.com。";

    public IReadOnlyList<string> ServerUrls { get; set; } =
    [
        "https://endfield-assets.fffdan.com/",
        "http://localhost:5298/",
    ];
}
