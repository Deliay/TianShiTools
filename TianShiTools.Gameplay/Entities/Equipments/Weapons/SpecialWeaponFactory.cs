using System.Diagnostics.CodeAnalysis;

namespace TianShiTools.Gameplay.Entities.Equipments.Weapons;

public class SpecialWeaponFactory
{
    private Dictionary<string, Func<WeaponTemplate, GameplayWeapon>> _specialWeaponFactory = new();

    public void Register(string weaponId, Func<WeaponTemplate, GameplayWeapon> factory)
    {
        _specialWeaponFactory.Add(weaponId, factory);
    }

    public bool TryCreateWeapon(WeaponTemplate template, [NotNullWhen(true)] out GameplayWeapon? weapon)
    {
        if (!_specialWeaponFactory.TryGetValue(template.WeaponId, out var factory))
        {
            weapon = null;
            return false;
        }
        weapon = factory(template);
        return true;

    }
}