// AIErrandLook — 보관 지목 상자 못 본 땅 (2026-11-27, unseen-trip.md, 사용자 결정 ㄱ안): a store naming one chest whose walk to it
// failed with unseen ground on the target's side goes to look first, as the explore walk does, and tries the walk again.
// The trip (AITunnel) takes a gate in the window only when it is 4+ tiles closer to the target and has unseen ground beside it;
// with none it fails at once, although unseen ground lies right beside (bu02: Gemini, sent far by tp, never saw the base side; the
// chest (-87,55) is one Claude walked to and placed). Explore picks any known tile that would show new ground — so this does:
// a reachable tile in view with new ground to see, the one nearest the target first (it need not be closer than here), never one
// looked from already. At most MaxLooks per errand; a look that showed no new ground ends it. The trip itself is not changed.
using System;
using System.Collections.Generic;

public static class AIErrandLook
{
    public const int MaxLooks = 3;
    public const int NearMe = 3;        // a tile this close to where I stand shows little more: not picked
    public const int NearLooked = 3;    // nor one this close to a tile looked from already
    public const string UnseenWords = "아직 못 본 땅";   // AIWindowLeg.BlockWords: the target's side is unseen ground

    // review-bu02fix 중요 2: unseen ground on the way is said in other words on the trip's other paths (AITunnel FinishSearch: crossfill,
    // the plain path and walk-only "아직 못 본 곳을 지나야 함", the shared search "미관측 경계 N칸") — each is a failure through unseen ground
    public static readonly string[] UnseenFailWords = { UnseenWords, "아직 못 본 곳", "미관측 경계" };
    public static bool UnseenFail(string why)
    {
        if (string.IsNullOrEmpty(why)) return false;
        foreach (var w in UnseenFailWords) if (why.Contains(w)) return true;
        return false;
    }

    // what a failed walk to the chest does next: look (true) or end (false; stop: why the looks stopped, "" when none was made).
    // The first look needs a store errand to the chest the goal names and a failure through unseen ground (UnseenFail); once looking
    // (review-bu02fix 중요 2) a walk tried again goes on looking whatever words it failed with, while looks are left and the last
    // look showed new ground
    public static bool Next(string mode, bool goalNamesThisChest, string failWhy, int looks, bool lastSawNew, out string stop)
    {
        stop = "";
        if (mode != "errand_store" || !goalNamesThisChest || failWhy == null) return false;
        if (looks <= 0) return UnseenFail(failWhy);
        if (looks >= MaxLooks) { stop = StopMax; return false; }
        if (!lastSawNew) { stop = StopNoNew; return false; }
        return true;
    }
    public static bool Wants(string mode, bool goalNamesThisChest, string failWhy, int looks, bool lastSawNew)
        => Next(mode, goalNamesThisChest, failWhy, looks, lastSawNew, out _);

    // the tile to look from: reachable (in view, on foot), new ground to see from it (novelty > 0), not beside me nor beside a tile
    // looked from already; the nearest to the target first, then the most new ground. null: none
    public static (int x, int y)? Pick(IEnumerable<(int x, int y, int novelty)> reach, (int x, int y) me, (int x, int y) target, IList<(int x, int y)> looked)
    {
        (int x, int y)? best = null; double bd = double.MaxValue; int bn = -1;
        foreach (var r in reach)
        {
            if (r.novelty <= 0 || Cheb(r.x, r.y, me.x, me.y) < NearMe) continue;
            bool near = false;
            if (looked != null) foreach (var l in looked) if (Cheb(r.x, r.y, l.x, l.y) < NearLooked) { near = true; break; }
            if (near) continue;
            double d = Math.Sqrt((double)(r.x - target.x) * (r.x - target.x) + (double)(r.y - target.y) * (r.y - target.y));
            if (d < bd - 1e-9 || Math.Abs(d - bd) <= 1e-9 && r.novelty > bn) { best = (r.x, r.y); bd = d; bn = r.novelty; }
        }
        return best;
    }

    public static bool SawNew(int seenBefore, int seenNow) => seenNow > seenBefore;
    // review-bu02fix 사소 1: the walk tried again after a look is planned afresh (not the decision's cached 'no way').
    // review-bu02fix-2 사소 A: once per look — the flag a look sets is spent by the first plan after it; later replans (the chest
    // dropping out of view on the way) go by the cache as before, not a full search each time
    public static bool TakeFresh(ref bool pending) { bool f = pending; pending = false; return f; }

    public const string StopNone = "더 볼 칸 없음", StopNoNew = "새로 본 땅 없음", StopCut = "보러 가는 중 끊김";
    public static string StopMax => $"최대 {MaxLooks}번";

    // what the failed walk's words get: how many looks were made and why they stopped ("" when none was wanted)
    public static string Words(int looks, string stop)
    {
        if (looks <= 0) return string.IsNullOrEmpty(stop) ? "" : "목표 쪽 보러 갈 칸 없음";
        return $"목표 쪽 보러 {looks}번 감" + (string.IsNullOrEmpty(stop) ? "" : $" · {stop}");
    }
    // the words put right after the walk's head ("기억한 상자 chest:x,y로 가지 못함"), before its why: the blocked words keep only the
    // first AICraftScript NamedNoteChars of a failure, and the why after the head is long
    public static string WithWords(string why, int looks, string stop)
    {
        string w = Words(looks, stop);
        if (w == "" || why == null) return why;
        int i = why.IndexOf(": ", StringComparison.Ordinal);
        return i > 0 ? why.Substring(0, i) + $"({w})" + why.Substring(i) : why + $" ({w})";
    }

    static int Cheb(int ax, int ay, int bx, int by) => Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));
}
