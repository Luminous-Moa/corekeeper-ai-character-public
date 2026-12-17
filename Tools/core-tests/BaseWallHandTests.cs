// BWH: Verifies removal of Q1 line 'bw' (gather walks use unified 20-tile dig-fill in TunnelSkill).
using System;
using System.Collections.Generic;
using System.Linq;

public static class BaseWallHandTests
{
    static readonly GatherScriptParams P = GatherScriptParams.Default;

    public static void Run() { Rule(); Trip(); AskTail(); }

    static GatherRow Rem(int x, int y, int walk, int walls, int hits, int bw = -1) => new GatherRow
    {
        Kind = "dig", Key = $"dig:{x},{y}", ExKey = $"dig:{x},{y}", Progress = true, Remembered = true, HasPos = true,
        X = x, Y = y, Walk = walk, Walls = walls, Hits = hits, Dist = walk, Seen = "1분_전",
        BaseWalls = bw, BaseAnyWalls = bw < 0 ? -1 : bw + 3, BasePlanWalls = bw, BaseWallBy = bw > 0 ? $"plan{bw}.made0.mine0" : "",
    };
    static GatherRow Ctl(string kind) => new GatherRow { Kind = kind, Key = kind, ExKey = kind };
    static GatherFacts F(float now, float x, float y, int hp = 100, int pick = 400, bool above = false) => new GatherFacts
    {
        Now = now, X = x, Y = y, Hp = hp, MaxHp = 100, Hunger = 80,
        PickDur = pick, PickSpare = 0, BagEmpty = 20, HandQ2 = !above, GoalLeft = 5, FromAbove = above,
    };

    static void Rule()
    {
        var near = AIGatherHand.Q1Rule(new GatherQ1Facts { PickDur = 400, Hits = 10, Cost = 10f, HpFrac = 1f, BaseWalls = 2 }, P, false);
        var above = AIGatherHand.Q1Rule(new GatherQ1Facts { PickDur = 400, Hits = 10, Cost = 80f, HpFrac = 1f, BaseWalls = 2 }, P, true);
        var lowPick = AIGatherHand.Q1Rule(new GatherQ1Facts { PickDur = 5, Hits = 10, Cost = 10f, HpFrac = 1f, BaseWalls = 2 }, P, false);
        Program.Check(near.Yes && near.Line == "2" && above.Yes && above.Line == "C" && !lowPick.Yes && lowPick.Line == "1",
            $"BWH-rule: Q1Rule no longer rejects on BaseWalls (near {near}, above {above}, lowPick {lowPick})");
    }

    static void Trip()
    {
        var st = new GatherScriptState(401);
        var near = Rem(-90, 33, 20, 3, 6, bw: 2);
        var p = st.Decide(new List<GatherRow> { near, Ctl("wait") }, F(10f, -80f, 33f, above: true), P);
        var rec = st.TakeHandRecords().FirstOrDefault(x => x.Q == "Q1");
        Program.Check(p.Rule == "R6b-기억한대상" && st.CommitKey == near.ExKey && rec != null && rec.Ans == "yes" && rec.Line == "2",
            $"BWH-trip: remembered target with BaseWalls=2 proceeds to TunnelSkill ({p.Rule}, {rec?.Ans} {rec?.Line})");
    }

    static void AskTail()
    {
        string tail = GatherScriptState.AskTailOf();
        Program.Check(tail.Contains("캐는 도구 교체·회복") && !tail.Contains("기지 벽"),
            $"BWH-tail: AskTailOf has no base-wall clause ({tail})");
    }
}
