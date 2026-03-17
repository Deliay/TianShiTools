using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Gameplay.Entities.Equipments.Weapons.Gems;

public class GameplayGemLore(GemData data, int level)
{
    public GemData GemData { get; } = data;
    public int Level { get; set; } = level;
}
