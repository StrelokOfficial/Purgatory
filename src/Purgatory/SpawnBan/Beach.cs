using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>На «ЧИСТИЛИЩЕ» прибой не выносит на берег трупы людей и туши зверей (вокруг них раскладываются перья).
/// Остальные крупные предметы прибоя (лодки, ящики, чемоданы…) и мелочь — как в игре.
/// Труп узнаём по заготовке предмета: туша (BodyHarvest) или контейнер-труп; имя corpse/carcass — запасная проверка.</summary>
static class NoBeachCorpses
{
    static bool InMode => Mode.IsCurrent;
    static readonly Dictionary<string, bool> s_Cache = new();

    /// <summary>ТЕСТ: true — из крупного прибой выносит только предметы с контейнерами, и на все места берега.</summary>
    internal const bool TestContainersOnly = false;

    internal static bool IsCorpse(GameObject go)
    {
        if (go == null) return false;
        if (go.GetComponentInChildren<BodyHarvest>(true) != null) return true;
        foreach (var box in go.GetComponentsInChildren<Container>(true)) if (box.m_IsCorpse) return true;
        var n = go.name;
        return n.Contains("corpse", StringComparison.OrdinalIgnoreCase) || n.Contains("carcass", StringComparison.OrdinalIgnoreCase);
    }

    static bool IsCorpse(UnityEngine.AddressableAssets.AssetReference r)
    {
        var key = r?.AssetGUID;
        if (string.IsNullOrEmpty(key)) return false;
        if (s_Cache.TryGetValue(key, out var v)) return v;
        string name = "?";
        try
        {
            var go = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(r.RuntimeKey).WaitForCompletion();
            name = go == null ? "null" : go.name;
            v = IsCorpse(go) || (TestContainersOnly && go != null && go.GetComponentsInChildren<Container>(true).Length == 0);
        }
        catch (Exception ex) { PurgatoryMod.Log.Error($"PUR прибой: не загрузить {key}: {ex.Message}"); }
        s_Cache[key] = v;
        PurgatoryMod.Log.Msg($"PUR прибой: {name} — {(v ? "труп, на берег не выносится" : "можно")}");
        return v;
    }

    [HarmonyPatch(typeof(BeachcombingBigItemTableData), nameof(BeachcombingBigItemTableData.ShouldFilterOutItem))]
    static class TableFilter
    {
        static void Postfix(AssetReferenceCustomSpawnedItem __0, ref bool __result)
        {
            if (!__result && InMode && IsCorpse(__0)) __result = true;
        }
    }

    [HarmonyPatch(typeof(BeachcombingBigItemLocation), nameof(BeachcombingBigItemLocation.IsReferenceAllowed))]
    static class LocationFilter
    {
        static void Postfix(UnityEngine.AddressableAssets.AssetReference __0, ref bool __result)
        {
            if (__result && InMode && IsCorpse(__0)) __result = false;
        }
    }
}

/// <summary>На «ЧИСТИЛИЩЕ» лут прибоя — россыпью (раскладчики прибоя) и в контейнерах крупных предметов (шкафчики, чемоданы,
/// сундук, рюкзак, рыбацкая лодка): одежда и обувь испорчены (0%), запрещённая еда и лекарства убираются (место не заполняется).
/// Таблицы лута общие со всей игрой, поэтому правим не таблицы, а то, что прибой создал. Вещи игрока в таком контейнере не трогаем.</summary>
static class BeachLoot
{
    static bool InMode => Mode.IsCurrent;

