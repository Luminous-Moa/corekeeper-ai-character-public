// Core choice generation (scene replay 설계 3판 0.1, 4.1): Gen.X decides from the read window (IAIWorld) whether a
// choice exists and its facts (ChoiceFacts); Render.X writes its words (AIRender). The game calls the same functions
// once a function is switched (S6); until then the old game function sends and records what it made (AIGenCall), and
// the background shadow (3.2) runs Gen + Render on the same pinned values and compares.
// Area partials: AIGen.<area>.cs. Rule I (3.4): ordinal text, total-order sorts, no transcendental functions here.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>What the old game function made in one call (2.2 C, the shadow's "old" side): kind, key, value, run, progress, desc.</summary>
public sealed class AIGenOut
{
    public string Kind = "", Key = "", Value = "", Desc = "";
    public int Run;
    public bool Progress;

    public bool SameAs(AIGenOut o) => o != null && Kind == o.Kind && Key == o.Key && Value == o.Value && Run == o.Run && Progress == o.Progress && Desc == o.Desc;

    /// <summary>The first field that differs ("" when the same).</summary>
    public string DiffWith(AIGenOut o)
    {
        if (o == null) return "missing";
        if (Kind != o.Kind) return "kind " + Kind + "|" + o.Kind;
        if (Key != o.Key) return "key " + Key + "|" + o.Key;
        if (Value != o.Value) return "value " + Value + "|" + o.Value;
        if (Run != o.Run) return "run " + Run.ToString(CultureInfo.InvariantCulture) + "|" + o.Run.ToString(CultureInfo.InvariantCulture);
        if (Progress != o.Progress) return "progress";
        if (Desc != o.Desc) return "desc " + AIScene.DiffText(Desc, o.Desc, 40);
        return "";
    }

    public void WriteJson(StringBuilder sb)
    {
        sb.Append("{\"kind\":"); AISceneJson.Str(sb, Kind);
        sb.Append(",\"key\":"); AISceneJson.Str(sb, Key);
        if (Value != "") { sb.Append(",\"value\":"); AISceneJson.Str(sb, Value); }
        if (Run != 0) { sb.Append(",\"run\":"); AISceneJson.Num(sb, Run); }
        if (Progress) sb.Append(",\"progress\":true");
        sb.Append(",\"desc\":"); AISceneJson.Str(sb, Desc);
        sb.Append('}');
    }

    public static AIGenOut FromJson(Dictionary<string, object> o) => new AIGenOut
    {
        Kind = AISceneJson.GetS(o, "kind"), Key = AISceneJson.GetS(o, "key"), Value = AISceneJson.GetS(o, "value"),
        Run = AISceneJson.GetI(o, "run"), Progress = AISceneJson.GetB(o, "progress"), Desc = AISceneJson.GetS(o, "desc"),
    };
}

/// <summary>One call of a moved function as the game made it (scene C.gen): the function, its inputs from code not moved yet, its outputs.</summary>
public sealed class AIGenCall
{
    public string Fn = "";
    public readonly SortedDictionary<string, string> Args = new SortedDictionary<string, string>(StringComparer.Ordinal);
    public readonly List<AIGenOut> Out = new List<AIGenOut>();

    public void WriteJson(StringBuilder sb)
    {
        sb.Append("{\"fn\":"); AISceneJson.Str(sb, Fn);
        if (Args.Count > 0)
        {
            sb.Append(",\"args\":{");
            bool first = true;
            foreach (var kv in Args) { if (!first) sb.Append(','); first = false; AISceneJson.Str(sb, kv.Key); sb.Append(':'); AISceneJson.Str(sb, kv.Value); }
            sb.Append('}');
        }
        sb.Append(",\"out\":[");
        for (int i = 0; i < Out.Count; i++) { if (i > 0) sb.Append(','); Out[i].WriteJson(sb); }
        sb.Append("]}");
    }

    public static AIGenCall FromJson(Dictionary<string, object> o)
    {
        var c = new AIGenCall { Fn = AISceneJson.GetS(o, "fn") };
        var a = AISceneJson.GetO(o, "args");
        if (a != null) foreach (var kv in a) c.Args[kv.Key] = kv.Value as string ?? "";
        var outs = AISceneJson.GetA(o, "out");
        if (outs != null) foreach (var x in outs) c.Out.Add(AIGenOut.FromJson(x as Dictionary<string, object>));
        return c;
    }
}

/// <summary>A moved function's result: the choices' facts and the branch it took (3.2: comparisons are counted per branch).</summary>
public sealed class AIGenResult
{
    public readonly List<ChoiceFacts> Choices = new List<ChoiceFacts>();
    public string Branch = "";
}

public static partial class AIGen
{
    /// <summary>The functions moved to Core so far, by the name the game records (fn) and the scene "gen" version.</summary>
    public static readonly string[] Functions = { CommonContinue, CommonControls, CommonMinContinue, CommonMinWait };
    public const int Version = 1;

    /// <summary>
    /// S0 code review F8: the areas of choice generation (설계 3판 8.2 workers K, A–E) and those whose game reads go
    /// through the read window in this code (W1 adds an area here when it is wired). A scene records the wired areas
    /// (hdr.wired); every other area of it is marked pre-wire(area): its reads were not recorded, so a changed Gen of that
    /// area cannot be replayed exactly from it (same-text resend and approximations only).
    /// </summary>
    public static readonly string[] Areas =
    {
        "common", "combat", "gather", "follow", "explore", "life", "bag", "smelt", "craft", "cook", "farm",
        "food", "base", "bed", "grave", "place", "maintenance", "edge",
    };
    public static readonly string[] Wired = { "common" };

    /// <summary>Runs a moved function by its recorded name; null for a name this code does not know (a newer scene).</summary>
    public static AIGenResult Run(string fn, IAIWorld w, IDictionary<string, string> args)
    {
        switch (fn)
        {
            case CommonContinue: return Continue(w);
            case CommonControls: return Controls(w, Arg(args, "listHasStop") == "1");
            case CommonMinContinue: return MinContinue(w);
            case CommonMinWait: return MinWait(w);
            default: return null;
        }
    }

    /// <summary>Gen + Render of one recorded call: the outputs as the game would record them.</summary>
    public static List<AIGenOut> Outputs(string fn, IAIWorld w, IDictionary<string, string> args, AIRenderOptions opt, out string branch)
    {
        branch = "";
        var r = Run(fn, w, args);
        if (r == null) return null;
        branch = r.Branch;
        var l = new List<AIGenOut>();
        foreach (var f in r.Choices)
            l.Add(new AIGenOut { Kind = f.Kind, Key = f.Key, Value = f.Str("value"), Run = f.Int("run"), Progress = f.Bool("progress"), Desc = AIRender.Desc(fn, f, opt) });
        return l;
    }

    static string Arg(IDictionary<string, string> args, string k) => args != null && args.TryGetValue(k, out var v) ? v : "";
}
