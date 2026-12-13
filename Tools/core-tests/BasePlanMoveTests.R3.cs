// BASEPLANMOVE 기지설계 ②단계 TPC 재실기 R3 (live-2-result-r3.md): a put back that cannot even start (its own tile walled) goes to the nearest
// free base tile once, then held and told once — never the 1 · 3 · 10 min ladder; a target that cannot be started goes to the put back;
// '옮기기 취소' takes back the yes and the release of the cancelled moves' objects only.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static partial class BasePlanMoveTests
{
    static void R3()
    {
        // B3: the cancel takes back only the cancelled moves' objects
        var r = new BasePlanRecord();
        r.Moves.Add(new BasePlanMove { Id = "m1", Item = "Furnace", EntX = 3, EntY = 0, Owner = "unknown", State = "ok", OkUnix = Now });
        r.AskedObjects.Add(new AskedObject { X = 3, Y = 0, Item = "Furnace", Answer = "ok", HasTarget = true, TX = 1, TY = 1 });
        r.AskedObjects.Add(new AskedObject { X = 9, Y = 9, Item = "CookingPot", Answer = "free" });
        r.AskedObjects.Add(new AskedObject { X = 7, Y = 7, Item = "Anvil", Answer = "ok", HasTarget = true, TX = 2, TY = 2 });
        AIBasePlanMove.Cancel(r, Now + 5);
        Program.Check(r.AskedObjects[0].Answer == "no" && r.AskedObjects[1].Answer == "free" && r.AskedObjects[2].Answer == "ok",
            $"BASEPLANMOVE R3 B3: '옮기기 취소' takes back the cancelled move's yes only — another object's release and yes stay ({string.Join(",", r.AskedObjects.Select(o => o.Item + ":" + o.Answer))})");

        // A9: the game's lines — a start failure of the put back goes to the nearest free tile and then held (not the ladder); a wall is no
        // passing entity (no 1 s tries); a target that does not start goes to the put back
        string run = Regex.Replace(File.ReadAllText(Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", "AIBaseTidyRun.cs")).Replace("\r\n", "\n"), @"//[^\n]*", "");
        int sp = run.IndexOf("bool StartPlace(World server, Entity player, float now, bool restore)", StringComparison.Ordinal);
        int end = run.IndexOf("_ph = restore ? Ph.Restore : Ph.Place;", sp, StringComparison.Ordinal);
        string fail = sp > 0 && end > sp ? run.Substring(sp, end - sp) : "";
        Program.Check(fail.Contains("!wall &&") && fail.Contains("if (!restore)") && fail.Contains("return StartPlace(server, player, now, true);") && fail.Contains("RestoreFailed(server, player, now, rec, m, why, place);")
                      && !fail.Contains("AIBaseTidyRun.Retried("),
            "BASEPLANMOVE R3 A9 (game): a place that does not start — the target → the put back; the put back → the nearest free tile, then held (told once), never the retry ladder; a wall gets no 1 s tries");
    }
}
