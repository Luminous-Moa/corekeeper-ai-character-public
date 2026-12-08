// WalkFailWords — a failure reason with a walk's no-way facts kept beside it as structure (AISkill.Walk). The reason is what the model
// reads; Key is the same reason with the walk's words as the walk's stable key (AINoWay KeyWords: the failure keys — the repeat check,
// the failure report's groups, the candidate failure memory — compare it), Head with the walk's head (what was met: the short repeat
// words and the candidate failure memory show it). A step's end carried up into its parent's reason keeps its key and head. The
// parts are put together where the reason is made; nothing is looked for inside a reason (Holds only compares its start with the
// reason the parts were made for). The navigator's failure (NavFail) and its no-way facts (NoWay) ride along as values for the
// walk's end value (WalkEnd). Unity-free (core-tests WK, WE).
using System;

public sealed class WalkFailWords
{
    public string Reason, Key, Head;
    public NavFail NavFail; public NoWayFacts NoWay;
    // lead + the walk's words + tail; key / head with the walk's key / head in their place (walkKey null: no no-way facts — none kept)
    public static WalkFailWords Of(string lead, string walkWords, string walkKey, string walkHead, string tail = "", NavFail nav = NavFail.None, NoWayFacts noWay = null)
    {
        lead = lead ?? ""; tail = tail ?? "";
        var w = new WalkFailWords { Reason = lead + walkWords + tail, NavFail = nav, NoWay = noWay };
        if (walkKey != null) { w.Key = lead + walkKey + tail; w.Head = lead + (walkHead ?? walkWords) + tail; }
        return w;
    }
    // a step's end inside its parent's reason: lead + the step's reason + tail, its key and head carried with it (none: none); the
    // navigator's values too when the words are the step's reason
    public static WalkFailWords Carry(WalkFailWords child, string childReason, string lead, string tail = "")
    {
        lead = lead ?? ""; tail = tail ?? "";
        var w = new WalkFailWords { Reason = lead + childReason + tail };
        if (child != null && child.Holds(childReason)) { w.Key = lead + child.Key + tail; w.Head = lead + child.Head + tail; }
        if (child != null && child.Owns(childReason)) { w.NavFail = child.NavFail; w.NoWay = child.NoWay; }
        return w;
    }
    // whether these words belong to reason (the reason they were made for, or it with a tail added after it, " · …")
    public bool Holds(string reason) => Key != null && Owns(reason);
    // … whether or not a key was kept
    public bool Owns(string reason) => Reason != null && reason != null && reason.StartsWith(Reason, StringComparison.Ordinal);
    public string KeyFor(string reason) => Holds(reason) ? Key : reason;
    // the head keeps a tail the body added after the reason (" · 지난 문 닫기 끊김 …": a fact the model reads); the key does not
    public string HeadFor(string reason) => Holds(reason) ? Head + reason.Substring(Reason.Length) : reason;
}
