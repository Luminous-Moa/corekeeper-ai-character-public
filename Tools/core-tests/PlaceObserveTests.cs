// PLACEOBSERVE (2026-11-23): PlaceSkill's execution observations (ObserveOnce → AIBrain.ObserveExecution) are code, not comment.
// 합본 42682bff glued the chest branch's "pending-1" line onto the end of the comment above it, so the line never ran and the LLM
// never heard "가방에서 …이 줄었으나 근처에 보이지 않음" for a chest. Read from the source with the comments taken out.
using System;
using System.Text.RegularExpressions;

public static class PlaceObserveTests
{
    static string Src(string rel) => System.IO.File.ReadAllText(System.IO.Path.Combine(Repo.Root, "Assets", "AIPlayerSpike", "Scripts", rel)).Replace("\r\n", "\n");
    static string NoComments(string s) => Regex.Replace(s, @"//[^\n]*", "");

    public static void Run()
    {
        string place = NoComments(Src("AIPlace.cs"));
        int chest = place.IndexOf("if (AIBase.IsChestItem(server, _item))\n", StringComparison.Ordinal);   // the confirm branch (the start lines go on with foreach)
        int pot = place.IndexOf("if (AICook.IsPotItem(server, _item))", chest < 0 ? 0 : chest, StringComparison.Ordinal);
        int obs = place.IndexOf("if (now - _pressAt > 2f) ObserveOnce(\"pending-1\", $\"가방에서 {_item}이 줄었으나 근처에 보이지 않음\");", chest < 0 ? 0 : chest, StringComparison.Ordinal);
        int idle = obs < 0 ? -1 : place.IndexOf("return BodyInput.Idle;", obs, StringComparison.Ordinal);
        Program.Check(chest > 0 && pot > chest && obs > chest && obs < pot && idle > obs && idle < pot,
            "PLACEOBSERVE the chest branch observes a chest gone from the bag but not seen near (pending-1) as code, before its idle return");
        bool all = true;
        foreach (string k in new[] { "pending-1", "pending-2", "pending-3", "pending-4" }) all &= place.Contains("ObserveOnce(\"" + k + "\"");
        Program.Check(all, "PLACEOBSERVE all four pending observations (chest, pot, chosen tile, 30 s) are outside comments");
    }
}
