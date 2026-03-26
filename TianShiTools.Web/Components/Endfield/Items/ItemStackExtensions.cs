using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Web.Components.Endfield.Items;

public static class ItemStackExtensions
{
    extension(IEnumerable<ItemStack> items)
    {
        public IEnumerable<ItemStack> Merge()
        {
            return items.GroupBy(item => item.id)
                .Select(g => new ItemStack(g.Key, g.Sum(i => i.count)));
        }
    }
}