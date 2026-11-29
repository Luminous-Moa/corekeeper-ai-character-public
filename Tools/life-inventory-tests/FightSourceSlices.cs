// Verbatim AIWeaponHeld.AdoptHand extracted from AIFightSkill.cs (ExtractBase.ps1); supporting calls are stubs.
using Unity.Entities;
public static class FightHeld {
public static void AdoptHand(World server, Entity player, out ObjectID hand, out int useSlot, out AICombatMode.HandKind kind)
    {
        hand = ObjectID.None; useSlot = -1; kind = AICombatMode.HandKind.Other;
        var em = server.EntityManager;
        try
        {
            int handSlot = -1;
            if (em.HasComponent<EquippedObjectCD>(player))
            {
                var eq = em.GetComponentData<EquippedObjectCD>(player);
                hand = eq.containedObject.objectID; handSlot = eq.equippedSlotIndex;
            }
            bool handWeapon = handSlot >= 0 && handSlot < 10 && AIInventory.Read(server, player, handSlot, out var it) && it.objectID == hand && hand != ObjectID.None
                && !PlayerController.ItemIsBroken(it.objectData) && PugDatabase.GetObjectInfo(it.objectID, it.variation) is ObjectInfo hi && AIHandCapabilities.IsWeapon(hi.objectType.ToString());
            for (int pass = 0; pass < 2; pass++)
            {
                if (handWeapon) { string ad = AIInventory.AdoptHandWeapon(server, player, handSlot); if (ad != null) AIPlayerSpikeMod.Log("INVENTORY: " + ad); }   // only when no weapon is chosen
                bool has = AIInventory.TryChosenHand(server, player, false, out int slot, out _, out string why);
                if (has && slot >= 0)
                {
                    useSlot = slot;
                    var info = PugDatabase.GetObjectInfo(AIBody.SlotItem(server, player, slot, out _));
                    kind = info != null && AIHandCapabilities.IsDistanceWeapon(info.objectType.ToString()) ? AICombatMode.HandKind.Ranged : AICombatMode.HandKind.Melee;
                    return;
                }
                // 검수 고칠 것 4 (c): a chosen weapon that broke or moved is forgotten; then the hand weapon may be taken
                if (has) { string fg = AIInventory.ForgetChosenWeapon(why); if (fg != null) AIPlayerSpikeMod.Log("INVENTORY: " + fg); }
                else if (why == "") return;   // 가방상자 검수 2 N-F5: no chosen weapon. V6 forgets a stale one itself (false, why set): the hand weapon next pass
                else AIPlayerSpikeMod.Log("INVENTORY: chosen weapon forgotten: " + why);
            }
        }
        catch { }
    }
}
public static class AICombatMode { public enum HandKind { Other, Melee, Ranged } }
public static class AIPlayerSpikeMod { public static readonly List<string> Lines = new(); public static void Log(string s) => Lines.Add(s); public static void LogError(string s, System.Exception e) => Lines.Add("ERROR " + s + " " + e.Message); }
