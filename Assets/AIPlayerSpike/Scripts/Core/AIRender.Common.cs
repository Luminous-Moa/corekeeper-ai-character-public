// The words of the common controls (scene replay S0 pilot): the same text the game functions write
// (AIBrain.CandBuild.Continue, AIBrain.AddCommonControls, AIBrain.MinimalCandidates), numbers through AIFmt.
public static partial class AIRender
{
    public const string ContinueCostSentence = " 바꾸는 비용: 다른 행동을 고르면 지금 동작이 끝나는 대로 이 일은 멈추고, 지금까지의 진행은 이어지지 않으며 새 행동은 처음부터(다가가기·무기 들기·길 찾기부터) 시작함.";
    public const string RequestPlanText = "상위 재계획 요청 — 지금 상황과 막힌 이유를 위쪽 LLM에 알리고 작업 순서를 다시 판단하게 함. 응답 동안 실행 가능한 현재 동작 유지.";

    /// <summary>The "since" part of continue: just started (one decimal) or running for whole seconds.</summary>
    public static string ContinueSince(float ran) => ran < 1f ? "방금(" + AIFmt.F(ran, 1) + "초 전) 시작한" : AIFmt.F(ran, 0) + "초째 하고 있는";

    /// <summary>The motion part of continue: the motion in progress (none at a boundary) and the door step note.</summary>
    public static string ContinueMotion(bool atBoundary, string mid, string doorNote) => (atBoundary ? "" : " 지금 동작: " + mid + ".") + (doorNote ?? "");

    public static string ContinueExplore(string tag) => AIGen.ExploreTag(tag) ? "(" + tag.Substring(8) + "쪽 탐험 걷기)" : "";

    static string Continue(ChoiceFacts f, AIRenderOptions opt)
    {
        string prog = f.Str("prog");
        return "계속하기 — " + ContinueSince(f.Float("ran")) + " '" + f.Str("name") + "'(" + f.Key + ")" + ContinueExplore(f.Str("tag"))
            + " 이어 하기" + (prog == "" ? "" : " (" + prog + ")") + "."
            + ContinueMotion(f.Bool("atBoundary"), f.Str("mid"), f.Str("doorNote"))
            + (opt.ContinueCost ? ContinueCostSentence : "");
    }

    static string Control(ChoiceFacts f) => f.Kind == "request_plan" ? RequestPlanText : AIChoiceTails.Stop(f.Bool("running"));

    static string MinContinue(ChoiceFacts f) => "계속하기 — 지금 하는 '" + f.Str("name") + "'(" + f.Key + ") 이어 하기.";

    static string MinWait(ChoiceFacts f) => "기다리기 — " + AIFmt.F(f.Float("waitSeconds"), 0) + "초 제자리에 서 있기. " + AIBuildFallback.Fact(f.Int("fails"), f.Str("failWhy"));
}
