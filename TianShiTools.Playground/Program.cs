
using Microsoft.Extensions.DependencyInjection;
using TianShiTools.Database.Endfield.Data;
using TianShiTools.Database.Endfield.Extensions;
using TianShiTools.Gameplay.Entities.Characters;
using TianShiTools.Gameplay.Entities.Equipments.Armors;
using TianShiTools.Gameplay.Entities.Equipments.Weapons;
using TianShiTools.Gameplay.Entities.Equipments.Weapons.Gems;
using TianShiTools.Gameplay.Extensions;

var cfgPath = "/mnt/tmp/EndfieldDump/Data/TableCfg";
var serviceCollection = new ServiceCollection();

await serviceCollection.AddEndfieldGameplay(cfgPath);
await serviceCollection.AddEndfieldI18N<Languages.Chinese>(cfgPath);
await serviceCollection.AddDataTable<AttributeShowConfigTable>(cfgPath);
await serviceCollection.AddDataTable<SkillPatchTable>(cfgPath);

var services = serviceCollection.BuildServiceProvider();

var table = services.GetRequiredService<SkillPatchTable>();
Console.WriteLine(string.Join('\n', table.Keys.Order()));
return;

var characterTemplate = new CharacterTemplate("chr_9000_endmin", 90, 2, [
    "chr_9000_endmin_1", "chr_9000_endmin_3", "chr_9000_endmin_5", "chr_9000_endmin_7"
]);
var armorsTemplate = new ArmorsTemplate([
    (GameplayArmorSlot.Body, new ArmorTemplate("item_equip_t4_suit_phy01_body_02", [3, 2, 3])),
    (GameplayArmorSlot.Hand ,new ArmorTemplate("item_equip_t4_suit_poise01_hand_01", [2, 0, 2])),
    (GameplayArmorSlot.Arm1, new ArmorTemplate("item_equip_t4_suit_phy01_edc_03", [3, 1, 2])),
    (GameplayArmorSlot.Arm2, new ArmorTemplate("item_equip_t4_suit_phy01_edc_03", [2, 1, 2]))
]);
var weaponTemplate = new WeaponTemplate("wpn_sword_0021", 90, 1, 4);
var gemTemplate = new GemTemplate([
    ("gat_passive_attr_agi", 6),
    ("gat_passive_attr_atk", 6),
    ("gst_passive_magabn", 3)
]);

var charaFactory = services.GetRequiredService<CharacterFactory>();
var weaponFactory = services.GetRequiredService<WeaponFactory>();
var armorFactory = services.GetRequiredService<ArmorFactory>();
var character = charaFactory.Create(characterTemplate);
character.Armors = armorFactory.CreateArmors(armorsTemplate);
character.Weapon = weaponFactory.CreateWeapon(weaponTemplate, gemTemplate);

var container = character.GetAbilities();

var attributes = container.AggregateAttributes();

var i18N = services.GetRequiredService<I18N>();
var showTable = services.GetRequiredService<AttributeShowConfigTable>();

foreach (var (source, modifier) in container.Modifiers)
{
    Console.WriteLine($"{i18N[source.Source]}: {modifier}");
}

foreach (var (source, skill) in container.Skills)
{
    Console.WriteLine($"{i18N[source.Source]}: {i18N[skill.description]}");
}

foreach (var (key, value) in attributes)
{
    Console.WriteLine(!showTable.ContainsKey($"{(int)key}")
        ? $"{key}：{value}"
        : $"{i18N[showTable[key].list.First().name]}: {value}");
}