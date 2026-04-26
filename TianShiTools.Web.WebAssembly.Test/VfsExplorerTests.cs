using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;

namespace TianShiTools.Web.WebAssembly.Test;

[Parallelizable(ParallelScope.Self)]
[TestFixture]
public class VfsExplorerTests : PageTest
{
    private string BaseUrl { get; } = "http://localhost:5256";

    [Test]
    public async Task VfsExplorerPageLoads()
    {
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var title = await Page.TitleAsync();
        TestContext.WriteLine($"Page title: {title}");

        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = "vfsexplorer.png" });
    }

    [Test]
    public async Task VfsExplorerHasTreeViewOrLoadingIndicator()
    {
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var hasProgressRing = await Page.Locator("fluent-progress-ring").CountAsync() > 0;
        var hasTreeView = await Page.Locator("fluent-tree-view").CountAsync() > 0;

        TestContext.WriteLine($"Has progress ring: {hasProgressRing}, Has tree view: {hasTreeView}");

        Assert.That(hasProgressRing || hasTreeView, Is.True);
    }

    [Test]
    public async Task CheckNetworkRequests()
    {
        var vfsRequests = new List<string>();

        Page.Request += (_, req) =>
        {
            if (req.Url.Contains("vfs"))
            {
                vfsRequests.Add($"{req.Method} {req.Url}");
            }
        };

        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        TestContext.WriteLine("VFS Network requests:");
        foreach (var req in vfsRequests)
        {
            TestContext.WriteLine(req);
        }

        Assert.That(vfsRequests.Count, Is.GreaterThan(0), "No VFS API requests were made");
    }
}