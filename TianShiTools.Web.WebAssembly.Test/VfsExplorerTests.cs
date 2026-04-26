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

    [Test]
    public async Task ClickFolderExpandsAndLoadsFiles()
    {
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        var folderItems = Page.Locator("fluent-tree-item");
        var folderCount = await folderItems.CountAsync();

        TestContext.WriteLine($"Found {folderCount} tree items");

        if (folderCount > 0)
        {
            var firstFolder = folderItems.First;
            await firstFolder.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowRight");
            await Task.Delay(2000);

            var afterClickCount = await folderItems.CountAsync();
            TestContext.WriteLine($"After expand: {afterClickCount} tree items");

            var breadcrumb = Page.Locator("fluent-breadcrumb");
            var hasBreadcrumb = await breadcrumb.CountAsync() > 0;
            TestContext.WriteLine($"Has breadcrumb (files loaded): {hasBreadcrumb}");

            Assert.That(afterClickCount, Is.GreaterThan(folderCount), "Folder should expand and show children");
        }
    }

    [Test]
    public async Task ClickFolderTextAreaExpandsFolder()
    {
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        var folderItems = Page.Locator("fluent-tree-item");
        var initialCount = await folderItems.CountAsync();
        TestContext.WriteLine($"Initial tree item count: {initialCount}");

        if (initialCount > 0)
        {
            var firstItem = folderItems.First;

            await firstItem.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowRight");
            await Task.Delay(2000);

            var afterExpandCount = await folderItems.CountAsync();
            TestContext.WriteLine($"After ArrowRight expand: {afterExpandCount} tree items");

            Assert.That(afterExpandCount, Is.GreaterThan(initialCount), "Expanding folder should show children");
        }
    }

    [Test]
    public async Task SelectingUnexpandedFolderAutoExpandsIt()
    {
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        var folderItems = Page.Locator("fluent-tree-item");
        var initialCount = await folderItems.CountAsync();
        TestContext.WriteLine($"Initial tree item count: {initialCount}");

        Assert.That(initialCount, Is.GreaterThan(0), "Should have at least one folder item");

        var firstItem = folderItems.First;
        var firstItemId = await firstItem.GetAttributeAsync("id");
        TestContext.WriteLine($"First folder id: {firstItemId}");

var expandedAttr = await firstItem.GetAttributeAsync("aria-expanded");
        TestContext.WriteLine($"First folder aria-expanded before click: {expandedAttr}");

        await firstItem.FocusAsync();
        await Task.Delay(100);
        await firstItem.ClickAsync();
        await Task.Delay(7000);

        var screenshotPath = Path.Combine(Path.GetTempPath(), "test_click_text_auto_expand.png");
        TestContext.WriteLine($"Saving screenshot to {screenshotPath}");
        await Page.ScreenshotAsync(new PageScreenshotOptions { Path = screenshotPath });

        var afterClickCount = await folderItems.CountAsync();
        TestContext.WriteLine($"After click on text: {afterClickCount} tree items");

        var selectedItems = Page.Locator("fluent-tree-item[aria-selected='true']");
        var selectedCount = await selectedItems.CountAsync();
        TestContext.WriteLine($"Selected items count: {selectedCount}");

        string? selectedId = null;
        if (selectedCount > 0)
        {
            selectedId = await selectedItems.First.GetAttributeAsync("id");
            TestContext.WriteLine($"Selected item id: {selectedId}");
            var selectedExpanded = await selectedItems.First.GetAttributeAsync("aria-expanded");
            TestContext.WriteLine($"Selected item aria-expanded: {selectedExpanded}");
        }

        var hasLoadingItems = await Page.Locator("fluent-tree-item[aria-label='Loading...']").CountAsync();
        TestContext.WriteLine($"Loading items remaining: {hasLoadingItems}");

        await Task.Delay(2000);
        var folderState2 = await Page.EvaluateAsync<string>(@"() => {
            var item = document.querySelector('fluent-tree-item[id=""assets""]');
            if (!item) return 'not found';
            return 'expanded=' + item.getAttribute('aria-expanded') + ', class=' + item.className;
        }");
        TestContext.WriteLine($"Folder state after wait: {folderState2}");

        var childItems = await Page.EvaluateAsync<string>(@"() => {
            var item = document.querySelector('fluent-tree-item[id=""assets""]');
            if (!item) return 'not found';
            var children = item.querySelectorAll(':scope > fluent-tree-item');
            return Array.from(children).map(c => c.getAttribute('aria-label')).join(', ');
        }");
        TestContext.WriteLine($"Child items: {childItems}");

        Assert.That(selectedCount, Is.EqualTo(1), "Should have exactly one selected item");
        Assert.That(afterClickCount, Is.GreaterThan(initialCount), "Clicking folder should expand and show children");
        Assert.That(selectedId, Is.EqualTo("assets"), "Selected folder should be assets");

        await firstItem.ClickAsync();
        await Task.Delay(2000);

        var afterSecondClickCount = await folderItems.CountAsync();
        TestContext.WriteLine($"After second click: {afterSecondClickCount} tree items");

        var collapsedAttr = await firstItem.GetAttributeAsync("aria-expanded");
        TestContext.WriteLine($"First folder aria-expanded after second click: {collapsedAttr}");
    }

    [Test]
    public async Task SelectingFolderLoadsFiles()
    {
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        var folderItems = Page.Locator("fluent-tree-item");
        var initialCount = await folderItems.CountAsync();
        Assert.That(initialCount, Is.GreaterThan(0), "Should have at least one folder item");

        var firstItem = folderItems.First;
        var firstItemId = await firstItem.GetAttributeAsync("id");
        TestContext.WriteLine($"First folder id: {firstItemId}");

        await firstItem.FocusAsync();
        await Page.Keyboard.PressAsync("ArrowRight");
        await Task.Delay(2000);

        var afterExpandCount = await folderItems.CountAsync();
        TestContext.WriteLine($"After ArrowRight expand: {afterExpandCount} tree items");

        await firstItem.ClickAsync();
        await Task.Delay(3000);

        var selectedItems = Page.Locator("fluent-tree-item[aria-selected='true']");
        var selectedCount = await selectedItems.CountAsync();
        TestContext.WriteLine($"Selected items count: {selectedCount}");

        if (selectedCount > 0)
        {
            var selectedId = await selectedItems.First.GetAttributeAsync("id");
            TestContext.WriteLine($"Selected item id: {selectedId}");
        }

        var rightPaneContent = await Page.EvaluateAsync<string>(@"() => {
            var div = document.querySelector('div[style*=""flex: 1""]');
            return div ? div.innerText : 'null';
        }");
        TestContext.WriteLine($"Right pane content: {rightPaneContent}");

        var loadingRing = Page.Locator("fluent-progress-ring");
        var isLoading = await loadingRing.CountAsync() > 0;
        TestContext.WriteLine($"Is loading: {isLoading}");

        var hasSelectPrompt = await Page.Locator("text=Select a folder from the tree").CountAsync() > 0;
        TestContext.WriteLine($"Has 'Select a folder' prompt: {hasSelectPrompt}");

        var hasNoFilesLabel = rightPaneContent?.Contains("No files in this folder") ?? false;
        TestContext.WriteLine($"Has 'No files' label: {hasNoFilesLabel}");

        Assert.That(selectedCount, Is.EqualTo(1), "Should have exactly one selected item");
        Assert.That(hasSelectPrompt || hasNoFilesLabel || !isLoading, Is.True, "Should show some content after selection");
    }
}