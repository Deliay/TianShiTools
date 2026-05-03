using TianShiTools.Database;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.WebAssembly.Components;

public static class ItemExtensions
{
    extension(IAsyncEnumerable<ItemStack> items)
    {
        public IAsyncEnumerable<ItemStack> Merge()
        {
            return items.GroupBy(item => item.id)
                .Select(g => new ItemStack(g.Key, g.Sum(i => i.count)));
        }

        public IAsyncEnumerable<ItemStack> SortByItemRarity(IReadOnlyDictionary<string, ItemData> itemDict)
        {
            return items
                .Where(i => itemDict.ContainsKey(i.id))
                .Select(i => (item: i, itemData: itemDict[i.id]))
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
