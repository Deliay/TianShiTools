using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Abilities;

public class AttributeAggregator : Dictionary<AttributeType, double>
{
    public void Addition(AttributeType type, double value)
    {
        if (base.ContainsKey(type)) base[type] += value;
        else base.Add(type, value);
    }

    public void Multiple(AttributeType type, double value)
    {
        if (base.ContainsKey(type)) base[type] += (base[type]) * value;
    }
}
