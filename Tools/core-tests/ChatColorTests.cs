// 채팅-멤버색 (2026-11-12): member label and mention colours, the fade share of coloured letters, Space completion.
using System.Collections.Generic;

public static class ChatColorTests
{
    public static void Run()
    {
        var M = AIMention.Members(new[] { ("claude", "Claude"), ("gpt", "ChatGPT"), ("gemini", "Gemini"), ("grok", "Grok") });
        var names = new[] { "Claude", "ChatGPT", "Gemini", "Grok" };
        var none = new List<KeyValuePair<string, string>>();
        System.Func<string, string> col = n => AIChatColor.ColorFor(n, none, null);
        const string C = "E8915AFF", G = "C08AF0FF", B = "6AA8F0FF", K = "F0D060FF", O = "F08AB0FF";

        // ---- colours: user decision 2026-11-12
        Program.Check(col("Claude") == C && col("ChatGPT") == G && col("Gemini") == B && col("Grok") == K, "default colours: Claude orange, ChatGPT purple, Gemini blue, Grok yellow");
        Program.Check(col("Llama") == O, "a member with no colour: pink");
        Program.Check(AIChatColor.Hex8("#e8915a") == C && AIChatColor.Hex8("E8915A80") == "E8915A80" && AIChatColor.Hex8("#E891") == null && AIChatColor.Hex8("#GG915A") == null && AIChatColor.Hex8(null) == null, "colour strings: #RRGGBB / RRGGBBAA, anything else refused");
        var set = new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("claude", "#112233"), new KeyValuePair<string, string>("Grok", "bad") };
        Program.Check(AIChatColor.ColorFor("Claude", set, null) == "112233FF", "a settings colour wins (name case-insensitive)");
        Program.Check(AIChatColor.ColorFor("Grok", set, "#010203") == "010203FF", "a broken settings colour: the other colour, not the default");
        Program.Check(AIChatColor.ColorFor("Gemini", set, "#010203") == B, "a member the settings leave out keeps its default colour");
        Program.Check(AIChatColor.ColorFor("Llama", none, "nope") == O, "a broken other colour: the default other colour");

        // ---- the member label only
        Program.Check(AIChatColor.Decorate("[Claude] 나무 캐러 갈게", names, M, col) == "[#" + C + "][Claude][/] 나무 캐러 갈게", "label coloured, words keep the chat colour");
        Program.Check(AIChatColor.Decorate("[ChatGPT] 응", names, M, col) == "[#" + G + "][ChatGPT][/] 응", "ChatGPT label purple");
        Program.Check(AIChatColor.Decorate("[Claude]안녕", names, M, col) == "[#" + C + "][Claude][/]안녕", "a label with no space after it");
        Program.Check(AIChatColor.Decorate("[시험용] 문 관찰 켬", names, M, col) == "[시험용] 문 관찰 켬", "a notice that is not a member label is left alone");
        Program.Check(AIChatColor.Decorate("AI Claude가 아직 들어와 있지 않습니다.", names, M, col) == "AI Claude가 아직 들어와 있지 않습니다.", "a name inside a notice is not coloured");
        Program.Check(AIChatColor.Decorate("[Claudette] 안녕", names, M, col) == "[Claudette] 안녕", "the label must be the whole name");

        // ---- mentions: AIMention's own rule
        Program.Check(AIChatColor.Decorate("@클로드 나무 캐", names, M, col) == "[#" + C + "]@클로드[/] 나무 캐", "host line: the mention in the member's colour");
        Program.Check(AIChatColor.Decorate("@클로드야 이리 와", names, M, col) == "[#" + C + "]@클로드[/]야 이리 와", "a particle after the name keeps the chat colour");
        Program.Check(AIChatColor.Decorate("@그록, @제미나이 너도", names, M, col) == "[#" + K + "]@그록[/], [#" + B + "]@제미나이[/] 너도", "several mentions in one line");
        Program.Check(AIChatColor.Decorate("@모두 기지로", names, M, col) == "@모두 기지로", "@모두 keeps the chat colour");
        Program.Check(AIChatColor.Decorate("@모두 @gpt 와", names, M, col) == "@모두 [#" + G + "]@gpt[/] 와", "@모두 next to a member mention");
        Program.Check(AIChatColor.Decorate("메일 a@claude.com 확인", names, M, col) == "메일 a@claude.com 확인", "an e-mail is not a mention");
        Program.Check(AIChatColor.Decorate("@누구 @ 혼자 @claudex", names, M, col) == "@누구 @ 혼자 @claudex", "unknown names, a lone '@' and an English alias without a word end stay");
        Program.Check(AIChatColor.Decorate("@Claude야 ㄱㄱ", names, M, col) == "[#" + C + "]@Claude[/]야 ㄱㄱ", "an English alias with a Korean particle");
        Program.Check(AIChatColor.Decorate("[Grok] @클로드 같이 가자", names, M, col) == "[#" + K + "][Grok][/] [#" + C + "]@클로드[/] 같이 가자", "AI line: label and the mention in it, each its own colour");
        var sp = AIMention.Spans("@클로드야 @모두", M);
        Program.Check(sp.Count == 2 && sp[0].Start == 0 && sp[0].Length == 4 && sp[0].Name.Id == "claude" && sp[1].Name.Id == AIMention.AllId, "spans: '@'+alias length, @모두 reported as all");

