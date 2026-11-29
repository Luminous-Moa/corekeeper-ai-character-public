// Core choice words (scene replay 설계 3판 0.1, 6): Render.X writes a choice's text from its facts (ChoiceFacts) only —
// never from live state — and numbers only through AIFmt (2.8). A variant of the words is an option here
// (AIRenderOptions): the replay tool rebuilds old scenes with it (rebuild --variant), and a winning variant becomes code
// by changing the option's default. Area partials: AIRender.<area>.cs.
using System;
using System.Collections.Generic;

public sealed class AIRenderOptions
{
    /// <summary>"continue" says what switching costs (the 2026-11 sentence). Variant "no-continue-cost" leaves it out.</summary>
    public bool ContinueCost = true;

    public static readonly AIRenderOptions Default = new AIRenderOptions();

    /// <summary>The named variants (rebuild --variant a,b); unknown names are reported by the caller.</summary>
    public static readonly string[] Variants = { "no-continue-cost" };

    public static AIRenderOptions Parse(string variants, List<string> unknown)
    {
        var o = new AIRenderOptions();
        if (string.IsNullOrEmpty(variants)) return o;
        foreach (var v in variants.Split(','))
        {
            switch (v.Trim())
            {
                case "": break;
                case "no-continue-cost": o.ContinueCost = false; break;
                default: unknown?.Add(v.Trim()); break;
            }
        }
        return o;
    }
}

public static partial class AIRender
{
    /// <summary>The text of a choice made by the moved function fn.</summary>
    public static string Desc(string fn, ChoiceFacts f, AIRenderOptions opt)
    {
        opt = opt ?? AIRenderOptions.Default;
        switch (fn)
        {
            case AIGen.CommonContinue: return Continue(f, opt);
            case AIGen.CommonControls: return Control(f);
            case AIGen.CommonMinContinue: return MinContinue(f);
            case AIGen.CommonMinWait: return MinWait(f);
            default: throw new ArgumentException("render: unknown function " + fn);
        }
    }
}
