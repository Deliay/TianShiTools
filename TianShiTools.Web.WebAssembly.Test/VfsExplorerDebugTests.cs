using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace TianShiTools.Web.WebAssembly.Test;

[Parallelizable(ParallelScope.Self)]
[TestFixture]
public class VfsExplorerDebugTests : PageTest
{
    private string BaseUrl { get; } = "http://localhost:5256";

    [Test]
    public async Task DebugTreeViewExpand()
    {
        var vfsRequests = new List<string>();

        Page.Request += (_, req) =>
        {
            if (req.Url.Contains("vfs") || req.Url.Contains("tree"))
            {
                vfsRequests.Add($"{req.Method} {req.Url}");
            }
        };

        TestContext.WriteLine("Navigating to vfsexplorer...");
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        var treeItemCount = await Page.Locator("fluent-tree-item").CountAsync();
        TestContext.WriteLine($"Initial tree item count: {treeItemCount}");

        var allItems = await Page.Locator("fluent-tree-item").AllAsync();
        for (int i = 0; i < allItems.Count; i++)
        {
            var text = await allItems[i].TextContentAsync();
            var ariaExpanded = await allItems[i].GetAttributeAsync("aria-expanded");
            TestContext.WriteLine($"Item {i}: text='{text?.Trim()}', aria-expanded={ariaExpanded}");
        }

        if (treeItemCount >= 2)
        {
            var firstItem = Page.Locator("fluent-tree-item").First;
            await firstItem.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowRight");
            await Task.Delay(3000);

            var afterClickCount = await Page.Locator("fluent-tree-item").CountAsync();
            TestContext.WriteLine($"After expand: {afterClickCount} tree items");

            if (afterClickCount > treeItemCount)
            {
                TestContext.WriteLine("SUCCESS: Sub-items were loaded!");
                Assert.That(afterClickCount, Is.GreaterThan(treeItemCount));
            }
            else
            {
                TestContext.WriteLine("FAIL: No sub-items loaded after click!");
                Assert.Fail("No sub-items loaded after expand");
            }
        }
    }

    [Test]
    public async Task MultiLevelTreeViewExpandNoErrors()
    {
        var consoleErrors = new List<string>();
        var vfsRequests = new List<string>();

        Page.Console += (_, msg) =>
        {
            if (msg.Type.ToString() == "Error")
            {
                consoleErrors.Add(msg.Text);
            }
        };

        Page.Request += (_, req) =>
        {
            if (req.Url.Contains("vfs") || req.Url.Contains("tree"))
            {
                vfsRequests.Add($"{req.Method} {req.Url}");
            }
        };

        TestContext.WriteLine("Navigating to vfsexplorer...");
        await Page.GotoAsync($"{BaseUrl}/vfsexplorer");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Task.Delay(2000);

        TestContext.WriteLine("Expanding root items...");
        var items = await Page.Locator("fluent-tree-item").AllAsync();
        var expandedCount = 0;

        foreach (var item in items.Take(4))
        {
            var ariaExpanded = await item.GetAttributeAsync("aria-expanded");
            if (ariaExpanded == "false")
            {
                await item.FocusAsync();
                await Page.Keyboard.PressAsync("ArrowRight");
                await Task.Delay(1000);
                expandedCount++;
            }
        }

        TestContext.WriteLine($"Expanded {expandedCount} root items");
        await Task.Delay(2000);

        var finalItemCount = await Page.Locator("fluent-tree-item").CountAsync();
        TestContext.WriteLine($"Final tree item count: {finalItemCount}");

        TestContext.WriteLine("\n--- Console Errors ---");
        foreach (var err in consoleErrors)
        {
            TestContext.WriteLine($"ERROR: {err}");
        }

        TestContext.WriteLine("\n--- VFS Requests ---");
        foreach (var req in vfsRequests)
        {
            TestContext.WriteLine(req);
        }

        Assert.That(consoleErrors.Count, Is.EqualTo(0), $"Found {consoleErrors.Count} console errors");
        Assert.That(finalItemCount, Is.GreaterThan(4), "Should have expanded items");
    }
}