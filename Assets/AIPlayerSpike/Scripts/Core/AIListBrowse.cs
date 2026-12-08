using System;
using System.Collections.Generic;

// 3차 실기 t1415-1479 (D, C): the facts a re-plan request and a list stall report carry, so the upper LLM never gets an
// empty reason (보고 #22~#25: "행동 판단기가 재계획 요청:  /  / "). Facts only.
public static class AIStallText
{
    // observation: the goal's completion / blocked facts (may be blank); goalWays: the goal targets that can be offered in
    // words (never blank); blocked: the "갈 수 없는 대상" facts (" / "-joined targets); lastLook: the last look into the gather/move
    // list. The gear is not in these facts: the same report carries it once, in me.gear.
    // The stall sentence (AIGoals.CheckAfterBuild: NoProgressHead … {blocked}{SkippedLabel}{skipped}) carries the blocked targets and
    // the left-out candidates inside one observation part: they are taken out of it as items (their " / " and "; " are no part
    // boundary) and said in its place. Over MaxChars whole items go, never cut inside, each said: the last look ("… 생략"), then
    // the left-out candidates from the last ("뺀 후보 n개 생략"), then the blocked targets from the last ("대상 n곳 생략"), then the
    // observation's parts from the last ("관측 n건 생략") — a part with a stall head keeps its head and its counted items, its other
    // words go ("(세부 생략)"); then the blocked targets and the left-out candidates come back from the first into the room left.
    // The goal ways stay. Blocked targets not in the kept observation are said on their own.
    public const int MaxChars = 1000;
    public const string NoProgressHead = "목표 진척 후보 없음.", SkippedLabel = " 지난 실패로 뺀 후보: ";
    static readonly string[] StallHeads = { NoProgressHead, "새 탐색 후보 없음." };
    const string BlockMark = "\u0001", SkipMark = "\u0002";
    // a left-out candidate's line starts with its place and ": " (WayNotes.LeftOut); a "; " piece without one belongs to the line before
    static readonly System.Text.RegularExpressions.Regex SkipHead = new System.Text.RegularExpressions.Regex(@"^[^;:()]{1,40}(?: \(-?\d+,-?\d+\))?: ");
    // the non-blank parts of a " / "-joined observation (검수 작은 것 d: "X /  / " left "X /  /")
    public static string Clean(string observation)
    {
        var parts = new List<string>();
        foreach (var p in (observation ?? "").Split(new[] { " / " }, StringSplitOptions.None)) { string t = p.Trim().Trim('/').Trim(); if (t != "") parts.Add(t); }
        return string.Join(" / ", parts);
    }
    // Appends skipped-candidate facts once with SkippedLabel so Facts() can budget them as discrete items.
    public static string WithSkipped(string note, string skipped)
    {
        string baseNote = (note ?? "").TrimEnd();
        if (string.IsNullOrEmpty(skipped) || baseNote.Contains(SkippedLabel)) return baseNote;
        return baseNote == "" ? $"진행 후보 없음.{SkippedLabel}{skipped}" : $"{baseNote}{SkippedLabel}{skipped}";
    }
    public static string Facts(string observation, string goalWays, string blocked, string lastLook)
    {
        string raw = observation ?? "", ways = string.IsNullOrWhiteSpace(goalWays) ? "목표 대상 정보 없음" : goalWays.Trim();
        var blocks = new List<string>();
        string bt = (blocked ?? "").Trim();
        foreach (var b in bt.Split(new[] { " / " }, StringSplitOptions.None)) { string t = b.Trim(); if (t != "") blocks.Add(t); }
        // the blocked targets inside the observation: their place marked
        int bAt = bt == "" ? -1 : raw.IndexOf(bt, StringComparison.Ordinal);
        if (bAt >= 0) raw = raw.Substring(0, bAt) + BlockMark + raw.Substring(bAt + bt.Length);
        // the left-out candidates: after the label, to the end of the stall sentence (the observation's next " / ")
        var skips = new List<string>();
        int kAt = raw.IndexOf(SkippedLabel, StringComparison.Ordinal);
        if (kAt >= 0)
        {
            int from = kAt + SkippedLabel.Length, end = raw.IndexOf(" / ", from, StringComparison.Ordinal); if (end < 0) end = raw.Length;
            foreach (var p in raw.Substring(from, end - from).Split(new[] { "; " }, StringSplitOptions.None))
            {
                string t = p.Trim(); if (t == "") continue;
                if (skips.Count == 0 || SkipHead.IsMatch(t)) skips.Add(t); else skips[skips.Count - 1] += "; " + t;
            }
            if (skips.Count > 0) raw = raw.Substring(0, kAt) + " " + SkipMark + raw.Substring(end);
        }
        string obs = Clean(raw);
        var obsParts = obs == "" ? new List<string>() : new List<string>(obs.Split(new[] { " / " }, StringSplitOptions.None));
        var heads = new string[obsParts.Count]; var gone = new bool[obsParts.Count]; var bare = new bool[obsParts.Count];
        for (int i = 0; i < obsParts.Count; i++) foreach (var h in StallHeads) if (obsParts[i].StartsWith(h, StringComparison.Ordinal)) heads[i] = h;
        string look = string.IsNullOrWhiteSpace(lastLook) ? "" : "최근 채집·이동 목록 살펴보기: " + lastLook.Trim();
        bool lookGone = false;
        int bn = blocks.Count, kn = skips.Count;
        string BlockItems() => bn == 0 ? $"갈 수 없는 대상 {blocks.Count}곳 생략" : string.Join(" / ", blocks.GetRange(0, bn)) + (bn < blocks.Count ? $" / 대상 {blocks.Count - bn}곳 생략" : "");
        string SkipItems() => kn == 0 ? $"지난 실패로 뺀 후보 {skips.Count}개 생략" : SkippedLabel.Trim() + " " + string.Join("; ", skips.GetRange(0, kn)) + (kn < skips.Count ? $"; 뺀 후보 {skips.Count - kn}개 생략" : "");
        string Part(int i)
        {
            string p = bare[i] ? heads[i] + " (세부 생략)" + (obsParts[i].Contains(BlockMark) ? " " + BlockMark : "") + (obsParts[i].Contains(SkipMark) ? " " + SkipMark : "") : obsParts[i];
            return p.Replace(BlockMark, BlockItems()).Replace(SkipMark, SkipItems());
        }
        bool Kept(string mark) { for (int i = 0; i < obsParts.Count; i++) if (!gone[i] && obsParts[i].Contains(mark)) return true; return false; }
        string Text()
        {
            var parts = new List<string>(); var kept = new List<string>(); int dropped = 0;
            for (int i = 0; i < obsParts.Count; i++) if (gone[i]) dropped++; else kept.Add(Part(i));
            if (dropped > 0) kept.Add($"관측 {dropped}건 생략");
            if (kept.Count > 0) parts.Add(string.Join(" / ", kept));
            parts.Add(ways);
            if (blocks.Count > 0 && !Kept(BlockMark)) parts.Add(bn > 0 ? "갈 수 없는 대상: " + BlockItems() : BlockItems());
            if (skips.Count > 0 && !Kept(SkipMark)) parts.Add(SkipItems());
            if (look != "") parts.Add(lookGone ? "최근 채집·이동 목록 살펴보기 생략" : look);
            return string.Join("; ", parts);
        }
        string all = Text();
        if (all.Length > MaxChars && look != "") { lookGone = true; all = Text(); }
        while (all.Length > MaxChars && kn > 0) { kn--; all = Text(); }
        while (all.Length > MaxChars && bn > 0) { bn--; all = Text(); }
        for (int i = obsParts.Count - 1; i >= 0 && all.Length > MaxChars; i--)
        {
            if (heads[i] != null) { if (obsParts[i].Substring(heads[i].Length).Replace(BlockMark, "").Replace(SkipMark, "").Trim() != "") bare[i] = true; else continue; }
            else gone[i] = true;
            all = Text();
        }
        // the room the observation's words left: the blocked targets, then the left-out candidates, back from the first while they fit
        while (bn < blocks.Count) { bn++; string t = Text(); if (t.Length > MaxChars) { bn--; break; } all = t; }
        while (kn < skips.Count) { kn++; string t = Text(); if (t.Length > MaxChars) { kn--; break; } all = t; }
        return all;
    }
    // a step script's re-plan request's " / "-joined targets ("갈 수 없는 대상" · "갈 수 없는 곳") within maxChars: whole targets from
    // the first, the rest counted (" 외 n곳"); the first is always said
    public const int TargetsChars = 300;
    public static string Targets(string joined, int maxChars = TargetsChars)
    {
        var l = new List<string>();
        foreach (var p in (joined ?? "").Split(new[] { " / " }, StringSplitOptions.None)) { string t = p.Trim(); if (t != "") l.Add(t); }
        string S(int n) => string.Join(" / ", l.GetRange(0, n)) + (n < l.Count ? $" 외 {l.Count - n}곳" : "");
        int shown = l.Count; while (shown > 1 && S(shown).Length > maxChars) shown--;
        return S(shown);
    }
    public static string Replan(string observation, string goalWays, string blocked, string lastLook)
        => "행동 판단기가 재계획 요청: " + Facts(observation, goalWays, blocked, lastLook);
    public static string ListStall(int closes, string goalWays, string blocked, string lastLook)
        => $"채집·이동 목록을 몸 행동 없이 {closes}번 열고 고른 것 없이 닫음(같은 목표). 목록 내용이 바뀔 때까지(새 목표 길, {ListBrowseMemory.HoldMoveTiles}칸 넘게 이동, 장비·채굴 피해 변화, 목표 변경) 목록 펼치기를 내지 않음: " + Facts("", goalWays, blocked, lastLook);
    // the goal targets that can be offered, per goal item with its word (검수 고칠 것 5: never another item's ways under the goal
    // item's name): direct choices, those inside the list, known dead ends left out
    // a goal with no item to gather (a farm, craft or life goal): said so, never as "the goal has no item"
    public const string NoGoalItems = "이 목표에는 모을 품목이 없음(채집 목표가 아님)";
    public static string GoalWays(IList<(string item, string role, int direct, int inList, int deadEnds)> items)
    {
        if (items == null || items.Count == 0) return NoGoalItems;
        var parts = new List<string>();
        foreach (var x in items)
            parts.Add($"{x.item}({x.role}): 바로 고를 수 있는 선택지 {x.direct}개, 채집·이동 목록 안 {x.inList}곳{(x.deadEnds > 0 ? $"(길 없음으로 확인된 {x.deadEnds}곳 뺌)" : "")}");
        return "목표 길 " + string.Join("; ", parts);
    }
}

