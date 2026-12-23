using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using UnityEngine;

namespace Purgatory;

/// <summary>Правило «ЧИСТИЛИЩА» (решение STRELOK 2026-11-11): спальных мешков в мире нет нигде.
/// Запрет ставится там, где игра выбирает вещь: таблицы лута (вещь не выпадает, её вес достаётся остальным)
/// и создание в контейнере. Уже созданное (сцена, раскладчики, старые сохранения) гасится на следующем кадре.
/// Свой крафт, вещи из инвентаря и товары торговца не трогаем: лежанка без «был у игрока» — чужая.</summary>
static class NoBedrolls
{
    static bool InMode => Mode.IsCurrent;

    static readonly Dictionary<string, bool> s_Bedroll = new();
    static readonly HashSet<string> s_Logged = new();

    /// <summary>Спальник — предмет с лежанкой. Статичные кровати и лежанки укрытий без GearItem не в счёт.</summary>
    static bool IsBedroll(GameObject go)
    {
        if (go == null) return false;
        var name = go.name.Replace("(Clone)", "").Trim();
        if (s_Bedroll.TryGetValue(name, out var known)) return known;
        known = go.GetComponent<GearItem>() != null && go.GetComponent<Bed>() != null;
        s_Bedroll[name] = known;
        return known;
    }

    /// <summary>То же по имени заготовки: контейнер получает только имя вещи.</summary>
    static bool IsBedrollName(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        name = name.Replace("(Clone)", "").Trim();
        if (s_Bedroll.TryGetValue(name, out var known)) return known;
        try
        {
            var go = UnityEngine.AddressableAssets.Addressables
                .LoadAssetAsync<GameObject>((Il2CppSystem.Object)(Il2CppSystem.String)name).WaitForCompletion();
            // Запоминаем только реальный ответ игры: временный сбой не должен запрещать вещь навсегда.
            bool result = IsBedroll(go);
            s_Bedroll[name] = result;
            return result;
        }
        catch (Exception ex)
        {
            PurgatoryMod.Log.Warning($"PUR спальники: не проверить {name}: {ex.Message}");
            return false;
        }
    }

    static void LogOnce(string key, string line)
    {
        if (s_Logged.Add(key)) PurgatoryMod.Log.Msg(line);
    }

    /// <summary>Таблицы лута (и контейнеры, и прибой): вещь не выпадает, её вес достаётся остальным.</summary>
    [HarmonyPatch(typeof(LootTableData), nameof(LootTableData.ShouldFilterOutPrefab))]
    static class Table
    {
        static void Postfix(GameObject __0, ref bool __result)
        {
            if (__result || !InMode || !IsBedroll(__0)) return;
            __result = true;
            LogOnce("таблица " + __0.name, $"ЧИСТИЛИЩЕ: спальник не выпадает из таблиц лута ({__0.name})");
        }
    }

    /// <summary>Контейнер: вещь не создаётся — ни из лута, ни из списка сохранения.</summary>
    [HarmonyPatch(typeof(Container), nameof(Container.InstantiateGearPrefabInContainer))]
    static class InContainer
    {
        static bool Prefix(string __0)
        {
            if (!InMode || !IsBedrollName(__0)) return true;
            LogOnce("контейнер " + __0, $"ЧИСТИЛИЩЕ: в контейнере не создаётся спальник ({__0})");
            return false;
        }
    }

    /// <summary>Сцена и раскладчики: каждая созданная лежанка проверяется на следующем кадре — к этому времени
    /// игра уже положила в инвентарь то, что выдала игроку (крафт, консоль, торговец).</summary>
    [HarmonyPatch(typeof(Bed), "Awake")]
    static class Placed
    {
        static void Postfix(Bed __instance)
        {
            if (!InMode || GearWorld.InTraderWindow || __instance == null) return;
            var go = __instance.gameObject;
            // Заготовка из бандла — не вещь в мире: у неё нет сцены (наш крафт-спальник собирается из неё же).
            if (go == null || string.IsNullOrEmpty(go.scene.name)) return;
            var gi = go.GetComponent<GearItem>();
            if (gi == null) return; // статичная кровать
            if (GearWorld.InTraderBox(gi))
            {
                LogOnce("ящик " + gi.name, $"ЧИСТИЛИЩЕ: спальник у торговца (ящик), не трогаем ({gi.name})");
                return;
            }
            PendingGear.Add(gi, "bedroll");
        }
    }

    internal static void Process()
    {
        PendingGear.Each("bedroll", Check);
        // Лежащие в сцене спальники в очередь не попадают (их `Awake` был раньше) — нужен обход сцены.
        // Обход не крутим в цикле (уроки 32 и 67): берём счётчик обходов локации у NoSpawn — он делает ровно
        // два, через 3 и 10 с после входа, и сам ждёт, пока сцена устоится. Дальше новые спальники приходят
        // в очередь через `Bed.Awake`.
        if (!InMode) return;
        string scene;
        try { scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name; }
        catch { return; }
        if (scene != s_Scene) { s_Scene = scene; s_SeenSweeps = 0; }
        int sweeps = NoSpawn.SweepsFor(scene);
        if (sweeps <= s_SeenSweeps) return;
        s_SeenSweeps = sweeps;
        Sweep(scene);
    }

    static string s_Scene;
    static int s_SeenSweeps;

    /// <summary>Один обход сцены. Строка в лог всегда: без неё не видно, работал ли обход (урок 14.11),
    /// и не на что опереться при разборе «фризит на входе».</summary>
    static void Sweep(string scene)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int beds = 0;
        try
        {
            foreach (var bed in UnityEngine.Object.FindObjectsOfType<Bed>())
            {
                if (bed == null) continue;
                beds++;
                var gi = bed.GetComponent<GearItem>();
                if (gi == null) continue; // статичная кровать или лежанка укрытия без GearItem
                Check(gi);
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR спальники: обход сцены: " + ex.Message); }
        watch.Stop();
        PurgatoryMod.Log.Msg($"PUR спальники: обход {scene} №{s_SeenSweeps}: найдено лежанок {beds}, {watch.Elapsed.TotalMilliseconds:0.0} мс");
    }

    static void Check(GearItem gi)
    {
        if (!InMode) return;
        try
        {
            if (gi == null) return;
            // Торговец — раньше флагов инвентаря: его награда может лежать в ящике обмена, ещё не у игрока.
            if (GearWorld.InTraderWindow) return;
            if (GearWorld.TakeAllowed(gi))
            {
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: спальник торговца оставлен ({gi.name})");
                return;
            }
            if (GearWorld.InTraderBox(gi))
            {
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: спальник в ящике торговца оставлен ({gi.name})");
                return;
            }
            if (gi.m_InPlayerInventory || gi.m_BeenInPlayerInventory || gi.m_HasBeenOwnedByPlayer) return;
            // Гасить мало: SetActive(false) оставляет видимый, но неподбираемый объект (урок 14.11).
            // Убираем целиком, чтобы вещь не попадала и в тасовку лута.
            PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: спальный мешок убран {gi.name} ({GearWorld.Where(gi)})");
            UnityEngine.Object.Destroy(gi.gameObject);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: спальники: " + ex.Message); }
    }
}
