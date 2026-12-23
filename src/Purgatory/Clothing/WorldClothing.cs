using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>Решение пользователя (2026-11-04): вся одежда и обувь, найденная в мире (россыпью, в контейнерах, на трупах), — 0%.
/// Точка выбора — бросок состояния новой вещи (GearItem.RollGearCondition). Портим на следующем кадре: к этому времени вещь,
/// выданную игроку (крафт, награда, консоль), игра уже положила в инвентарь — такую не трогаем, как и вещи, побывавшие у игрока.</summary>
static class WorldClothing
{
    static bool InMode => Mode.IsCurrent;
    static readonly List<(GearItem gi, int frame)> s_Pending = new();

    /// <summary>Исключения из правила (решение STRELOK 2026-11-30): альпинистские кошки и пуленепробиваемый жилет.
    /// Эти вещи не чинятся, и 0% убивает их навсегда — из мира они приходят с обычным состоянием.
    /// 18.12 (слово STRELOK) сюда же шахтёрский комплект TFTFT: сапоги химзащиты (резиновые), каска, штаны и куртка —
    /// найденные в мире приходят с обычным состоянием, не 0%. Туда же тактические перчатки и техническая балаклава
    /// (решение STRELOK 18.12 16:50): тоже не портятся. 21.12 (слово STRELOK) — пояс инструментов бригадира
    /// `GEAR_ToolBelt`: найденный в шахте Чёрного камня, он не должен портиться.</summary>
    static readonly HashSet<string> s_Keep = new(StringComparer.Ordinal)
    {
        "GEAR_Crampons", "GEAR_ImprovisedCrampons", "GEAR_BallisticVest",
        "GEAR_MinersBoots", "GEAR_MinersHelmet", "GEAR_MinersPants", "GEAR_MinersJacket",
        "GEAR_TacticalGloves", "GEAR_HatGatorBalaclavaA", "GEAR_ToolBelt",
    };

    internal static bool Keep(GearItem gi) =>
        gi != null && (s_Keep.Contains(NoSpawn.Clean(gi.name)) || s_Keep.Contains(NoSpawn.Clean(gi.m_GearItemData?.name)));

    /// <summary>Разведка исключений (прогон `run.sh diag`): у вещи есть `ClothingItem` (иначе правило её и не трогало)
    /// и имя префаба совпадает с ключом списка (иначе исключение промолчит).</summary>
    internal static void DiagCheck()
    {
        var log = PurgatoryMod.Log;
        foreach (var key in s_Keep)
        {
            GameObject go = null;
            try { go = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.Object)(Il2CppSystem.String)key).WaitForCompletion(); }
            catch (Exception ex) { log.Msg($"PUR KEEP {key}: не загрузилась — {ex.Message}"); continue; }
            var gi = go == null ? null : go.GetComponent<GearItem>();
            log.Msg($"PUR KEEP {key}: префаб {(go == null ? "НЕТ" : "есть")}, имя «{go?.name}», GearItem {gi != null}, "
                + $"ClothingItem {go != null && go.GetComponent<ClothingItem>() != null}, в исключениях {Keep(gi)}, "
                + $"данные «{gi?.m_GearItemData?.name}»");
        }
    }

    [HarmonyPatch(typeof(GearItem), nameof(GearItem.RollGearCondition))]
    static class Rolled
    {
        static void Postfix(GearItem __instance)
        {
            if (__instance == null || !InMode || __instance.GetComponent<ClothingItem>() == null) return;
            if (Keep(__instance))
            {
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: исключение, не портим {__instance.name}");
                return;
            }
            if (GearWorld.InTraderWindow)
            {
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: одежда от торговца, не портим {__instance.name}");
                return;
            }
            s_Pending.Add((__instance, Time.frameCount));
        }
    }

    /// <summary>Контейнер: игра создаёт вещи при открытии и сразу показывает окно — на следующем кадре поздно (пользователь видел
    /// нормальное состояние, порча — уже в инвентаре). Портим одежду, появившуюся в контейнере, сразу в момент создания.</summary>
    static HashSet<int> Before(Container c)
    {
        if (c == null || !InMode) return null;
        var list = new Il2CppSystem.Collections.Generic.List<GearItem>();
        c.GetItems(list);
        var ids = new HashSet<int>();
        foreach (var g in list) if (g != null) ids.Add(g.GetInstanceID());
        return ids;
    }

    static void After(Container c, HashSet<int> before)
    {
        if (before == null || c == null) return;
        try
        {
            var list = new Il2CppSystem.Collections.Generic.List<GearItem>();
            c.GetItems(list);
            foreach (var g in list)
            {
                if (g == null || before.Contains(g.GetInstanceID()) || g.GetComponent<ClothingItem>() == null || g.IsWornOut()) continue;
                if (Keep(g))
                {
                    PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: исключение, не портим {g.name} ({c.name})");
                    continue;
                }
                if (g.m_InPlayerInventory || g.m_BeenInPlayerInventory) continue;
                g.ForceWornOut();
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: одежда в контейнере испорчена при создании {g.name} ({c.name})");
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: одежда в контейнере: " + ex.Message); }
    }

    [HarmonyPatch(typeof(Container), nameof(Container.InstantiateGearPrefabInContainer))]
    static class CreateInContainer
    {
        static void Prefix(Container __instance, out HashSet<int> __state) => __state = Before(__instance);
        static void Postfix(Container __instance, HashSet<int> __state) => After(__instance, __state);
    }

    [HarmonyPatch(typeof(Container), nameof(Container.InstantiateContents))]
    static class ContentsInContainer
    {
        static void Prefix(Container __instance, out HashSet<int> __state) => __state = Before(__instance);
        static void Postfix(Container __instance, HashSet<int> __state) => After(__instance, __state);
    }

    internal static void Process()
    {
        if (s_Pending.Count == 0) return;
        int now = Time.frameCount;
        for (int i = s_Pending.Count - 1; i >= 0; i--)
        {
            var (gi, frame) = s_Pending[i];
            if (frame >= now) continue;
            s_Pending.RemoveAt(i);
            try
            {
                if (gi == null || gi.IsWornOut() || !InMode) continue;
                // Метка «положил торговец» и окна сделки живут в `GearWorld` — здесь только спрашиваем (14.12).
                if (GearWorld.InTraderWindow || GearWorld.TraderAdded(gi))
                {
                    PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: одежда в ящике торговца, не портим {gi.name}");
                    GearWorld.Forget(gi);
                    continue;
                }
                if (gi.m_InPlayerInventory || gi.m_BeenInPlayerInventory)
                {
                    PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: одежда выдана игроку, не портим {gi.name}");
                    continue;
                }
                gi.ForceWornOut();
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: найденная одежда испорчена {gi.name} ({Where(gi)})");
            }
            catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: одежда мира: " + ex.Message); }
        }
    }

    /// <summary>Где лежит вещь: сцена, цепочка родителей, активность, была ли в контейнере.</summary>
    static string Where(GearItem gi)
    {
        var path = "";
        for (var t = gi.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
        return $"сцена {gi.gameObject.scene.name}, путь /{path}, активна {gi.gameObject.activeInHierarchy}, в контейнере {gi.m_BeenInContainer}";
    }
}
