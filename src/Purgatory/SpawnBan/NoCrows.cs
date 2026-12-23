using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>На «ЧИСТИЛИЩЕ» у человеческих трупов (контейнер с меткой m_IsCorpse) нет ворон и радиального спавна (перья).
/// Решается на уровне компонентов: при любой загрузке сцены и переходе между сценами. Туши зверей не трогаем.</summary>
static class NoCrowsOnHumans
{
    static bool InMode => Mode.IsCurrent;

    /// <summary>Компонент стоит на человеческом трупе или внутри него.</summary>
    public static bool OnHumanCorpse(Component c)
    {
        if (c == null || !InMode) return false;
        var box = c.GetComponentInParent<Container>();
        return box != null && box.m_IsCorpse;
    }

    internal static bool IsFeatherSpawner(RadialObjectSpawner s)
    {
        if (s.m_ObjectToSpawn != null && s.m_ObjectToSpawn.name.Contains("Feather")) return true;
        if (s.m_LootTableData != null && s.m_LootTableData.name.Contains("Feather")) return true;
        if (s.m_Spawns != null) foreach (var g in s.m_Spawns) if (g != null && g.name.Contains("Feather")) return true;
        return false;
    }

    /// <summary>Отключаем только раскладчики перьев на трупе: другие (если найдутся в других регионах) не трогаем.</summary>
    static bool HumanFeathers(RadialObjectSpawner s) => OnHumanCorpse(s) && IsFeatherSpawner(s);

    static void Clear(RadialObjectSpawner s)
    {
        if (s.m_Spawns != null && s.m_Spawns.Count > 0) s.ReleaseSpawnedObjectsToPool();
    }

    [HarmonyPatch(typeof(Carrion), nameof(Carrion.Start))]
    static class CarrionStart
    {
        static bool Prefix(Carrion __instance)
        {
            if (!OnHumanCorpse(__instance)) return true;
            __instance.enabled = false;
            PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: вороны над {__instance.name} отключены");
            return false;
        }
    }

    [HarmonyPatch(typeof(Carrion), nameof(Carrion.Create))]
    static class CarrionCreate
    {
        static bool Prefix(Carrion __instance) => !OnHumanCorpse(__instance);
    }

    [HarmonyPatch(typeof(RadialObjectSpawner), nameof(RadialObjectSpawner.Start))]
    static class SpawnerStart
    {
        static void Postfix(RadialObjectSpawner __instance)
        {
            if (!HumanFeathers(__instance)) return;
            Clear(__instance);
            // Разложенное из сохранения игра восстанавливает позже Start: снимаем ещё раз через 10 с.
            // (Патч на RadialObjectSpawner.Deserialize роняет игру на старте.)
            MelonCoroutines.Start(ClearLater(__instance));
            PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: перья у {__instance.transform.parent?.name} отключены");
        }

        static IEnumerator ClearLater(RadialObjectSpawner s)
        {
            yield return new WaitForSeconds(10f);
            if (s != null) Clear(s);
        }
    }

    [HarmonyPatch(typeof(RadialObjectSpawner), nameof(RadialObjectSpawner.ShouldAttemptSpawning))]
    static class SpawnerTry
    {
        static void Postfix(RadialObjectSpawner __instance, ref bool __result)
        {
            if (!HumanFeathers(__instance)) return;
            Clear(__instance);
            __result = false;
        }
    }

    [HarmonyPatch(typeof(RadialObjectSpawner), nameof(RadialObjectSpawner.SpawnAttemptAllNoVisChecks))]
    static class SpawnerAll
    {
        static bool Prefix(RadialObjectSpawner __instance) => !HumanFeathers(__instance);
    }
}
