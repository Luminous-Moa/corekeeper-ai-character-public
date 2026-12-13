using System;
using System.Collections.Generic;

// Food, stop and threat descriptions. The running food effect follows health and enemy facts.
public static class AIChoiceTails
{
    public const float NearEnemyMax = 8f;
    public const int ThreatShown = 2;

    // D_eatEffects: a healing food leads with its healing; a food without healing keeps the hunger header
    public static string EatHead(string food, int hunger, string heal, int count)
        => string.IsNullOrEmpty(heal)
            ? $"먹기(배고픔) — {food} 하나에 배고픔 +{hunger}, 가방에 {count}개."
            : $"먹기 — {food} 하나: {heal}, 배고픔 +{hunger}, 가방에 {count}개.";

    public static string Health(int hp, int max) => $" 지금 체력 {hp}/{max}.";

    // F_eatRisk: the nearest enemy (the input's 전투 상황 line names the same one), within NearEnemyMax as written (F1)
    public static string NearEnemy(string id, float dist)
        => Math.Round(dist, 1) <= NearEnemyMax ? $" 가장 가까운 적 {id} {dist:F1}칸." : "";

    // Aware enemies target this character. Enemies targeting only a teammate do not count here.
    public static string Threat(List<(string id, float dist)> aware, bool held)
    {
        if (aware != null && aware.Count > 0)
        {
            var s = new List<(string id, float dist)>(aware);
            s.Sort((a, b) => a.dist.CompareTo(b.dist));
            var parts = new List<string>();
            for (int i = 0; i < s.Count && i < ThreatShown; i++) parts.Add($"{s[i].id} {s[i].dist:F1}칸");
            return $" 나를 인식한 적: {string.Join(", ", parts)}.";
        }
        return held ? " 나를 인식한 적 없음(보이는 적은 선제공격 안 함)." : "";
    }
    public static bool ThreatKind(string kind) => kind == "eat" || kind == "retreat" || kind == "away";

    // D_stopPlain
    public static string Stop(bool running)
        => running
            ? "지금 동작 중단 — 지금 하는 몸 동작만 멈춤(멈춘 뒤 서서 다시 판단). 원래 부탁과 목표는 유지."
            : "지금 동작 중단 — 지금 하는 일 없음: 고르면 변화 없이 다시 판단.";
}