        // ---- never twice, and back to plain
        string once = AIChatColor.Decorate("[Claude] @그록 와", names, M, col);
        Program.Check(AIChatColor.Decorate(once, names, M, col) == once, "a line drawn again is not tagged twice");
        Program.Check(AIChatColor.Decorate("[#FF0000FF]빨강[/] @클로드", names, M, col) == "[#FF0000FF]빨강[/] @클로드", "a line that already has a colour tag is left as it is");
        Program.Check(AIChatColor.StripTags(once) == "[Claude] @그록 와" && AIChatColor.StripTags("[a] b [/x]") == "[a] b [/x]", "strip gives back the plain line");
        Program.Check(AIChatColor.HasTag(once) && !AIChatColor.HasTag("[#E8915A] [/]") && !AIChatColor.HasTag(null), "tag found only in the game's 8-digit form");

        // ---- coloured letters fade with the line
        Program.Check(AIChatColor.FadeAlpha(1f, 1f) == 1f && AIChatColor.FadeAlpha(0.5f, 1f) == 0.5f && AIChatColor.FadeAlpha(0f, 1f) == 0f, "the line's alpha share: clear, half, gone");
        Program.Check(System.Math.Abs(AIChatColor.FadeAlpha(0.4f, 0.8f) - 0.5f) < 1e-6 && AIChatColor.FadeAlpha(2f, 1f) == 1f && AIChatColor.FadeAlpha(float.NaN, 1f) == 0f, "share of a dimmer line colour; kept in 0..1");
        Program.Check(AIChatColor.SettingHex("#E8915A80") == null && AIChatColor.SettingHex("e8915a") == C && AIChatColor.ColorFor("Claude", new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("Claude", "#11223380") }, null) == O, "settings take #RRGGBB only (every mod tag opaque, so the fade share is of full alpha); an alpha colour counts as broken (other colour)");

        // ---- Space completion (AIMention.Complete's rule; Tab completion removed)
        Program.Check(AIMention.SpaceComplete("@클", "@클 ", true, M) == "@Claude ", "'@클' + Space (IME commit and space) -> '@Claude '");
        Program.Check(AIMention.SpaceComplete("@ㅋ", "@ㅋ ", true, M) == "@Claude " && AIMention.SpaceComplete("@크", "@크 ", true, M) == "@Claude ", "a composing letter committed with the space still completes");
        Program.Check(AIMention.SpaceComplete("나무 @cl", "나무 @cl ", true, M) == "나무 @Claude ", "an English partial completes, the text before stays");
        Program.Check(AIMention.SpaceComplete("@g", "@g ", true, M) == "@ChatGPT ", "several candidates: the first, as the hint line lists them");
        Program.Check(AIMention.SpaceComplete("@xyz", "@xyz ", true, M) == null, "no candidate: the space stays");
        Program.Check(AIMention.SpaceComplete("@클로드", "@클로드 ", true, M) == null && AIMention.SpaceComplete("@claude", "@claude ", true, M) == null, "a whole alias is left alone");
        Program.Check(AIMention.SpaceComplete("@클로드야", "@클로드야 ", true, M) == null, "alias + particle is left alone");
        Program.Check(AIMention.SpaceComplete("@모두", "@모두 ", true, M) == null && AIMention.SpaceComplete("@모", "@모 ", true, M) == "@모두 ", "@모두 left alone; '@모' completes to 모두 like the hint");
        Program.Check(AIMention.SpaceComplete("@claudex", "@claudex ", true, M) == null, "an English token past the alias (word-end rule): no candidate");
        Program.Check(AIMention.SpaceComplete("@클", "@클 ", false, M) == null, "a space with the cursor not at the end: left alone");
        Program.Check(AIMention.SpaceComplete("@클 ", "@클  ", true, M) == null && AIMention.SpaceComplete("@클", "@클x", true, M) == null && AIMention.SpaceComplete("@클", "@클  ", true, M) == null, "only a single space just typed after the partial");
        Program.Check(AIMention.SpaceComplete("a@cl", "a@cl ", true, M) == null, "an e-mail-like '@' is not a mention");
        Program.Check(AIMention.SpaceComplete("@c", "@cl ", true, M) == "@Claude " && AIMention.SpaceComplete("@", "@클 ", true, M) == "@Claude ", "several letters in one frame, or the composition gone for a frame before the space: still completes (검수 반영 4)");
        Program.Check(AIMention.SpaceComplete("x", "@cl ", true, M) == null && AIMention.SpaceComplete("@cl ", "@cl  ", true, M) == null && AIMention.SpaceComplete("@클로", "@클 ", true, M) == null, "last frame must be a start of the text before the space; two spaces or a shrink: left alone");
        Program.Check(AIMention.SpaceComplete("@c", "@cl ", false, M) == null, "wider rule keeps the cursor-at-end condition");
        Program.Check(AIMention.Hint("@g", M).EndsWith("(Space)"), "the hint line says Space");
    }
}
