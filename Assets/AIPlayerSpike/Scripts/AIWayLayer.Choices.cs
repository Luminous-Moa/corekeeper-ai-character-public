// AIWayLayer.Choices — the failure memory read for the decision model's candidates (Core/AIWayMemory.Choices.cs) on the game side:
//   Mark          the build's candidates, each asked as a choice the code makes: a build the decision model picks from leaves out
//                 what the memory leaves out; a build a step script picks from keeps them with their facts (the script keeps its own
//                 rules) and holds them for LeaveOutLate; then the action left less than 3 s ago (AICandidateAssembler.Mark)
//   LeaveOutLate  a step script's build that goes to the decision model after all: what the memory left out goes then
//   NamedNote     the goal chest's direct errand (the chest the upper model or the host named): asked as named — never left out,
//                 its fact said (its chest's walk failures read by the chest's cell)
//   SkipSource    a map verdict's dig: the move rules' tile ask while they pick, else the decision model's ask
//   BlindNear     a blind dig's end failed lately (a blind dig's first failure near it, a walk failed at it)
//   WayLost       the follow goal's way to the host failed for want of a path (its end said no way)
using System;
using System.Collections.Generic;

internal static partial class AIWayLayer
{
    internal static class Choices
    {
        // per member: the candidates a step script's build kept that the memory leaves out (their keys and lines)
        static readonly Dictionary<string, List<(string key, string line)>> _late = new Dictionary<string, List<(string key, string line)>>(StringComparer.Ordinal);
        static List<(string key, string line)> Late()
        {
            string who = AIAgent.InScope?.Id ?? "";
            if (!_late.TryGetValue(who, out var l)) _late[who] = l = new List<(string key, string line)>();
            return l;
        }
        // a candidate as the memory is asked about it: an exit's gate (an exploration through an exit), else its tile, else a chest
        // errand's chest
        static WayChoiceAsk AskOf(string kind, string key, bool hasTile, int x, int y, bool noSkip)
        {
            var a = new WayChoiceAsk { Kind = kind, Key = key, NoSkip = noSkip };
            if (hasTile && WayNotes.ChoiceSayKey(kind, key, true, x, y).StartsWith("exit:", StringComparison.Ordinal)) a.Mouth = new[] { (x, y, -1) };
            else if (hasTile) { a.HasTile = true; a.X = x; a.Y = y; }
            else if (WayNotes.ErrandChestTile(key, out int cx, out int cy)) { a.HasTile = true; a.X = cx; a.Y = cy; }
            return a;
        }
        // a left-out candidate's line (where, what blocked, what lets it go — WayNotes.LeftOut), named by the key it was
        // asked by (WayNotes.ChoiceSayKey: an exploration through an exit is that exit); a key with no cell uses AIChoiceHead.Short
        static string Line(AsmCand c, WayVerdict v)
        {
            string at = WayNotes.ChoiceSayKey(c.kind, c.key, c.hasTile, c.tx, c.ty);
            string head = AIChoiceHead.HasCellKey(at) ? null : AIChoiceHead.Short(c.kind, at, c.mode, c.item, c.label, c.hasTile, c.tx, c.ty);
            return WayNotes.LeftOut(at, v.Rec, v.ReleaseIn, head);
        }

        // keys: the left-out lines' keys, in their order
        internal static List<string> Mark(List<AsmCand> list, bool decides, float tnow, IList<(string key, float t)> left, out List<string> keys)
        {
            var skipped = new List<string>(); keys = new List<string>(); var late = Late(); late.Clear();
            var mem = Memory.Of();
            if (mem != null)
            {
                var me = Memory.NowHere();
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var c = list[i];
                    var kind = AIWayMemory.ChoiceKindOf(c.kind, c.key);
                    if (kind == WayChoiceKind.Skip || string.IsNullOrEmpty(c.key)) continue;
                    bool factOnly = kind == WayChoiceKind.FactOnly || c.noSkip;
                    var chooser = factOnly ? WayChooser.Named : WayChooser.Code;
                    var v = mem.AskChoice(chooser, AskOf(c.kind, c.key, c.hasTile, c.tx, c.ty, factOnly), me);
                    if (v.Kind == WayVerdictKind.Use) continue;
                    if (v.Skip && !decides) { skipped.Add(Line(c, v)); keys.Add(c.key); list.RemoveAt(i); continue; }
                    if (v.Skip) late.Add((c.key, Line(c, v)));
                    c.desc += mem.ChoiceNote(v.Rec, chooser, me.Unix);
                }
            }
            AICandidateAssembler.Mark(list, tnow, left);
            return skipped;
        }

        internal static string LeaveOutLate(List<AICandidate> cands, string skippedNote)
        {
            var late = Late(); if (late.Count == 0) return skippedNote;
            var lines = new List<string>();
            foreach (var (key, line) in late) if (cands.RemoveAll(c => c.key == key) > 0) lines.Add(line);
            late.Clear();
            if (lines.Count == 0) return skippedNote;
            string more = string.Join("; ", lines);
            AIPlayerSpikeMod.Log($"BRAIN: left out by the failure memory (the step script's build goes to the decision model): {more}");
            return string.IsNullOrEmpty(skippedNote) ? more : skippedNote + "; " + more;
        }

        internal static string NamedNote(string kind, string key)
        {
            var mem = Memory.Of(); if (mem == null) return "";
            var me = Memory.NowHere();
            var v = mem.AskChoice(WayChooser.Named, AskOf(kind, key, false, 0, 0, false), me);
            return v.Rec == null ? "" : mem.ChoiceNote(v.Rec, WayChooser.Named, me.Unix);
        }

        internal static bool SkipSource(string key, int x, int y, bool rulesPick)
        {
            if (rulesPick) return Memory.SkipTile(x, y, false);
            var mem = Memory.Of(); if (mem == null) return false;
            return mem.AskChoice(WayChooser.Code, AskOf("dig", key, true, x, y, false), Memory.NowHere()).Skip;
        }

        internal static bool BlindNear(int x, int y)
        {
            var mem = Memory.Of(); if (mem == null) return false;
            return mem.Find(WayPlace.Tile(x, y, 0f, true), Memory.NowHere(), new WayAskFor { Reasons = w => w == WayReason.BlindDigNear || w == WayReason.Failed }) != null;
        }

        internal static bool WayLost(string key)
        {
            var mem = Memory.Of(); if (mem == null) return false;
            return mem.LastByKey(key, r => r.Ev.NoWayEnd, Memory.NowHere()) != null;
        }
    }
}
