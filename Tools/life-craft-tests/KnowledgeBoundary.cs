using Unity.Entities;
// The real knowledge service is an ECS/disk observation boundary, not craft policy under test.
public static class AIKnowledge
{
    public static System.Collections.Generic.List<ObjectID> KnownItems(World world, Entity player)
        => new() { ObjectID.Wood, ObjectID.Torch };
    public static System.Collections.Generic.HashSet<ObjectID> Kinds = new() { ObjectID.WoodenWorkBench };   // the kinds the character has seen
    public static System.Collections.Generic.HashSet<ObjectID> OpenStationKinds(World world, Entity player, AIObservation withTiles = null, System.Collections.Generic.Dictionary<ObjectID, int> inv = null)
        => new(Kinds);
}
