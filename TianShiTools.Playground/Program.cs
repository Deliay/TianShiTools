using TianShiTools.Database.Endfield.Data;
using TianShiTools.Database.Endfield.Gameplay;

var langBasePath = "/mnt/tmp/EndfieldDump/Data/TableCfg";
var gameplay = new Gameplay(langBasePath);


var gem = await gameplay.CreateGem([
    "gat_passive_attr_agi",
    "gat_passive_attr_atk",
    "gst_passive_magabn"
]);
gem.SetLevel(6, 6, 3);

var weapon = await gameplay.CreateWeapon("wpn_sword_0021");
weapon.Level = 90;
weapon.BreakthroughLevel = 4;
weapon.Gem = gem;
weapon.Potential = 1;

var character = await gameplay.CreateCharacter("chr_9000_endmin");
character.Level = 90;
character.Potential = 2;
character.Weapon = weapon;
character.EnableTalents([
    "chr_9000_endmin_1", "chr_9000_endmin_3", "chr_9000_endmin_5", "chr_9000_endmin_7"]);
character.Equips.CreateEquip("item_equip_t4_suit_phy01_body_02", [3, 2, 3]);
character.Equips.CreateEquip("item_equip_t4_suit_phy01_edc_03", [3, 1, 3]);
character.Equips.CreateEquip("item_equip_t4_suit_phy01_edc_03", [2, 1, 2]);
character.Equips.CreateEquip("item_equip_t4_suit_poise01_hand_01", [2, 0, 2]);


var characterAggregate = character.Aggregate();

// 武陵buff 5% atk
// TODO 做成按照table添加
var bufferName = new I18nRef(-6700419658891259978, "");
characterAggregate.Add(bufferName.ToSource(), new AttributeModifier(
    AttributeType.Atk, 0.05, ModifierType.BaseMultiplier));

var characterSum = characterAggregate.Sum();

var i18n = await gameplay.LoadI18nAsync<Languages.Chinese>();

foreach (var keyValuePair in characterSum)
{
    Console.WriteLine($"{keyValuePair.Key}: {keyValuePair.Value}");
}


record BriefItem(string Type, string ShowingType, string ValuableTabType);