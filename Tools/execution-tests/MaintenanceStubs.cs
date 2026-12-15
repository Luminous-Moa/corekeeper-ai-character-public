using Unity.Entities;

public class MaintenanceStationSkill : ProbeSkill { public long PendingRun; public MaintenanceStationSkill(string key = "maintain:test") : base(key) { } }
public sealed class SalvageSkill : MaintenanceStationSkill { public SalvageSkill(string key = "maintain:salvage") : base(key) { } }
public sealed class SalvageReturnSkill : MaintenanceStationSkill { public SalvageReturnSkill(string key = "maintain:salvage_return") : base(key) { } }

public static partial class AIBrain
{
    internal static void RunMaintenanceApplyForTest(World server, Entity player, float now) => MaintenanceScriptApply(server, player, now);
    internal static void RunMaintenanceFrameForTest(World server, Entity player, float now, bool running) => MaintenanceScriptFrame(server, player, now, running);
    internal static void RunMaintenanceCombatAwayForTest(string member) => MaintenanceScriptCombatAway(member);
    internal static MaintPick MaintLastDecisionForTest => MtsRun.Decision;
    internal static bool MaintPendingForTest => MtsRun.Pending;
    internal static AICandidate MaintPendingPickForTest => MtsRun.Pick;
    internal static MaintenanceScriptState MaintStateForTest => MtsRun.St;
    internal static void ResetMaintenanceScriptForTest() { _mtsRuns.Clear(); }
}
