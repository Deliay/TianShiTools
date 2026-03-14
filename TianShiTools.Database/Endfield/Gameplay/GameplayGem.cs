using System.Collections;
using TianShiTools.Database.Endfield.Data;

namespace TianShiTools.Database.Endfield.Gameplay;

public class GameplayGem(GemData[] slots) : IEnumerable<(GemData gem, int level)>
{
    private readonly int[] _slotLevel = Enumerable.Repeat(1, slots.Length).ToArray();
    
    public int Count => _slotLevel.Length;

    public GemData GetSlot(int index) => slots[index];
    
    public int this[int index]
    {
        get => _slotLevel[index];
        set => _slotLevel[index] = Math.Min(index == 2 ? 3 : 6, Math.Max(1, value));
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

    public IEnumerator<(GemData gem, int level)> GetEnumerator()
    {
        return slots.Zip(_slotLevel, (s, i) => (s, i)).GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
