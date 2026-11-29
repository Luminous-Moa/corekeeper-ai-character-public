// AIBrain candidate generator, life page entry (moved unchanged from AIBrain.Candidates.cs by the scene-replay S0 split, 설계 3판 8.2).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PugTilemap;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Networking;

public static partial class AIBrain
{
    // Kept as a production entry point so the offline adapter executes the same page assembly and controls.
    internal static List<AICandidate> AssembleLifePage(World server, Entity player, AIObservation o, string curKey, bool combat, List<AICandidate> candidates, AICandidate direct = null)
        => AILife.Compose(server, player, o, curKey, combat, candidates, direct);
}
