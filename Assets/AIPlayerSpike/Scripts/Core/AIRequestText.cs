// The request frame the decision model gets (scene replay 설계 3판 1.1, S0): the JSON body, its instructions, the
// string quoting and the choice numbering, as one pure function of the parts. The game still sends the body its own
// builder makes (AIBrain.BuildJsonSteps); a background thread rebuilds it here from the same parts and counts any
// difference (AISceneLog, the JSON shadow), and every scene is verified by rebuilding its body here (AIScene.Verify).
// Version: bump when the frame text changes, so a scene says which frame it was sent with.
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public static class AIRequestText
{
    public const int Version = 1;
    // the instruction sentence around the character name (the same text as AIBrain.BuildJsonSteps; core-tests compare them)
    public const string InstructionsBefore = "목표와 지금 상황에서 ";
    public const string InstructionsAfter = "가 다음에 할 선택 하나를 고르시오. 생활 목록 조회는 현재 몸 행동·대기 선택·목표를 유지한다. 몸 동작과 가방 메뉴 선택은 다르다. 인벤토리 진입·분류·물품·인자 선택·뒤로·선택 전체 취소는 선택 단계만 바꾸고 현재 몸 동작과 원래 부탁을 유지한다. 물품 조작은 필요한 인자를 고른 뒤 최종 실행 항목을 골랐을 때만 한다. 현재 상황과 위험을 함께 보고, 지금 하는 행동(계속하기)이 여전히 알맞으면 이어 간다. 새로운 몸 동작을 고르면 그 동작은 처음부터 시작한다. 몇 번 맞으면 쓰러지는지와 가는 쪽이 적 쪽인지를 보고, 쓰러질 위험이 크면 적에게서 멀어지는 행동을 앞에 둔다.";

    public static string Instructions(string agentName) => InstructionsBefore + agentName + InstructionsAfter;

    /// <summary>The value of the choice at this index in the sent list: c1, c2, …</summary>
    public static string Value(int index) => "c" + (index + 1).ToString(CultureInfo.InvariantCulture);

    /// <summary>The body: {"model":..,"input":..,"questions":[{"type":"choice","name":"action","instructions":..,"choices":[{"value":..,"description":..},…]}]}.</summary>
    public static string Body(string model, string agentName, string input, IList<string> values, IList<string> descs)
    {
        var sb = new StringBuilder();
        sb.Append("{\"model\":").Append(Q(model));
        sb.Append(",\"input\":").Append(Q(input));
        sb.Append(",\"questions\":[{\"type\":\"choice\",\"name\":\"action\",\"instructions\":");
        sb.Append(Q(Instructions(agentName)));
        sb.Append(",\"choices\":[");
        for (int i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"value\":").Append(Q(values[i])).Append(",\"description\":").Append(Q(descs[i])).Append('}');
        }
        sb.Append("]}]}");
        return sb.ToString();
    }

    /// <summary>A JSON string literal with the escaping the game's builder uses (AIBrain.Q).</summary>
    public static string Q(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture)); else sb.Append(ch);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }
}