// N3 (2026-11-09 재실기): what the last look into a choice list saw, for every list the action model opens and closes —
// the gather/move list (D15, ExpeditionBrowseMemory), the bag menu (t934.9-940.3 root:enter <-> categories:cancel 20 times,
// t1001.7-1006.4 14 times) and the life list (t1319.4-1328.6 open -> branch:inventory -> close 31 times).
// A list closed without choosing anything whose contents have not changed in a meaningful way is not offered again for
// HoldSeconds (the same look gives the same nothing); after that, and as soon as they changed, its "open" choice says
// what the last look saw: "최근 N초 전에 펼쳐 봄: … — 고른 것 없이 닫음".
//
// Meaningful change (the signature): the KINDS the list would show, never their counts. Each list gives the kinds of its
// own contents (gather/move list: branch and item/route kind; bag menu: carried item kinds, own chests, presets; life
// list: carried item kinds and own chests, under the same goal). Why kinds and not counts: the 재실기 loop at t1222-1230
// reopened the gather list 2 s after closing it because a short step changed how many dirt walls were visible
// (WallDirtBlock 34 -> 29); the look would show the same kinds and the model chose nothing from them before. A new kind
// (an ore seen, an item picked up, a chest placed) or a lost one is something the look did not see, so it is offered at
// once. Each list resets its memory on a goal change (a new goal is a new reason to look).
// F1 (독립 검수 2026-11-09): a held "open" is still built (marked held, with the note); the build drops it only while the
// goal rule allows (HoldApplies: no goal, or the list holds no goal way and another choice moves the goal).
public class ListBrowseMemory
{
    public const float HoldSeconds = 30f;
    public const int ChangeWords = 4;   // kinds named per side in the "그 뒤 바뀜" note
    private readonly string emptyLook;
    private float openedAt = -1f, closedAt = -1f;
    private bool used, closedEmpty;
    private string catalog = "";
    private readonly List<string> seen = new List<string>();
    public ListBrowseMemory(string emptyLook = "첫 단계만 보고 더 들어가지 않음") { this.emptyLook = emptyLook; }
    public bool IsOpen => openedAt >= 0f;
    // 3차 실기 t1415-1479 (C): looks closed with nothing chosen in a row, with no body action between them (any chosen action
    // resets it, BodyAction). At RepeatLimit the list is held whatever the goal rule says (ListBrowseMemory users decide).
    public const int RepeatLimit = 3;
    public int EmptyCloses { get; private set; }
    // 가방상자 실기4 결함 4: every empty look ever counted (a body action does not start it over) — MenuRepeatHold counts the
    // looks of one hold with it
    public int EmptyTotal { get; private set; }
    private void CountEmpty() { EmptyCloses++; EmptyTotal++; }
    public bool Repeated => EmptyCloses >= RepeatLimit;
    public void BodyAction() { EmptyCloses = 0; }
    // 검수 반영: a hold made at RepeatLimit is released by the runtime when the content changes (not by any action); the count
    // starts over then. HoldMoveTiles: how far the body moves before the list counts as changed.
    public const float HoldMoveTiles = 6f;
    public void ResetRepeat() { EmptyCloses = 0; NavsWithoutLeaf = 0; atEmpty = false; }
    // 재실기 고칠 것 1: a step with nothing to choose, entered and left without closing, counts as an empty look; and a list
    // walked MaxNavsWithoutLeaf times without choosing a leaf is closed by the program (an empty look too)
    public const int MaxNavsWithoutLeaf = 6;
    public int NavsWithoutLeaf { get; private set; }
    private bool atEmpty;
    public void SawEmptyStep() { if (IsOpen) atEmpty = true; }
    // a navigation inside the open list (not open / close) to the step 'level' (the cursor after it); true when it has reached
    // MaxNavsWithoutLeaf. A first step down into a level not yet seen in this look does not count (a large list needs about
    // eight steps down: branch, item, six halvings), nor does one step back; going to the root or down again into a level seen
    // before does.
    private readonly HashSet<string> levels = new HashSet<string>(StringComparer.Ordinal);
    public bool Navigated(string level, bool down, bool back = false)
    {
        if (!IsOpen) return false;
        if (atEmpty) { CountEmpty(); atEmpty = false; }
        if (down && levels.Add(level ?? "")) return false;
        if (back) return false;   // one step up after looking (range by range) is browsing; going to the root or down again into a seen level is not
        return ++NavsWithoutLeaf >= MaxNavsWithoutLeaf;
    }
    // 검수 작은 것 c: a list closed by the program (goal cleared, /ai stop): not a look closed by the model, nothing counted
    public void Discard() { if (IsOpen) { openedAt = -1f; used = false; } }
    // (B) whether the look showed the goal's own way (a goal row or goal leaves), and the goal ways when it was opened
    private bool goalSeen;
    private string goalSig = "";
    public void SawGoal() { if (IsOpen) goalSeen = true; }
    public void NoteGoalWays(string signature) { if (IsOpen) goalSig = signature ?? ""; }
    // the last look showed the goal's way, nothing was chosen, and the goal ways are the same since: the list holds no
    // new way to the goal (F1's "fits the goal" is false until they change)
    public bool GoalLookedAndLeft(string goalWays) => closedEmpty && goalSeen && (goalWays ?? "") == goalSig;
    // the last look in words ("" none): what it saw and that nothing was chosen
    public string LastLook(float now)
    {
        if (closedAt < 0f) return IsOpen ? "열려 있음" : "";
        string saw = seen.Count == 0 ? emptyLook : string.Join(", ", seen);
        return $"{now - closedAt:F0}초 전 {saw}{(closedEmpty ? " — 고른 것 없이 닫음" : " — 그 안에서 고름")}{(EmptyCloses > 1 ? $"(몸 행동 없이 연달아 {EmptyCloses}번)" : "")}";
    }
    // The list's contents as a comparable text: the distinct kinds, sorted ('|' separated). Counts never count.
    public static string Signature(IEnumerable<string> kinds)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        if (kinds != null) foreach (var k in kinds) if (!string.IsNullOrEmpty(k)) set.Add(k.Replace('|', '/'));
        return string.Join("|", set);
    }
    public void Opened(float now, string signature) { openedAt = now; used = false; closedEmpty = false; catalog = signature ?? ""; seen.Clear(); goalSeen = false; goalSig = ""; NavsWithoutLeaf = 0; atEmpty = false; levels.Clear(); }
    public void Saw(string what) { if (IsOpen && !string.IsNullOrEmpty(what) && !seen.Contains(what)) seen.Add(what); }
    public void Used() { if (IsOpen) { used = true; NavsWithoutLeaf = 0; atEmpty = false; } }
    public void Closed(float now)
    {
        if (!IsOpen) return;
        closedAt = now; closedEmpty = !used; openedAt = -1f; atEmpty = false;
        if (closedEmpty) CountEmpty(); else EmptyCloses = 0;
    }
    // hold: the same look closed with nothing chosen less than HoldSeconds ago (the list's "open" is a held entry; the
    // build's goal rule, HoldApplies, decides whether it stays). note: the words for the "open" choice ("" none) — also
    // while held, for an entry the goal rule keeps.
    public void ForOpen(float now, string signature, out bool hold, out string note)
    {
        hold = false; note = "";
        if (!closedEmpty || closedAt < 0f) return;
        string sig = signature ?? "";
        bool same = sig == catalog;
        float ago = now - closedAt;
        hold = same && ago < HoldSeconds;
        string saw = seen.Count == 0 ? emptyLook : string.Join(", ", seen);
        note = $" 최근 {ago:F0}초 전에 펼쳐 봄: {saw} — 고른 것 없이 닫음{(same ? ", 그 뒤 내용 같음" : ", 그 뒤 바뀜(" + Change(catalog, sig) + ")")}.";
    }
    // "새로 생김 A·B; 없어짐 C" between two signatures (at most ChangeWords kinds named per side)
    public static string Change(string before, string after)
    {
        var a = new HashSet<string>(Split(before), StringComparer.Ordinal); var b = new HashSet<string>(Split(after), StringComparer.Ordinal);
        var added = new List<string>(); foreach (var k in Split(after)) if (!a.Contains(k)) added.Add(k);
        var gone = new List<string>(); foreach (var k in Split(before)) if (!b.Contains(k)) gone.Add(k);
        string Words(List<string> l) => string.Join("·", l.GetRange(0, Math.Min(ChangeWords, l.Count))) + (l.Count > ChangeWords ? $" 외 {l.Count - ChangeWords}" : "");
        var parts = new List<string>();
        if (added.Count > 0) parts.Add("새로 생김 " + Words(added));
        if (gone.Count > 0) parts.Add("없어짐 " + Words(gone));
        return parts.Count == 0 ? "내용 바뀜" : string.Join("; ", parts);
    }
    private static string[] Split(string signature) => string.IsNullOrEmpty(signature) ? new string[0] : signature.Split('|');

    // F1 (독립 검수 2026-11-09, 재실기 #506-#536): the hold must not shut the only way to the goal. Under "기지 상자에 CopperBar
    // 보관" the ways to the goal were the life list and the bag menu only; with both held, eating and exploring were left.
    // A held "open" stays (with its note, ForOpen) when its list holds a branch / choice that fits the current goal, or when
    // no other offered choice moves the current goal forward (a progress choice that is not a held entry). Without a goal
    // the hold applies (the lists are only browsing then). Nothing is reordered; the note is a fact only.
    public static bool HoldApplies(bool goal, bool listFitsGoal, bool otherGoalProgress) => !goal || !listFitsGoal && otherGoalProgress;
    // rows: every offered choice — held (a held "open" entry), fitsGoal (its list holds a goal branch / choice), progress
    // (the choice moves the current goal forward), name (for the log). keep[i] false: a held entry the hold applies to.
    // Returns what was held and what was kept despite the hold ("" no held entry).
    public static string Apply(IList<(bool held, bool fitsGoal, bool progress, string name)> rows, bool goal, out bool[] keep)
    {
        keep = new bool[rows.Count];
        bool other = false;
        foreach (var r in rows) if (r.progress && !r.held) { other = true; break; }
        var held = new List<string>(); var kept = new List<string>();
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            keep[i] = !r.held || !HoldApplies(goal, r.fitsGoal, other);
            if (!r.held) continue;
            if (keep[i]) kept.Add(r.name + (r.fitsGoal ? "(목표에 맞는 갈래 있음)" : "(다른 목표 진척 선택지 없음)"));
            else held.Add(r.name);
        }
        var parts = new List<string>();
        if (held.Count > 0) parts.Add("held " + string.Join(", ", held));
        if (kept.Count > 0) parts.Add("kept " + string.Join(", ", kept));
        return string.Join("; ", parts);
    }
}

