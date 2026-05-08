using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Components;

public static class ItemExtensions
{
    extension(IEnumerable<string> rewardIds)
    {
        public IAsyncEnumerable<ItemStack> ToMergedItemStacks(NetworkDataTable<RewardTable, RewardTableData> table)
        {
            return rewardIds.ToAsyncEnumerable()
                .SelectMany(async (id, ct) =>
                {
                    var reward = await table.GetValueAsync(id, ct);
                    return reward.itemBundles.Concat(reward.probItemBundles);
                })
                .Merge();
        }
        public ValueTask<(IEnumerable<ItemStack> fixedItems, IEnumerable<ItemStack> probItems)> ToItemStacks(NetworkDataTable<RewardTable, RewardTableData> table)
        {
            return rewardIds.ToAsyncEnumerable()
                .Select(async (id, ct) =>
                {
                    var reward = await table.GetValueAsync(id, ct);
                    return (fixedItems: reward.itemBundles.AsEnumerable(), probItems: reward.probItemBundles.AsEnumerable());
                })
                .AggregateAsync((Enumerable.Empty<ItemStack>(), Enumerable.Empty<ItemStack>()), (a, b) => (a.Item1.Concat(b.Item1), a.Item2.Concat(b.Item2)));
        }
        public IAsyncEnumerable<ItemStack> ToFixedItemStacks(NetworkDataTable<RewardTable, RewardTableData> table)
        {
            return rewardIds.ToAsyncEnumerable()
                .SelectMany(async (id, ct) =>
                {
                    var reward = await table.GetValueAsync(id, ct);
                    return reward.itemBundles.AsEnumerable();
                })
                .Merge();
        }
        public IAsyncEnumerable<ItemStack> ToProbItemStacks(NetworkDataTable<RewardTable, RewardTableData> table)
        {
            return rewardIds.ToAsyncEnumerable()
                .SelectMany(async (id, ct) =>
                {
                    var reward = await table.GetValueAsync(id, ct);
                    return reward.probItemBundles.AsEnumerable();
                })
                .Merge();
        }
    }
    
    extension(IAsyncEnumerable<ItemStack> items)
    {
        public IAsyncEnumerable<ItemStack> Merge()
        {
            return items.GroupBy(item => item.id)
                .Select(g => new ItemStack(g.Key, g.Sum(i => i.count)));
        }

        public IAsyncEnumerable<ItemStack> SortByItemRarity(NetworkDataTable<ItemTable, ItemData> table)
        {
            return items
                .Select(async (i, ct) => (item: i, itemData: await table.GetValueAsync(i.id, ct)))
                .OrderByDescending(i => (i.itemData.rarity, i.itemData.type, i.item.count))
                .Select(i => i.item);
        }
    }
    
    extension(IEnumerable<ItemStack> items)
    {
        public IEnumerable<ItemStack> Merge()
        {
            return items.GroupBy(item => item.id)
                .Select(g => new ItemStack(g.Key, g.Sum(i => i.count)));
        }

        public IEnumerable<ItemStack> Subtract(IEnumerable<ItemStack> other)
        {
            var otherDict = other.GroupBy(item => item.id)
                .ToDictionary(g => g.Key, g => g.Sum(i => i.count));
            return items.GroupBy(item => item.id)
                .Select(g =>
                {
                    var count = g.Sum(i => i.count);
                    otherDict.TryGetValue(g.Key, out var otherCount);
                    return new ItemStack(g.Key, count - otherCount);
                })
                .Where(item => item.count > 0);
        }
    }

    extension(int amount)
    {
        public string ToCountString()
        {
            return amount > 10000 ? $"{amount / 1000f:N1}k" : $"{amount}";
        }
    }

    extension(ItemData item)
    {
        public string GetRarityColor()
        {
            return item.rarity switch
            {
                1 => "#a0a0a0",
                2 => "#dcdc00",
                3 => "#26BBFD",
                4 => "#9452FA",
                5 => "#FFBB03",
                6 => "#fe5a00",
                _ => "#FFFFFF",
            };
        }
    }
}
