using System;

static class Program
{
    static int checks;
    static void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
    static void Main()
    {
        foreach(var type in new[]{"MeleeWeapon","RangeWeapon","SummoningWeapon","ThrowingWeapon","BeamWeapon"})Check(AIHandCapabilities.IsWeapon(type),type);
        Check(!AIHandCapabilities.IsWeapon("Eatable"),"Food not implicitly fired");
        foreach(var type in new[]{"MiningPick","DrillTool","Sledge"})Check(AIHandCapabilities.IsMiningTool(type),type);
        Check(AIHandCapabilities.IsDistanceWeapon("RangeWeapon") && AIHandCapabilities.IsDistanceWeapon("BeamWeapon"), "Distance weapons");
        Check(!AIHandCapabilities.IsDistanceWeapon("MeleeWeapon") && !AIHandCapabilities.IsDistanceWeapon(null), "Melee and empty hands");
        Check(AIHandCapabilities.IsHandTool("MiningPick","CopperMiningPick") && AIHandCapabilities.IsHandTool("RangeWeapon","WoodBow"), "Hand tools");
        Check(!AIHandCapabilities.IsHandTool("Helm","CopperHelm") && !AIHandCapabilities.IsHandTool(null,null), "Gear and empty hands");
        foreach (bool wall in new[]{false,true})
        {
            Check(AIHandCapabilities.MinesTarget("MiningPick","CopperMiningPick",wall), "Pick mines walls and roots");
            Check(!AIHandCapabilities.MinesTarget("BeamWeapon","LegendaryStaff",wall), "Other beams cannot mine");
            foreach (var id in new[]{"LaserDrillTool","LightningGun"})
                Check(AIHandCapabilities.MinesTarget("BeamWeapon",id,wall)==wall, id+" mines walls only");
        }
        Console.WriteLine("PASS "+checks+" actual production input/capability checks");
    }
}