    /// <summary>Решение пользователя (2026-11-04): из еды и лекарств прибоя остаются только кижуч, окунь, рогоз и лишайник;
    /// перьев, древков, наконечников и спичек нет.</summary>
    static readonly HashSet<string> s_Banned = new()
    {
        "GEAR_MRE", "GEAR_PeanutButter", "GEAR_CoffeeTin", "GEAR_CannedSardines", "GEAR_Water500ml", "GEAR_Water1000ml",
        "GEAR_SodaGrape", "GEAR_BeefJerky", "GEAR_Soda", "GEAR_SodaOrange", "GEAR_GranolaBar", "GEAR_MapleSyrup",
        "GEAR_DogFood", "GEAR_PinnacleCanPeaches", "GEAR_CannedBeans", "GEAR_Crackers", "GEAR_TomatoSoupCan",
        "GEAR_GreenTeaPackage", "GEAR_KetchupChips", "GEAR_CandyBar", "GEAR_EnergyBar", "GEAR_SodaEnergy",
        "GEAR_BottleAntibiotics", "GEAR_BottleHydrogenPeroxide", "GEAR_BottlePainKillers", "GEAR_HeavyBandage",
        "GEAR_WaterPurificationTablets", "GEAR_EmergencyStim",
        // Решение пользователя (2026-11-04): с прибоя нет материалов для стрел и спичек.
        "GEAR_CrowFeather", "GEAR_ArrowShaft", "GEAR_ArrowHead", "GEAR_WoodMatches", "GEAR_PackMatches",
    };

    static bool IsBanned(string name)
    {
        if (name == null) return false;
        name = name.Replace("(Clone)", "").Trim();
        if (TestBanAllButClothing) return !IsClothing(name);
        return s_Banned.Contains(name);
    }

    /// <summary>ТЕСТ: true — с прибоя убирается всё, кроме одежды (проверка, что все пути удаления работают).</summary>
    static readonly bool TestBanAllButClothing = false;
    static readonly Dictionary<string, bool> s_ClothingCache = new();

