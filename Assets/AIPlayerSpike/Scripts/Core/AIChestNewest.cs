// C5 상자 기억 (base14b 실기 L1b t=2302~2338, work/2026-11/2026-11-14-C5상자기억/fix.md). Unity-free (core-tests C5M).
// Claude stored CopperBar 3 in chest:-80,37 at t=2304.2 (its opening: "든 것 Mushroom 6, CopperBar 3"); Gemini had opened that chest
// last at t=2273.3 (Mushroom 6). Beside the base the walk read the chests live (the share walk drew 'CopperBar 1 near' for the craft);
// 30 tiles away at t=2337.9 the craft step counted Gemini's own memory of the chests beside the workbench — 0 — so the ① rules blocked
// '재료 부족: CopperBar 1/2(가방 1, 제작대 곁 상자 0)' and C5 found 'no way to fill' (its walk read the same memory). The recipe button
// takes from every chest within 10 tiles of the station whoever filled it, so what a station out of view will find beside it is the
// latest opening any member made of those chests: mine, or the shared board's row (AIShare.Board.Chests: the latest opening wins)
// when another member opened it after me. Only the count beside a station reads it (the button reads the chest live when there);
// a take out of a chest still goes by the taker's own memory (its errand lists what that memory holds).
public static class ChestNewest
{
    // the board's row is the newer opening of that chest (my openedUnix is in seconds, 0 = never opened; the board's in ms)
    public static bool BoardNewer(long myOpenedUnix, bool boardOpened, long boardOpenedMs)
        => boardOpened && boardOpenedMs > 0 && boardOpenedMs > (myOpenedUnix > 0 ? myOpenedUnix * 1000L : 0L);

    // what of one item is counted in that chest: the newer opening's count. known false: neither I nor the board ever saw inside it.
    public static int Count(long myOpenedUnix, int mine, bool boardOpened, long boardOpenedMs, int board, out bool known, out bool fromBoard)
    {
        fromBoard = BoardNewer(myOpenedUnix, boardOpened, boardOpenedMs);
        known = fromBoard || myOpenedUnix > 0;
        if (!known) return 0;
        return System.Math.Max(0, fromBoard ? board : mine);
    }
}