// 가방상자 실기5 고칠 것 3 (noway t1011-1108: a corridor start that halted after 0 cells came between the bag menu's empty looks,
// so '몸 행동 없이 3번' held only at t1108.1): a chosen action starts the empty looks over only once it did something — the
// body is a tile or more from where the action was chosen, or the action ended done. Chosen and not yet shown to have done
// anything, it waits; a next choice from the same tile replaces it (nothing counted).
public sealed class BodyActionWatch
{
    // 검수 작은 것 3: the body's own place (not its rounded tile — a body near a tile's border, y = 5.52 in the live run, changed
    // tile on a 0.03 nudge): a tile or more is a distance of 1 from where the action was chosen
    private bool pending; private float x, y;
    public bool Pending => pending;
    private bool Far(float posX, float posY) { float dx = posX - x, dy = posY - y; return dx * dx + dy * dy >= 1f; }
    public void Chosen(float posX, float posY) { pending = true; x = posX; y = posY; }
    // the body is at (posX, posY) now: true once (the looks start over) when the waiting action has moved it a tile or more
    public bool Moved(float posX, float posY)
    {
        if (!pending || !Far(posX, posY)) return false;
        pending = false; return true;
    }
    // the waiting action's skill ended: true (the looks start over) when it ended done or the body is a tile or more away;
    // a failed / stopped action that went nowhere did nothing
    public bool Ended(bool done, float posX, float posY)
    {
        if (!pending) return false;
        bool did = done || Far(posX, posY);
        pending = false; return did;
    }
}

