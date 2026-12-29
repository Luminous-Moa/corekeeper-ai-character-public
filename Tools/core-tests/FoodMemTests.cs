using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// 먹은음식-기억 (2026-11-12): what the character ate becomes "eat" events, one per eat, written at once (HEAD decision
// after review 1; the memory graph groups them into meals). The event's shape is tested here; the game-side hooks
// (EatSkill, the inventory "use" of an eatable, AIExperience.Ate) are pinned by their source text (as MemRecTests).
public static class FoodMemTests
{
    public static void Run()
    {
        // ---- the event's shape: kind eat, ents item:<food> (no cell / area keys, as item_first), d with tile
        Program.Check(string.Join(",", AIMealLog.Ents("Mushroom")) == "item:Mushroom" && AIMealLog.Ents("").Count == 0 && AIMealLog.Ents(null).Count == 0,
            "FM1a. ents: item:<food>, nothing for no name");
        string d = AIMealLog.Json("Mushroom", 0, 1, 9, 58, new[] { -20, 60 });
        Program.Check(d == "{\"item\":\"Mushroom\",\"n\":1,\"add\":9,\"hunger\":58,\"tile\":[-20,60]}", "FM1b. d: item, n, add, hunger, tile — got " + d);
        string dc = AIMealLog.Json("CookedSoup", 0x01F401F5, 2, 30, -1, null);
        Program.Check(dc == "{\"item\":\"CookedSoup\",\"n\":2,\"add\":30,\"hunger\":-1,\"var\":32768501}", "FM1c. var only for a variation (a cooked dish), tile only when known — got " + dc);
        string dir = Path.Combine(Path.GetTempPath(), "foodmem-" + Guid.NewGuid().ToString("N"));
        try
        {
            var rec = new ExpRecorder(dir, "w1", "claude") { Clock = () => 1_800_000_000 };
            rec.Load();
            rec.Event("eat", "s.1", AIMealLog.Ents("Mushroom"), "game", d);
            long downId = rec.Down(new List<string>(), "x", new ExpCond());
            var lines = File.ReadAllLines(Path.Combine(dir, "events.jsonl"));
            var e = ExpJson.Parse(lines.First(l => l.Contains("\"kind\":\"eat\""))) as Dictionary<string, object>;
            var dd = ExpJson.GetO(e, "d");
            Program.Check(ExpJson.GetS(e, "run") == "s.1" && string.Join(",", ExpJson.GetSA(e, "ents")) == "item:Mushroom" && ExpJson.GetS(dd, "item") == "Mushroom"
                && ExpJson.GetI(dd, "n") == 1 && ExpJson.GetI(dd, "add") == 9 && ExpJson.GetI(dd, "hunger") == 58,
                "FM1d. the event as written reads back (events.jsonl line, ExpJson)");
            Program.Check(ExpJson.GetL(e, "id") < downId, "FM1e. written at once: an eat just before a down has the smaller id (no meal waiting to close)");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // ---- the game side, pinned by its source text
        string scripts = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts");
        string combat = File.ReadAllText(Path.Combine(scripts, "AICombat.cs")), exp = File.ReadAllText(Path.Combine(scripts, "AIExperience.cs")),
            inv = File.ReadAllText(Path.Combine(scripts, "AIInventory.cs"));
        Program.Check(combat.Contains("AIVitals.NoteAte(_id, now, isInstantPot); AIExperience.Ate(server, player, _id, _variation);"),
            "FM2a. EatSkill: the eat is recorded where the count went down (the same place AIVitals notes it)");
        Program.Check(inv.Contains("if (AIInventory.Info(_move.beforeFrom)?.objectType == ObjectType.Eatable)")
            && inv.Contains("AIExperience.Ate(world, player, _move.beforeFrom.objectID, _move.beforeFrom.variation, _useBefore - count);"),
            "FM2b. the inventory 'use' of an eatable: one eat event with the count it used");
        int iAte = exp.IndexOf("public static void Ate(World server, Entity player, ObjectID id, int variation, int n = 1)", StringComparison.Ordinal);
        int iEv = iAte < 0 ? -1 : exp.IndexOf("r.Event(\"eat\", r.Open?.run, AIMealLog.Ents(id.ToString()), \"game\", d);", iAte, StringComparison.Ordinal);
        int iTry = iAte < 0 ? -1 : exp.IndexOf("try", iAte, StringComparison.Ordinal), iCatch = iEv < 0 ? -1 : exp.IndexOf("catch (Exception e)", iEv, StringComparison.Ordinal);
        Program.Check(iAte > 0 && iEv > iAte && iTry > iAte && iTry < iEv && iCatch > iEv,
            "FM2c. AIExperience.Ate writes the eat at once (kind eat, src game, the run going on) inside its own try");
        Program.Check(exp.IndexOf("if (s.eatErrLogged) return;", Math.Max(0, iCatch), StringComparison.Ordinal) > iCatch && exp.Contains("s.eatErrLogged = true;"),
            "FM2d. a failed write is logged once per character (review 1 F5)");
        Program.Check(!exp.Contains("WriteMeal") && !exp.Contains("meals."), "FM2e. no meal kept in the game any more (no flush at a down, a reset or a world change)");
    }
}
