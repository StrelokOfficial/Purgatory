using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace Purgatory;

/// <summary>Постановка фигурки на столы (09.12). Зонд на `PlayerManager` показал: на столе и на тарелке призрак
/// получает `InvalidTooClose` («слишком близко»), хотя проверка перекрытий говорит «перекрытий нет», пол и границы
/// в порядке (поверхности `OBJ_DiningRoomTableA_LOD0`, `OBJ_DishPlateA_LOD0`). Подставка фигурки вдвое шире
/// ванильных статуэток, и игра считает её слишком близкой к игроку. Для своей фигурки этот вердикт отменяем —
/// остальные проверки (перекрытия, пол, границы, «много украшений») остаются как есть.</summary>
static class FigurinePlaceFix
{
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;
    const string Prefab = "OBJ_ChiFigurineX_Prefab";
    static bool said;

    static bool Ours()
    {
        try { return GameManager.GetPlayerManagerComponent()?.m_ObjectToPlace?.name?.StartsWith(Prefab) == true; }
        catch { return false; }
    }

    static void Allow(MeshLocationCategory result, ref MeshLocationCategory to)
    {
        if (result != MeshLocationCategory.InvalidTooClose || !Ours()) return;
        to = MeshLocationCategory.Valid;
        if (said) return;
        said = true;
        Log.Msg("PUR фигурка: постановка — вердикт «слишком близко» для фигурки отменён");
    }

    [HarmonyPatch(typeof(PlayerManager), "CalculateGhostedMeshValidPosition")]
    static class GhostPosition
    {
        static void Postfix(ref MeshLocationCategory __result) => Allow(__result, ref __result);
    }

    [HarmonyPatch(typeof(PlayerManager), "DoPositionCheck")]
    static class PositionCheck
    {
        static void Postfix(ref MeshLocationCategory __result) => Allow(__result, ref __result);
    }
}
