// The real inventory primitive resets an unrelated menu. This harness tests craft and life receipt binding only.
public static class AIInventoryMenu
{
    public static void Reset(string reason) { }
    public static bool Active => false;   // 가방상자 실기2 검수 1: the full AILife asks whether the bag menu owns navigation
}
