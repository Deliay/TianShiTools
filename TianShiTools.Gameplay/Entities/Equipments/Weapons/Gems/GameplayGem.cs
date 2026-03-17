namespace TianShiTools.Gameplay.Entities.Equipments.Weapons.Gems;

public class GameplayGem(GameplayGemLore[] lores)
{
    public GameplayGemLore this[int index] => lores[index];

    public int GemLevelByTagId(string tagId)
    {
        var index = Array.FindIndex(lores, slot => slot.GemData.tagId == tagId);
        return index == -1 ? 1 : Math.Min(9, Math.Max(1, lores[index].Level));
    }
}