    static bool IsClothing(string name)
    {
        if (s_ClothingCache.TryGetValue(name, out var v)) return v;
        try
        {
            var go = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.Object)(Il2CppSystem.String)name).WaitForCompletion();
            v = go != null && go.GetComponent<ClothingItem>() != null;
        }
        catch { v = false; }
        return s_ClothingCache[name] = v;
    }

    static void Ruin(GearItem gi, string from)
    {
        if (gi == null || gi.GetComponent<ClothingItem>() == null || gi.IsWornOut()) return;
        if (WorldClothing.Keep(gi))
        {
            PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: исключение, не портим с прибоя {gi.name} ({from})");
            return;
        }
        gi.ForceWornOut();
        PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: одежда с прибоя испорчена {gi.name} ({from})");
    }

    // GetComponentInParent<T>(true) на типах прибоя падает в Il2CppInterop (VerificationException) — только вариант без флага.
    internal static bool IsBeach(Component c) =>
        c != null && (c.GetComponentInParent<BeachcombingSpawner>() != null || c.GetComponentInParent<BeachcombingBigItemLocation>() != null);

    /// <summary>Россыпью: вещь только что создана раскладчиком прибоя.</summary>
    [HarmonyPatch(typeof(RadialObjectSpawner), nameof(RadialObjectSpawner.SpawnPending))]
    static class Spawned
    {
        static void Postfix(RadialObjectSpawner __instance, GameObject __result)
        {
            if (__result == null || !InMode || !IsBeach(__instance)) return;
            Ruin(__result.GetComponent<GearItem>(), "россыпью");
        }
    }

    /// <summary>Россыпью, запасной слой: раз в 2 с обходим разложенное прибоем (ловит и восстановленное из сохранения).</summary>
    internal static void Sweep()
    {
        if (!InMode) return;
        var all = BeachcombingSpawner.s_Instances;
        if (all == null) return;
        foreach (var b in all)
        {
            if (b == null) continue;
            if (NoBeachCorpses.TestContainersOnly && b.m_BigItemLocations != null)
                b.m_MinBigItemsToSpawn = b.m_MaxBigItemsToSpawn = b.m_BigItemLocations.Count;
            if (b.m_ChildSpawners == null) continue;
            foreach (var s in b.m_ChildSpawners)
            {
                if (s == null || s.m_Spawns == null) continue;
                // Мёртвые зайцы с прибоя остаются (решение пользователя: перьев не дают).
                // Запрещённое не удаляем (правило — запрет выпадения в таблице), только сообщаем о дыре.
                foreach (var go in s.m_Spawns)
                {
                    if (go == null) continue;
                    if (IsBanned(go.name)) Warn(go.name, "россыпью, " + s.name);
                    else Ruin(go.GetComponent<GearItem>(), "россыпью, обход");
                }
            }
        }
    }

    /// <summary>Контейнер прибоя: портим только вещи, появившиеся в этом вызове (игра создаёт содержимое один раз).</summary>
    static HashSet<int> Before(Container c)
    {
        if (!InMode || !IsBeach(c)) return null;
        var list = new Il2CppSystem.Collections.Generic.List<GearItem>();
        c.GetItems(list);
        var ids = new HashSet<int>();
        foreach (var g in list) if (g != null) ids.Add(g.GetInstanceID());
        return ids;
    }

    static void After(Container c, HashSet<int> before)
    {
        if (before == null) return;
        var list = new Il2CppSystem.Collections.Generic.List<GearItem>();
        c.GetItems(list);
        foreach (var g in list)
        {
            if (g == null || before.Contains(g.GetInstanceID())) continue;
            if (IsBanned(g.name)) Warn(g.name, "контейнер " + c.name);
            else Ruin(g, "контейнер " + c.name);
        }
        // Запрет: игра выбрала содержимое, но вещи ещё не созданы (создаются при открытии) — вычёркиваем имя из выбора.
        var names = c.m_GearToInstantiate;
        if (names != null)
            for (int i = names.Count - 1; i >= 0; i--)
                if (IsBanned(names[i]))
                {
                    PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: в контейнер прибоя не попадёт {names[i]} ({c.name})");
                    names.RemoveAt(i);
                }
    }

    /// <summary>Запрет в момент создания вещи в контейнере прибоя (игра может наполнять контейнер сразу при открытии, минуя список имён).</summary>
    [HarmonyPatch(typeof(Container), nameof(Container.InstantiateGearPrefabInContainer))]
    static class CreateOne
    {
        static bool Prefix(Container __instance, string __0)
        {
            if (NoBeachCorpses.TestContainersOnly && InMode && IsBeach(__instance))
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ ТЕСТ: в контейнере прибоя создаётся {__0} ({__instance.name})");
            if (!InMode || !IsBanned(__0) || !IsBeach(__instance)) return true;
            PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: в контейнер прибоя не попадёт {__0} ({__instance.name}, создание)");
            return false;
        }
    }

    static readonly HashSet<string> s_Warned = new();
    static void Warn(string name, string where)
    {
        if (s_Warned.Add(name + where))
            PurgatoryMod.Log.Warning($"ЧИСТИЛИЩЕ: ВНИМАНИЕ, запрещённое появилось на прибое: {name} ({where}) — дыра в запрете");
    }

    /// <summary>Мелочь берега: таблицы TideLine — только прибоя, поэтому запрещённое отсеиваем прямо в таблице, тем же путём,
    /// каким игра отсеивает вырезанное на «Незваном госте»: вещь не выпадает, её вес достаётся остальным.</summary>
    [HarmonyPatch(typeof(LootTableData), nameof(LootTableData.ShouldFilterOutPrefab))]
    static class TideTableFilter
    {
        static void Postfix(LootTableData __instance, GameObject __0, ref bool __result)
        {
            if (__result || __0 == null || !InMode) return;
            var t = __instance.name;
            if (t != "LootTableTideLine" && t != "LootTableTideLineBlizzard") return;
            if (!IsBanned(__0.name)) return;
            __result = true;
            if (s_Warned.Add("filter" + t + __0.name)) PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: в таблице {t} не выпадает {__0.name}");
        }
    }

    [HarmonyPatch(typeof(Container), nameof(Container.InstantiateContents))]
    static class Instantiate
    {
        static void Prefix(Container __instance, out HashSet<int> __state) => __state = Before(__instance);
        static void Postfix(Container __instance, HashSet<int> __state) => After(__instance, __state);
    }

    [HarmonyPatch(typeof(Container), nameof(Container.PopulateContents))]
    static class Populate
    {
        static void Prefix(Container __instance, out HashSet<int> __state) => __state = Before(__instance);
        static void Postfix(Container __instance, HashSet<int> __state) => After(__instance, __state);
    }
}
