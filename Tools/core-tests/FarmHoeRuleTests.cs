using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

// farmhoe (2026-11-14, work/2026-11/2026-11-14-밭일구기멈춤/farmhoe-impl-1.md): a hoe press digs tiles next to the aimed
// one; FarmSkill took the next chosen tile's dig for someone else's change and ended after one tile (base-20261114c L8).
// Core/AIFarmHoeRule.Judge tells this run's dig from someone else's change; NewlyDug finds a press's dig in the 3x3.
// The mod's side (FarmSkill.Tick, AIFarm.TileStale) is pinned by its source text.
public static class FarmHoeRuleTests
{
    static AIFarmHoeRule.Stamp S(bool dug = false, bool watered = false, bool crop = false, int cropId = 0, int idx = 0, int ver = 0, bool ripe = false) =>
        new AIFarmHoeRule.Stamp { Dug = dug, Watered = watered, HasCrop = crop, CropId = cropId, CropIndex = idx, CropVersion = ver, Ripe = ripe };

    public static void Run()
    {
        var ground = S();
        // HR1: the case of the live run: not dug at the choice, dug now by a press of this run -> this run's work
        Program.Check(AIFarmHoeRule.Judge(ground, S(dug: true), true) == AIFarmHoeRule.Verdict.ThisRun,
            "HR1. dug by a press of this run, the rest as at the choice -> this run's work");
        // HR2: the protection kept: a dig no press of this run explains, a crop or water change
        Program.Check(AIFarmHoeRule.Judge(ground, S(dug: true), false) == AIFarmHoeRule.Verdict.Changed
            && AIFarmHoeRule.Judge(ground, S(dug: true, crop: true, cropId: 9, idx: 3, ver: 1), true) == AIFarmHoeRule.Verdict.Changed
            && AIFarmHoeRule.Judge(S(crop: true, cropId: 9, idx: 3, ver: 1, ripe: true), S(dug: true), true) == AIFarmHoeRule.Verdict.Changed
            && AIFarmHoeRule.Judge(ground, S(dug: true, watered: true), true) == AIFarmHoeRule.Verdict.Changed
            && AIFarmHoeRule.Judge(S(dug: true), S(), true) == AIFarmHoeRule.Verdict.Changed,
            "HR2. someone else's change still ends the run: a dig no press explains, a crop/water change, undug");
        // HR3: unchanged stays unchanged, whatever the sets say
        Program.Check(AIFarmHoeRule.Judge(ground, ground, true) == AIFarmHoeRule.Verdict.Unchanged
            && AIFarmHoeRule.Judge(S(crop: true, cropId: 4, idx: 2, ver: 5), S(crop: true, cropId: 4, idx: 2, ver: 5), false) == AIFarmHoeRule.Verdict.Unchanged
            && AIFarmHoeRule.Judge(S(crop: true, cropId: 4, idx: 2, ver: 5), S(crop: true, cropId: 4, idx: 2, ver: 6), false) == AIFarmHoeRule.Verdict.Changed,
            "HR3. the same stamp is unchanged; another crop entity (version) is a change (SameTile's CropEntity)");
        // HR4: NewlyDug: the 3x3 cells not dug at the press and dug at its result, in Cell order, the pressed tile included
        {
            var before = new bool[9]; var after = new bool[9];
            before[AIFarmHoeRule.Cell(1, 1)] = true; after[AIFarmHoeRule.Cell(1, 1)] = true;      // dug before: not this press
            after[AIFarmHoeRule.Cell(0, 0)] = true; after[AIFarmHoeRule.Cell(-1, 0)] = true; after[AIFarmHoeRule.Cell(0, 1)] = true;
            before[AIFarmHoeRule.Cell(1, -1)] = true;                                              // undug since: not a dig
            var got = AIFarmHoeRule.NewlyDug(new int2(-81, 36), before, after);
            var want = new List<int2> { new int2(-82, 36), new int2(-81, 36), new int2(-81, 37) };
            bool same = got.Count == want.Count; for (int i = 0; same && i < got.Count; i++) same = got[i].Equals(want[i]);
            Program.Check(same && AIFarmHoeRule.NewlyDug(new int2(0, 0), null, after).Count == 0 && AIFarmHoeRule.NewlyDug(new int2(0, 0), new bool[3], after).Count == 0,
                $"HR4. NewlyDug: three newly dug cells around (-82,36) .. (-81,37) in Cell order, a cell dug before and one undug since left out (got {string.Join(" ", got.ConvertAll(t => $"({t.x},{t.y})"))}); bad input -> none");
        }
        // HR5: the mod's side by its source text
        {
            string f = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.cs");
            string src = File.Exists(f) ? File.ReadAllText(f) : "";
            string fs = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIFarm.Skills.cs");
            string skills = File.Exists(fs) ? File.ReadAllText(fs) : "";
            int tick = skills.IndexOf("public override BodyInput Tick(", skills.IndexOf("public partial class FarmSkill", StringComparison.Ordinal), StringComparison.Ordinal);
            string body = tick < 0 ? "" : skills.Substring(tick, Math.Max(0, skills.IndexOf("private int SelectedHotbar(", tick, StringComparison.Ordinal) - tick));
            // farmflow C1 (2026-11-15): the order of Tick is Core/AIFarmFlow.cs; FarmSkill's IFarmGame members (in body) are its steps
            string fl = Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "Core", "AIFarmFlow.cs");
            string flow = File.Exists(fl) ? File.ReadAllText(fl) : "";
            // farmrange 2: the press works on its whole area R (the 3x3 window is gone), read at the press and at its result
            int satisfied = body.IndexOf("SettleRange(server, player, now, true);", StringComparison.Ordinal), note = body.IndexOf("Note(server, player, t);", StringComparison.Ordinal);
            bool ok = satisfied > 0 && note > satisfied                                                    // the press is settled before the target is noted
                && body.Contains("SettleRange(server, player, now, false)")                                 // and before a re-press (farmfix A: its change counts for the cap)
                && body.Contains("AIFarm.TileStale(server, player, _selection, _i, _run, out byThisRun)") && flow.Contains("string stale = g.TileStale(out bool byThisRun);")
                && flow.IndexOf("g.SettledDone();", StringComparison.Ordinal) > 0 && flow.IndexOf("bool changed = g.SettleWait();", StringComparison.Ordinal) > flow.IndexOf("if (now - PressAt < Wait)", StringComparison.Ordinal)
                && !body.Contains("AIFarm.TileStale(server, player, _selection, _i);")
                && body.Contains("if (RangeAct) BeginRange(server, player, t, now);")                       // R at each tool press
                && !src.Contains("DugAround(") && !skills.Contains("DugAround(")
                && src.Contains("AIFarmHoeRule.Judge(RuleStamp(before), RuleStamp(now), by, selection.Mode)")
                && src.Contains("changed before its turn [")                                                // diagnosis line 1
                && skills.Contains("FARM PRESS #")                                                          // the press line
                && skills.Contains("if (!AIFarm.IsPlot(n)) { AIFarm.NotePlot(n); noted++; }");
            Program.Check(ok, "HR5. AIFarm.cs: each tool press reads its area R, settled before Note and before a re-press; TileStale gets the run's sets; side digs noted as plots; the press line and the diagnosis line");

            // HR7 (farmhoe 3 / farmrange 2): side changes taken only from a press that did its work; counted once (_counted
            // in SettleRange and Note) and only inside the selection's area (N1); a harm stops the run; the request reached
            // stops pressing; the start check logs its refusals (L5)
            int settle = skills.IndexOf("private bool SettleRange(", StringComparison.Ordinal);   // farmfix A: returns whether the area changed
            string sa = settle < 0 ? "" : skills.Substring(settle, Math.Max(0, skills.IndexOf("private int SelectedHotbar(", settle, StringComparison.Ordinal) - settle));
            int take = sa.IndexOf("bool work = _rangeExact ? AIFarmRange.DidWork(r, _act, Seeding)", StringComparison.Ordinal),
                gate = sa.IndexOf("var take = work ? AIFarmRange.Taken(r, _act, Seeding) : new AIFarmRange.Result();", StringComparison.Ordinal),   // farmrange 5 L2
                add = sa.IndexOf("_run.Dug.Add(n);", StringComparison.Ordinal);
            int st0 = src.IndexOf("public static string SelectionStale(", StringComparison.Ordinal);
            string stale = st0 < 0 ? "" : src.Substring(st0, Math.Max(0, src.IndexOf("public static string TileStale(", st0, StringComparison.Ordinal) - st0));
            bool ok7 = take > 0 && gate > take && add > gate                                                  // nothing is taken before the work test
                && sa.Contains("if (_act == \"hoe\" && AIFarm.InSelectionArea(_selection, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }")
                && sa.Contains("if (_act == \"harvest\" && AIFarm.InSelectionArea(_selection, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }")
                && sa.Contains("if (_act == \"water\" && AIFarm.InSelectionArea(_selection, n) && _counted.Add(n)) { _done++; counted++; ActOk(n); }")
                && sa.Contains("_run.Harvested.Add(n); AIFarm.NoteHarvest(1);")                              // the hoe's harvest counts, any owner
                && skills.Contains("if (!_counted.Add(t)) return;")
                && sa.Contains("if (r.Bad && _rangeExact)") && flow.Contains("if (g.BadStop != null) return FarmAct.Finish(FarmEnd.Failed, FarmStop.BadStop);")
                && flow.Contains("case FarmStop.BadStop: o.Why = badStop; break;") && body.Contains("_selection != null ? _selection.Requested : 0, _badStop);")   // farmflow C2: Act through AIFarmFlow.Out
                && flow.Contains("if (g.Requested > 0 && g.Done >= g.Requested) return FarmAct.Finish(FarmEnd.Done, FarmStop.Requested);")
                && body.Contains("int IFarmGame.Requested => _selection != null ? _selection.Requested : 0;")
                && sa.Contains("not taken (the press did not do its work)")
                && stale.Contains("changed before the start [") && stale.Contains("no longer a new plot tile at the start");
            Program.Check(ok7, "HR7. AIFarm.cs: side changes taken only after DidWork, counted once inside the selection's area (N1), harvests noted for any owner, a harm stops the run, the request reached stops pressing, the start check logs its refusals (L5)");

            // HR8 (farmrange 5): H1 — R from the formula (the game's start compared only) and the aim held again after a walk;
            // M1 — a tile this run changed counts only when Satisfied; L2 — only this press's kind is taken; L3·L7 — water
            // removal and slime warn without stopping; L5 — the stop reason has no tiles; L1 — the size buffer length checked
            int br = skills.IndexOf("private void BeginRange(", StringComparison.Ordinal);
            string bra = br < 0 ? "" : skills.Substring(br, Math.Max(0, skills.IndexOf("private bool SettleRange(", br, StringComparison.Ordinal) - br));
            bool ok8 = bra.Contains("_rangeStart = formula;") && !bra.Contains("_rangeStart = r.GameStartRead ? r.GameStart")
                && flow.Contains("if (reAim) TileAt = now;")   // farmrange 6: the re-aim after a walk now goes through AIFarmApproach (FA5)
                && flow.Contains("if (byThisRun && g.Satisfied()) { g.DoneByArea(); return Next(g, now); }")
                && body.Contains("void IFarmGame.DoneByArea() { World server = _w; Entity player = _p; int2 t = T; Note(server, player, t);")
                && sa.Contains("foreach (int i in take.Dug)") && !sa.Contains("foreach (int i in r.Dug)")
                && sa.Contains("if (r.Warn && _rangeExact)") && sa.Contains("_badStop = $\"범위 누름이 밭·바닥을 상하게 함({r.BadKinds()}) — 멈춤\";")
                && src.Contains("if (buf.Length > index) r.Var = buf.GetElementForEquipment(slot).sizeVariationToPlace;")
                && src.Contains("cell.Ripe = crop.ripe && w.EntityManager.HasComponent<PlantCD>(crop.e)");
            int arrive = flow.IndexOf("TileAt = now;", flow.IndexOf("FarmWalkFail.NotReached", StringComparison.Ordinal) + 1, StringComparison.Ordinal), press = flow.IndexOf("Presses++;", StringComparison.Ordinal);
            Program.Check(ok8 && arrive > 0 && press > arrive, "HR8. AIFarm.cs: R from the formula, the aim held 0.25 s after a walk (H1); counted only when Satisfied (M1); only this press's kind (L2); water removal/slime warn only (L3·L7); a stop reason without tiles (L5); buffer length (L1); ripe needs PlantCD (L6)");
        }