// 가방상자 실기결함 5 (2026-11-10): the bag menu and the life list had no repeat stop. The live run walked '인벤토리 → 착용
// 장비 → head 51 IronHelm → 전체 취소' 27 times and '인벤토리 → 설치물 → 핫바 8 InventoryChest → 전체 취소' again and again
// with no progress choice anywhere (the held-entry rule, ListBrowseMemory.Apply, drops an entry only beside another progress
// choice). As the gather / move list does (AIExpedition (C)): RepeatLimit looks closed without a choice and no body action
// between them hold the entry whatever the goal rule says, and the upper LLM hears it once per (goal, contents). The hold
// ends when the contents change, the upper LLM answered, or MaxSeconds passed (the look count starts over then).
public sealed class MenuRepeatHold
{
    public const float MaxSeconds = 120f;
    public bool Held { get; private set; }
    private string sig = "", reportedKey;
    private float at;
    private bool answered;
    // at the entry build: held = the entry is not offered now; returns the upper report text once when the hold begins
    public string Check(ListBrowseMemory m, string sigNow, float now, int goalRevision, string listName, out bool held)
    {
        held = false;
        if (Held)
        {
            string release = (sigNow ?? "") != sig ? "내용 바뀜" : answered ? "위쪽 답" : now - at > MaxSeconds ? MaxSeconds.ToString("F0") + "초 지남" : null;
            if (release == null) { held = true; return null; }
            Held = false; answered = false; m?.ResetRepeat(); LastRelease = release; return null;
        }
        if (m == null || !m.Repeated) return null;
        Held = held = true; sig = sigNow ?? ""; at = now; answered = false; heldFrom = m.EmptyTotal - m.EmptyCloses;
        string key = goalRevision + "|" + sig;
        if (key == reportedKey) return null;
        reportedKey = key;
        return Text(listName, m.EmptyCloses, m.LastLook(now));
    }
    public string LastRelease { get; private set; } = "";
    // 가방상자 실기4 결함 4 (walled t1153.6-1196.7: one explore between the looks set EmptyCloses to 0, so the entry withheld after
    // KeptLoops was kept again for the rest of the hold): the empty looks of this hold — those that began it and every one
    // since, whatever body action came between (0 while not held)
    private int heldFrom;
    public int HeldLooks(ListBrowseMemory m) => Held && m != null ? m.EmptyTotal - heldFrom : 0;
    public void Answered() { if (Held) answered = true; }
    public static string Text(string listName, int closes, string lastLook)
        => $"{listName} — 몸 행동 없이 {closes}번 열고 고른 것 없이 닫음(마지막: {lastLook}). 내용이 바뀌거나 위쪽 답이 오거나 {MaxSeconds:F0}초가 지날 때까지 {listName} 입구를 내지 않음";
    // 가방상자 실기2 [6] (live t390.7: the bag menu, the hold goal's only way, was taken away for 120 s with the upper LLM off):
    // a list that holds the current goal's way keeps its entry under the hold, marked held (the build drops it only beside
    // another goal progress choice, ListBrowseMemory.Apply); the entry and the report say why.
    public static string KeptNote(int closes, string lastLook)
        => $" · 몸 행동 없이 {closes}번 열고 고른 것 없이 닫음(마지막: {lastLook}) — 목표로 가는 길이라 입구를 남김";
    // 가방상자 실기3 결함 4 (S8c: one take errand failed the same way 173 times): an execution chosen from a list that fails for the
    // same reason FailRepeatReport times in a row goes to the upper LLM once (action_replan)
    public const int FailRepeatReport = 2;
    // what: the chosen execution in words (AILifeWords.Run); why: the same reason by its short words (the full reason is in the same
    // report's life_observation and recent_failures, not repeated here); listClosed: the list is closed now
    public static string FailText(string what, int times, string why, bool listClosed = true)
        => $"생활 목록에서 고른 {what}가 같은 이유({why})로 {times}번 연달아 실패함. 자세한 이유와 안 된 대상은 같은 보고의 life_observation(실패 이유)과 recent_failures에 있음. 지금 생활 목록은 {(listClosed ? "닫혀 있음" : "열려 있음")}(목표는 그대로)";
    // 검수 2 고칠 것 2: a list kept on the goal's way (KeptNote) stays kept for this many empty looks in a row at most; then the
    // hold's own rule applies (the entry withheld)
    public const int KeptLoops = 2 * ListBrowseMemory.RepeatLimit;
    // 가방상자 실기4 검수 1 작은 것 1: the kept entry withheld — heldLooks counts the looks of the hold whatever body action came
    // between them, so the words do not say '몸 행동 없이'
    public static string KeptEndText(string listName, int heldLooks, string lastLook)
        => $"{listName} — 목표로 가는 길이라 입구를 남긴 동안 {heldLooks}번 열고 고른 것 없이 닫음(사이의 몸 행동과 상관없이 셈; 마지막: {lastLook}). 내용이 바뀌거나 위쪽 답이 오거나 {MaxSeconds:F0}초가 지날 때까지 {listName} 입구를 내지 않음";
    public static string KeptReport(string listName, int closes, string lastLook)
        => $"{listName} — 몸 행동 없이 {closes}번 열고 고른 것 없이 닫음(마지막: {lastLook}). 현재 목표로 가는 길이 이 안에 있어 입구는 남김(다른 목표 진척 선택지가 있으면 빠짐)";
}

