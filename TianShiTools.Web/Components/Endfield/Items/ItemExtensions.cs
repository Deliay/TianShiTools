using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.Components.Endfield.Items;

public static class ItemExtensions
{
    extension(IEnumerable<ItemStack> items)
    {
        public IEnumerable<ItemStack> Merge()
        {
            return items.GroupBy(item => item.id)
                .Select(g => new ItemStack(g.Key, g.Sum(i => i.count)));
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