        // HR6 (farmhoe 3, review L1): a press takes its side digs only when it dug its aimed tile (the 3x3 centre)
        {
            var b0 = new bool[9]; var a0 = new bool[9]; a0[AIFarmHoeRule.Cell(0, 0)] = true; a0[AIFarmHoeRule.Cell(-1, 0)] = true;
            var b1 = new bool[9]; var a1 = new bool[9]; a1[AIFarmHoeRule.Cell(-1, 0)] = true;                        // only a side tile changed
            var b2 = new bool[9]; b2[AIFarmHoeRule.Cell(0, 0)] = true; var a2 = (bool[])b2.Clone(); a2[AIFarmHoeRule.Cell(0, 1)] = true;   // target dug already
            Program.Check(AIFarmHoeRule.TakesSideDigs(b0, a0) && !AIFarmHoeRule.TakesSideDigs(b1, a1) && !AIFarmHoeRule.TakesSideDigs(b2, a2)
                && !AIFarmHoeRule.TakesSideDigs(null, a0) && !AIFarmHoeRule.TakesSideDigs(new bool[2], a0),
                "HR6. TakesSideDigs: the target dug by this press -> yes; only a side tile, or the target dug before the press -> no; bad input -> no");
        }

        // HR9 (12-20 live run): harvest ignores ground moisture changes (watered=1->0 or 0->1) while crop & dug stay intact;
        // water/hoe/plant keep strict Watered comparison, and harvest still detects crop/dug changes.
        {
            var ripeWet = S(dug: true, watered: true, crop: true, cropId: 8005, idx: 53016, ver: 52, ripe: true);
            var ripeDry = S(dug: true, watered: false, crop: true, cropId: 8005, idx: 53016, ver: 52, ripe: true);
            var harvestedDry = S(dug: true, watered: false, crop: false);
            var flatDry = S(dug: false, watered: false, crop: false);
            var byHarv = new AIFarmHoeRule.ByRun { Harvested = true };

            bool harvIgnoreWater = AIFarmHoeRule.SameForMode(ripeWet, ripeDry, "harvest")
                && AIFarmHoeRule.SameForMode(ripeDry, ripeWet, "harvest")
                && AIFarmHoeRule.Judge(ripeWet, ripeDry, default, "harvest") == AIFarmHoeRule.Verdict.Unchanged
                && AIFarmHoeRule.Judge(ripeWet, harvestedDry, byHarv, "harvest") == AIFarmHoeRule.Verdict.ThisRun;
            bool harvStillCatchesReal = !AIFarmHoeRule.SameForMode(ripeWet, harvestedDry, "harvest")
                && !AIFarmHoeRule.SameForMode(ripeWet, flatDry, "harvest")
                && AIFarmHoeRule.Judge(ripeWet, harvestedDry, default, "harvest") == AIFarmHoeRule.Verdict.Changed;
            bool otherModesStrict = !AIFarmHoeRule.SameForMode(ripeWet, ripeDry, "water")
                && !AIFarmHoeRule.SameForMode(ripeWet, ripeDry, "hoe")
                && !AIFarmHoeRule.SameForMode(ripeWet, ripeDry, "plant")
                && AIFarmHoeRule.Judge(ripeWet, ripeDry, default, "water") == AIFarmHoeRule.Verdict.Changed;
            Program.Check(harvIgnoreWater && harvStillCatchesReal && otherModesStrict,
                $"HR9. harvest ignores ground Watered change ({harvIgnoreWater}) while still catching crop/dug changes ({harvStillCatchesReal}) and keeping other modes strict ({otherModesStrict})");
        }
    }
}
