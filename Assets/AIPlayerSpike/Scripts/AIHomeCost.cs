// AIHomeCost — 모드성능 S3 (설계 2026-11-23 2-B C, 4-2, 4-4): the tile cost of the retreat way, the walk-only cost of AITunnel's
// PlanBatch.ReadFact (an open tile 1, a door tile the walk passes 2, anything else no way) in two readings:
//   Map  — as ReadFact reads a tile OUT OF VIEW: this character's own walk map (AITravel) and its memory (AIMemory.SeenTile)
//          say whether it is known and open, the live tile whether a wall or an unwalkable top is there now. The home
//          distance map (AIHomePath) is built on this one: it holds for every tile wherever the member stands.
//   Live — as ReadFact reads a tile from where the member stands now: in view the tile itself, its objects and doors (the
//          blocked set of this frame), out of view Map. A leg read from the home map is checked with it (4-4).
// The branch order is ReadFact's (AITunnel.cs ReadFact, walkOnly: Solid → -1, else Cost); merge-search-tests `home` compares
// both readings with the real ReadFact on synthetic maps, tile by tile.
using System;
using System.Collections.Generic;
using Unity.Entities;
using Unity.Mathematics;

internal static class AIHomeCost
{
    // crossfill2 재검수 S-e: set with crossfill on (AIDecisions) — the live tile read takes water over ground (no bridge) as blocked, as the plan does
    internal static bool OverGroundBlocked;
    internal static int Map(AITileReader tr, int2 t)
    {
        byte mapped = AITravel.MapState(t);
        if (mapped == AITravel.MapUnknown && !AIMemory.SeenTile(t)) return -1;   // not known
        bool pass = AIEdge.PassDoorTile(t);
        bool hostDoor = pass && !AIEdge.IsWalkDoorTile(t);   // 이동탐험 커밋 5 재검수 4 K6: a host door the move rules let through
        if (!hostDoor && mapped != AITravel.MapWalk) return -1;   // out of view only this character's own walk observation is open
        tr.Read(t, out var cell);
        if (cell.HasWall || !cell.Walkable) return -1;   // a wall, a root or water now (solid: no walk)
        return pass ? AITunnelSearch.DoorTileCost(false, false, false) : 1;   // out of view a door tile is the remembered door
    }

    // blocked: this frame's objects in view (AIObjects.BlockedInView); server for a door seen on a blocked door tile
    internal static int Live(World server, AITileReader tr, int2 t, float3 pos, HashSet<int2> blocked)
    {
        if (!AIVision.CanSee(pos, t)) return Map(tr, t);
        tr.Read(t, out var cell);
        if (cell.HasWall || !cell.Walkable || OverGroundBlocked && cell.HasWater && !cell.HasBridge) return -1;   // (crossfill2 재검수 S-e: water over ground, crossfill on)
        bool b = blocked != null && blocked.Contains(t);
        if (AIEdge.PassDoorTile(t)) return AITunnelSearch.DoorTileCost(true, b, b && AIEdge.DoorAt(server, t, pos) != null);
        return b ? -1 : 1;   // an object in the way (a breakable one too: the walk breaks nothing)
    }
}