// The reports a list makes for the upper LLM (a repeat hold, an empty farm step, a repeated failure), kept until they are sent
// together (AIExpedition.ChoicesSent): one written after another in the same build is never lost. Empty texts are not kept,
// the same text once, at most Max (the oldest goes first).
public sealed class PendingReports
{
    public const int Max = 4;
    private readonly List<string> items = new List<string>();
    public int Count => items.Count;
    public void Add(string text)
    {
        if (string.IsNullOrEmpty(text) || items.Contains(text)) return;
        if (items.Count >= Max) items.RemoveAt(0);
        items.Add(text);
    }
    public List<string> TakeAll() { var all = new List<string>(items); items.Clear(); return all; }
}

// farmdefect 1 (2026-11-16, base14g L8-1: plant with no empty plot t=4402, water with no dry crop t=4858, harvest with the
// next ripe 101 s away t=4805-4910, harvest count 6 over 2 tiles t=4426 — each about 15 SENDs walking the life list three
// times before the repeat hold said it to the upper LLM): a farm step with nothing to do now and no direct choice (key: its
// facts without counts that tick, "" none) goes to the upper LLM once per key, and — when its facts hold (hold: Core
// AIFarmPlotOrder.EmptyHolds, review M1) — holds the life list's "open" at once. The hold ends when the key changes (the
// step has work again, other facts) or after MaxSeconds (then the list is offered again under its own rules). An upper
// answer does not end it (the facts are the same; the menu repeat hold's answer rule, MenuRepeatHold, is not changed here
// — HEAD 2026-11-16). Review L1: the same key is not reported again within MaxSeconds of its report, also when it was ""
// for a while between (a walk off the field and back).
public sealed class EmptyStepHold
{
    public const float MaxSeconds = MenuRepeatHold.MaxSeconds;
    private string key = "";
    private float since;
    // re-review R3: every key reported in the last MaxSeconds (a key flipping A -> B -> A at the view's edge reports once each)
    private readonly Dictionary<string, float> reported = new Dictionary<string, float>(StringComparer.Ordinal);
    public bool Held { get; private set; }
    // keyNow: this build's empty-step key ("" none); hold: whether these facts hold the "open"; returns whether the "open"
    // is held now; report = the text to send once
    public bool Check(string keyNow, string text, float now, out string report, bool hold = true)
    {
        report = null;
        keyNow = keyNow ?? "";
        if (keyNow == "") { key = ""; Held = false; return false; }
        // a report at the start of an episode only, and not for a key reported less than MaxSeconds ago (L1, R3)
        if (keyNow != key)
        {
            key = keyNow; since = now;
            if (!reported.TryGetValue(keyNow, out float at) || now - at > MaxSeconds)
            {
                if (reported.Count >= 16) { var old = new List<string>(); foreach (var kv in reported) if (now - kv.Value > MaxSeconds) old.Add(kv.Key); foreach (var k in old) reported.Remove(k); }
                reported[keyNow] = now; report = Text(text, hold);
            }
        }
        Held = hold && now - since <= MaxSeconds;
        return Held;
    }
    public const string Head = "농사 단계에 지금 할 칸이 없음";
    /// <summary>A stall report sent while a farm step has nothing to do now (emptyKey not ""): it carries the step's own reason (Text) every
    /// time — the empty fact itself is reported once per episode, and a repeat-hold report of the same step would go without it.</summary>
    public static string WithReason(string report, string emptyKey, string emptyText, bool hold)
        => report == null || string.IsNullOrEmpty(emptyKey) || report.Contains(Head) ? report : report + " — " + Text(emptyText, hold);
    public static string Text(string facts, bool hold = true)
        => $"{Head}(바로 고를 실행 없음): {facts}. " + (hold ? $"행동 판단기에 생활 목록 열기를 내지 않음(이 사실이 바뀌거나 {MaxSeconds:F0}초가 지나면 다시 냄)" : "행동 판단기에 생활 목록 열기는 그대로 냄(행동 판단기가 고칠 수 있는 일)");
}

// 가방상자 실기3 결함 7 (walled t1743-1863: 242 builds in 2 minutes inside the bag menu, each a full preparation — 9.2 plans, 5.2
// unsliced, 242/242 over 40 ms, 405 hitches): while the bag menu is open the tree-only rule drops every choice the preparation
// makes (the goal's craft / chest / station work, the base edge), so a decision build reuses the last full preparation of the
// same goal (its wanted items, chest needs and preparation note) instead of preparing again; a build that reused it and ends
// with the menu closed (a goal change closed it meanwhile) is made again in full, so no stale preparation stands behind a
// closed menu.
public static class MenuPrep
{
    // 검수 2 작은 것 6: a combat build (combatPrep: the non-combat preparation skipped) prepares as a combat build does (needs start empty)
    public static bool Reuse(bool bagMenuActive, bool prefetch, bool sameGoalPrepared, bool combatPrep) => bagMenuActive && !prefetch && sameGoalPrepared && !combatPrep;
    public static bool RebuildAfter(bool reused, bool bagMenuActiveNow) => reused && !bagMenuActiveNow;
}
