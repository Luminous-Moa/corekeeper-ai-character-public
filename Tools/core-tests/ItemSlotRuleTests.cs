// Which act takes which kind of slot (Core/AISlotActs.cs), and the source rule that keeps the slots read in one place:
//  1. gear slot numbers and presets are read in AIInventory.Slots.cs only
//  2. a file that swaps slots is on the list below
// Not seen: a loop over the whole ContainedObjectsBuffer by number that only reads.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ItemSlotRuleTests
{
    static readonly Regex SlotRead = new Regex(@"^(EquipmentPresetsBuffer|ActiveEquipmentPresetCD|EquipmentCD|VanitySlotsCD|PetOwnerCD|UpgradeSlotCD|(helm|breast|pants|necklace|ring1|ring2|[GS]etPouch)SlotIndex|offHandIndex|bagIndex|lanternIndex)$");
    static readonly HashSet<string> MayReadSlots = new HashSet<string>(StringComparer.Ordinal)
    {
        "AIInventory.Slots.cs",
        "AIInfoSnapshot.cs",   // the read-only window that shows the host's slots too
    };
    static readonly HashSet<string> MaySwap = new HashSet<string>(StringComparer.Ordinal)
    {
        "AIBody.cs", "AICombat.cs", "AICombatArms.cs", "AICraft.cs", "AIFarm.Skills.cs", "AIGearSets.cs", "AIInventory.cs", "AIInventory.ErrandFast.cs",
        "AIQuickStack.Probe.cs", "AITestGear.cs",
    };

    public static void Run()
    {
        Table();
        Sources();
    }

    static void Table()
    {
        bool Takes(SlotAct act, params SlotKind[] kinds) => kinds.All(k => AISlotActs.Takes(act, k, "head"));
        bool Leaves(SlotAct act, params SlotKind[] kinds) => kinds.All(k => !AISlotActs.Takes(act, k, "head"));
        Program.Check(Takes(SlotAct.FromBag, SlotKind.Hotbar, SlotKind.Bag, SlotKind.Pouch)
            && Leaves(SlotAct.FromBag, SlotKind.Worn, SlotKind.SetSlot, SlotKind.Pack, SlotKind.PouchGear, SlotKind.Pet, SlotKind.Vanity, SlotKind.Upgrade, SlotKind.Other),
            "INV-SLOTRULE 1. taking out of the bag takes the hotbar, the bag and the pouches, no gear slot of any preset");
        Program.Check(Leaves(SlotAct.Whole, SlotKind.SetSlot) && Enum.GetValues(typeof(SlotKind)).Cast<SlotKind>().All(k => k == SlotKind.SetSlot || Takes(SlotAct.Whole, k)),
            "INV-SLOTRULE 2. a loop over the whole buffer leaves only the presets not worn");
        Program.Check(Takes(SlotAct.Own, SlotKind.SetSlot, SlotKind.Worn, SlotKind.Bag) && Takes(SlotAct.Ledger, SlotKind.SetSlot, SlotKind.Worn, SlotKind.Bag) && Takes(SlotAct.ArmorAlert, SlotKind.SetSlot, SlotKind.Worn)
            && !AISlotActs.Takes(SlotAct.ArmorAlert, SlotKind.Worn, "ring1") && !AISlotActs.Takes(SlotAct.ArmorAlert, SlotKind.SetSlot, "offhand"),
            "INV-SLOTRULE 3. upkeep and following a piece, the gear ledger and the wear alert (armor only) take the presets not worn");
        Program.Check(Leaves(SlotAct.Wear, SlotKind.SetSlot, SlotKind.Bag) && Takes(SlotAct.Wear, SlotKind.Worn, SlotKind.Pack, SlotKind.PouchGear, SlotKind.Pet, SlotKind.Vanity),
            "INV-SLOTRULE 4. wearing and taking off take the worn slots only");
    }

    static void Sources()
    {
        string root = RoslynScene.ScriptsRoot;
        var reads = new List<string>(); var swaps = new List<string>(); bool seesReads = false, seesSwaps = false;
        foreach (string path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
        {
            string text = File.ReadAllText(path), name = Path.GetFileName(path);
            if (!Regex.IsMatch(text, @"EquipmentPreset|EquipmentCD|VanitySlotsCD|PetOwnerCD|UpgradeSlotCD|SlotIndex|offHandIndex|bagIndex|lanternIndex|\.\s*Swap\s*\(|SwapSlots")) continue;
            var code = RoslynScene.ParseFullPath(path);
            foreach (var t in code.DescendantTokens().Where(t => t.IsKind(SyntaxKind.IdentifierToken) && SlotRead.IsMatch(t.ValueText)))
                if (MayReadSlots.Contains(name)) seesReads = true;
                else reads.Add($"{name}:{Line(t)} 장비 칸 번호를 직접 읽음. AIInventory.SlotsFor(world, player, SlotAct.X)나 AIInventory.Can(…)을 쓴다. 맞는 행동이 없으면 Core/AISlotActs.cs의 표에 한 줄을 더한다.");
            foreach (var call in code.DescendantNodes().OfType<InvocationExpressionSyntax>().Where(c => RoslynRules.MatchesCall(c, "Create.Swap") || RoslynRules.MatchesCall(c, "AIQuickStack.SwapSlots")))
                if (MaySwap.Contains(name)) seesSwaps = true;
                else swaps.Add($"{name}:{Line(call.GetFirstToken())} 새 파일에서 칸을 맞바꿈. 바꿀 두 칸을 AIInventory.Can(…)으로 확인한 뒤, 이 검사의 허용 목록에 파일을 더한다.");
        }
        Program.Check(seesReads && reads.Count == 0, "INV-SLOTRULE 5. gear slot numbers and presets are read in AIInventory.Slots.cs only" + Found(reads));
        Program.Check(seesSwaps && swaps.Count == 0, "INV-SLOTRULE 6. only the listed files swap slots" + Found(swaps));
    }

    static int Line(SyntaxToken t) => t.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    static string Found(List<string> l) => l.Count == 0 ? "" : ":\n  " + string.Join("\n  ", l);
}
