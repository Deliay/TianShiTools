using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayEquips(
    EquipSuitTable suitTable,
    EquipTable equipTable,
    ItemTable itemTable) : IAggregatable
{

    public GameplayEquip? Body { get; set; }
    public GameplayEquip? Hand { get; set; }
    public GameplayEquip? Arm1 { get; set; }
    public GameplayEquip? Arm2 { get; set; }

    public void CreateEquip(string itemId, params int[] enhancements)
    {
        var equip = new GameplayEquip(equipTable[itemId]);
        switch (equip.Equip.partType)
        {
            case EquipPartType.Body:
                Body = equip;
                break;
            case EquipPartType.Hand:
                Hand = equip;
                break;
            case EquipPartType.EDC when Arm1 is null:
                Arm1 = equip;
                break;
            case EquipPartType.EDC when Arm2 is null:
                Arm2 = equip;
                break;
            case EquipPartType.EDC:
                throw new InvalidOperationException("Clear one EDC slot for create new equip!");
            default:
                throw new ArgumentOutOfRangeException(nameof(itemId), "Unsupported equip type!");
        }

        for (var i = 0; i < Math.Min(enhancements.Length, equip.Attributes.Length); i++)
        {
            equip[equip.Attributes[i]] = enhancements[i];
        }
    }
    
    private IEnumerable<GameplayEquip> HandleEquips(AttributeContainer container, params GameplayEquip?[] equips)
    {
        foreach (var equip in equips)
        {
            if (equip is null) continue;
            var name = itemTable[equip.Equip.itemId].name.ToSource();
            container.AddRange(name, equip.GetEquipModifiers());
            yield return equip;
        }
    }
    
    public AttributeContainer Aggregate()
    {
        var container = new AttributeContainer();
        var allEquips = HandleEquips(container, [Body, Hand, Arm1, Arm2]).ToList();

        var suitCounts = allEquips.Select(e => e.Equip.suitID)
            .GroupBy(suitId => suitId, (key, group) => (key, count: group.Count()));

        var suitSkills = suitCounts
            .SelectMany((kv) => suitTable[kv.key].list.Select(skill => (kv, skill)))
            .Where(p => p.kv.count >= p.skill.equipCnt);

        return container;
    }
}