using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayGem(GemData[] slots)
{
    private readonly int[] _slotLevel = new int[slots.Length];
    
    public int Count => _slotLevel.Length;

    public int this[int index]
    {
        get => _slotLevel[index];
        set => _slotLevel[index] = Math.Min(6, Math.Max(1, value));
    }

    public int GemLevelByTagId(string tagId)
    {
        var index = Array.FindIndex(slots, slot => slot.tagId == tagId);
        return index == -1 ? 1 : Math.Min(9, Math.Max(1, _slotLevel[index]));
    }

    public void SetLevel(params int[] levels)
    {
        for (var i = 0; i < Math.Min(levels.Length, Count); i++)
        {
            _slotLevel[i] = levels[i];
        }
    }
}
