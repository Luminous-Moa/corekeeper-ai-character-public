// BASEPLANMOVE 기지설계 ②단계 TPC 1판 R1 (live-2-result-r1.md): the design record names the member who judged it (judge gpt → "gpt"); a slot
// whose station a move took away is free again (the next station may go there); the words of a question never show the closed '?' group;
// the ledger row of the old tile goes when an AI's object is moved (the game: AIPlacedObjectBook.Moved).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void R1()
    {
        // 2: the member who judged it
        var v = Judged(Room());
        var rg = AIBasePlanFlow.Apply(null, new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 0, Y = 0, MapHash = "h", Only = "gpt" }, v, null, Now, "", out _);
        var rc = AIBasePlanFlow.Apply(null, new JudgeJob { Kind = AIBasePlanFlow.BasePlan, BaseId = "base", X = 0, Y = 0, MapHash = "h" }, Judged(Room()), null, Now, "", out _);
        var farmRec = new BasePlanRecord();
        AIBasePlanFlow.ApplyFarm(farmRec, new FarmPlanVerdict { Result = FarmPlanVerdict.Kind.Accept, Why = "t" }, "h", Now, null, null, "gemini");
        Program.Check(rg.By == "gpt" && rc.By == AIBasePlanFlow.BasePlan.Members[0] && farmRec.Farm?.By == "gemini",
            $"BASEPLANMOVE R1 (결함 후보 2): the record names the member who judged it (judge gpt → {rg.By}; the kind's first member otherwise → {rc.By}; the farm plan too → {farmRec.Farm?.By})");

        // 3: a slot whose station was moved away is free again
        var r = new BasePlanRecord();
        r.Slots.Add(new BasePlanSlot { Id = "s1", Item = "station", X = 3, Y = 0, State = BasePlanSlot.Placed, Seen = "Furnace", PlacedBy = "Gemini" });
        r.Slots.Add(new BasePlanSlot { Id = "s2", Item = "station", X = -6, Y = 3 });
        var m = new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, Owner = "ai", Origin = "ai", State = "carry", Phase = "place", To = "s2" };
        r.Moves.Add(m);
        AIBasePlanMove.Placed(r, m, Now);
        var s1 = r.Slots[0];
        Program.Check(s1.State == BasePlanSlot.Free && s1.Seen == "" && s1.PlacedBy == "" && r.Slots[1].State == BasePlanSlot.Placed,
            "BASEPLANMOVE R1 (결함 후보 3): the design slot a move took its station from is free again (the next station may go there)");

        // 4: no '?' in the words
        var q = new BasePlanRecord();
        var z = new BasePlanZone { Id = "craft", Kind = "craft" }; z.Rects.Add((-9, 2, -2, 7)); q.Zones.Add(z);
        q.Slots.Add(new BasePlanSlot { Id = "s2", Item = "station", X = -6, Y = 3 }); q.Slots.Add(new BasePlanSlot { Id = "s3", Item = "chest", X = -5, Y = 4, Pair = "s2", Use = "?" });
        var qm = new BasePlanMove { Id = "m1", Item = "Furnace", ToZone = "craft", To = "s2" };
        string t = AIBasePlanAsk.Target(q, qm);
        Program.Check(!t.Contains("?") && t.StartsWith("제작 구역"), $"BASEPLANMOVE R1 (결함 후보 4): a chest slot beside the target whose group is not known yet is said in words ({t})");

        // 5: the game drops the old tile's ledger row when a move takes its object off it (AIBaseTidyRun.Off; its places: FACILITYLEDGER N3)
        string run = Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseTidyRun.cs")).Replace("\r\n", "\n"), @"//[^\n]*", "");
        int placed = run.IndexOf("AIBasePlanMove.Placed(rec, m, unix);", StringComparison.Ordinal), picked = run.IndexOf("AIBasePlanMove.Picked(m, Me, unix); _pickedAt = now;", StringComparison.Ordinal);
        Program.Check(picked > 0 && placed > picked && run.LastIndexOf("AIBaseTidyRun.Off(m);", picked, StringComparison.Ordinal) > 0,
            "BASEPLANMOVE R1 (결함 후보 5): struck for the move, the old tile's ledger row goes at once (not at the next map read)");
    }
}
