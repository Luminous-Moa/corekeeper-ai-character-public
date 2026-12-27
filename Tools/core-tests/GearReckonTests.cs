// The gear formulas the bridge's gear calculator has too (fixtures/gear-reckon-table.json, read by Tools/ai-bridge/test/gear-calc.test.mjs as well).
using System;
using System.Collections.Generic;
using System.IO;

public static class GearReckonTests
{
    public static void Run()
    {
        var table = (Dictionary<string, object>)AIMemRules.Js.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "gear-reckon-table.json")));
        void Rows(string part, int least, string what, Func<Func<string, int>, Dictionary<string, object>, int> reckon)
        {
            var rows = (List<object>)((Dictionary<string, object>)table[part])["rows"]; var bad = new List<string>();
            foreach (Dictionary<string, object> r in rows)
            {
                int N(string name) => Convert.ToInt32(r[name]);
                int got = reckon(N, r);
                if (got != N("value")) bad.Add($"{string.Join(" ", r)}: {got}");
            }
            Program.Check(rows.Count >= least && bad.Count == 0, $"GEARRECKON {what}: every row of gear-reckon-table.json {part} ({rows.Count})" + (bad.Count == 0 ? "" : ": " + string.Join(" | ", bad)));
        }
        Rows("armor", 5, "armor value", (n, _) => AICombatFacts.ArmorValue(new CombatMyEffects { Read = true, Armor = n("armor"), ArmorByMove = n("armorByMove"), MoveSpeed = n("move"), ArmorPct = n("armorPct") }));
        Rows("taken", 6, "a hit after armor", (n, r) => AICombatFacts.AfterArmor(n("hit"), n("armorValue"), n("takenPct"), n("lessBoss"), (bool)r["isBoss"]));
        Rows("reinforced", 4, "a reinforced weapon's damage", (n, _) => AIGearWear.WeaponDamage(n("damage"), 2, 1));
        Rows("swing", 4, "one swing", (n, _) => AICombatFacts.PerSwing(new CombatDealtIn { WeaponBase = n("weapon"), Me = new CombatMyEffects { Read = true, AllDamage = n("dmg"), MeleeDamagePhysical = n("phys"), MeleeDamage = n("meleePct") } }).PerSwing);
    }
}
