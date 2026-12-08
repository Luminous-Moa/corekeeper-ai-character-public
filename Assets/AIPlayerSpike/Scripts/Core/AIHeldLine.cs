// The decision model's input line for a switch held until the running motion's end (AIBrain._held): the held choice is named by
// the choice of this request that is it (its value, with its short structural head when the key has no cell) — the choice's
// whole words are in the choices — and said whole when no choice of this request is it.
using System.Collections.Generic;

public static class AIHeldLine
{
    // kind, key, mode, desc: the held choice (mode matches offered's actionMode; headMode supplies display mode when actionMode is empty);
    // item, targetLabel, hasTile, tx, ty: structural fields for AIChoiceHead.Short;
    // offered: this request's choices (value, kind, key, mode)
    public static string Text(string kind, string key, string mode, string desc, string item, string targetLabel, bool hasTile, int tx, int ty,
        IList<(string value, string kind, string key, string mode)> offered, string headMode = "")
    {
        string value = null;
        if (offered != null)
            foreach (var c in offered)
                if (c.kind == kind && c.key == key && (c.mode ?? "") == (mode ?? "")) { value = c.value; break; }
        if (value == null)
            return $"바꾸기 대기 중: 앞 판단이 '{desc}'을(를) 골라 지금 동작이 끝나기를 기다리는 중(이번 선택지에는 없음). 계속하기를 고르면 바꾸지 않는다.";
        string m = string.IsNullOrEmpty(headMode) ? mode : headMode;
        string name = AIChoiceHead.HasCellKey(key) ? value : $"{value}({AIChoiceHead.Short(kind, key, m, item, targetLabel, hasTile, tx, ty)})";
        return $"바꾸기 대기 중: 앞 판단이 선택지 {name}을(를) 골라 지금 동작이 끝나기를 기다리는 중. 같은 것({value})을 고르면 그대로 바꾸고, 계속하기를 고르면 바꾸지 않는다.";
    }
}
