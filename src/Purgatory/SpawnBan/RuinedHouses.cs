using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace Purgatory;

/// <summary>На «ЧИСТИЛИЩЕ» дома не горят (решение STRELOK 2026-12-14: «чтобы на нашей сложности этот алгоритм вообще
/// не ломал дома»). В игре дома стоят группами `RandomSpawnObject` (`Design/RandomSpawnStructures/RandomBurned*`):
/// у группы несколько вариантов со сгоревшими домами (Burnt), и игра включает один из них случайно, а число — по
/// сложности (`m_NumObjectsToEnable*`). В тех же точках у группы есть целый вариант — `m_OldSaveObject`, им игра
/// подменяет раскладку в старых сохранениях (`CheckForSpawnInOldSaves`). Мы на своём режиме ставим именно его.
/// Разведка 14.12 (UnityPy, все 319 сцен игры + TFTFT + IronRoad): у групп озера, «ночных» домов, северного и южного
/// города, набережной, кабин и LogSort целый вариант есть и сгоревших в нём 0. У милтонской `Houses_Random`
/// и у `notForMisery/Town` целого варианта нет — их не трогаем и пишем об этом строку в лог.</summary>
static class RuinedHouses
{
    static bool InMode => Mode.IsCurrent;
    static readonly HashSet<string> s_Logged = new();

    static string PathOf(Transform t)
    {
        var p = t.name;
        for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    static bool IsBurntName(string n) => n != null && n.IndexOf("Burnt", StringComparison.Ordinal) >= 0;

    /// <summary>Сгоревшие дома в варианте лежат его прямыми детьми (второй уровень — LOD-копии того же префаба).</summary>
    static bool VariantHasBurnt(GameObject v)
    {
        var tr = v.transform;
        for (var i = 0; i < tr.childCount; i++)
        {
            var c = tr.GetChild(i);
            if (c == null) continue;
            if (IsBurntName(c.name)) return true;
            for (var j = 0; j < c.childCount; j++)
            {
                var cc = c.GetChild(j);
                if (cc != null && IsBurntName(cc.name)) return true;
            }
        }
        return false;
    }

    /// <summary>Сгоревшее где-нибудь внутри варианта — для проверки самого целого варианта по имени корня мало.</summary>
    static bool HasBurntInside(GameObject v)
    {
        if (v == null) return false;
        foreach (var t in v.GetComponentsInChildren<Transform>(true))
            if (t != null && IsBurntName(t.name)) return true;
        return false;
    }

    static void LogOnce(string key, string msg)
    {
        if (!s_Logged.Add(key)) return;
        PurgatoryMod.Log.Msg(msg);
    }

    internal static void Process(RandomSpawnObject s)
    {
        try
        {
            if (!InMode || s == null || s.gameObject == null) return;
            var path = PathOf(s.transform);
            // Только группы домов: у трупов и мусора встречаются объекты с «Burnt» в имени, их не касаемся.
            if (path.IndexOf("RandomSpawnStructures", StringComparison.Ordinal) < 0
                && path.IndexOf("Houses_Random", StringComparison.Ordinal) < 0) return;
            var list = s.m_ObjectList;
            if (list == null || list.Length == 0) return;

            var anyBurnt = false;
            foreach (var v in list)
                if (v != null && VariantHasBurnt(v)) { anyBurnt = true; break; }
            if (!anyBurnt) return; // предметы и целые группы не трогаем

            // Загруженное сохранение уже имеет свой дом и своё содержимое: менять вариант нельзя — выключенный
            // сгоревший дом отдал бы свою добычу, а включённый целый принёс бы свежую (дюп). Правило работает
            // только там, где игра ещё не записала выбор группы в сейв (новый забег, первый вход в локацию).
            if (s.m_HadSaveData)
            {
                LogOnce(path, $"PUR руины: {path} — дом уже в сохранении, не трогаю");
                return;
            }

            var whole = s.m_OldSaveObject;
            if (whole == null || HasBurntInside(whole))
            {
                // Целого варианта нет (Милтон `Houses_Random`, город Озера `notForMisery/Town`): обугленные дома
                // остаются как есть — гасить их значит оставить на их месте пустоту.
                LogOnce(path, $"PUR руины: {path} — целого варианта нет, оставлено как в игре");
                return;
            }

            foreach (var v in list)
                if (v != null && v != whole && v.activeSelf) v.SetActive(false);
            if (!whole.activeSelf) whole.SetActive(true);
            LogOnce(path, $"PUR руины: {path} → целый вариант {whole.name}");
        }
        catch (Exception ex)
        {
            PurgatoryMod.Log.Warning("PUR руины (замена на целый вариант): " + ex.Message);
        }
    }

    /// <summary>Раскладчик сцены включает варианты в Start/Initialize, при загрузке сохранения и при перебросе
    /// (`MaybeReroll`) — после каждого из этих методов проверяем группу снова, как это делает `NoCarcasses`.</summary>
    [HarmonyPatch]
    static class AfterSpawn
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            var t = typeof(RandomSpawnObject);
            foreach (var n in new[] { nameof(RandomSpawnObject.Start), nameof(RandomSpawnObject.Initialize),
                nameof(RandomSpawnObject.CheckForSpawnInOldSaves), nameof(RandomSpawnObject.MaybeReroll),
                nameof(RandomSpawnObject.ActivateRandomObject), nameof(RandomSpawnObject.LoadObject) })
                yield return AccessTools.Method(t, n);
        }
        static void Postfix(RandomSpawnObject __instance) => Process(__instance);
    }

    /// <summary>На типе Interloper игра сама выключает целые дома в CoastalRegion (`DisableObjectForXPMode`,
    /// режимы 9 и 18): два `STRSPAWN_LakeCabinD_Prefab` (интерьеры `LakeCabinD`/`FishingCabinD`) и статический
    /// `STRSPAWN_HouseExteriorE_Prefab` (дом `CoastalHouseE`, узел (941.6, 48.2, 502.9), вход — триггер
    /// (944.4, 49.5, 504.0); 25.12 STRELOK: на «Сталкере» дом есть, на нашем исчез). Сгоревшие копии в `Nightmare_burnt`
    /// наше правило гасит, поэтому без возврата целых на их месте остаётся пусто (STRELOK, 24.12: «исчезли полностью»).
    /// Остальные `DisableObjectForXPMode` (лут, снег, маркеры, `PreHarvest`) не трогаем.</summary>
    static bool KeepWholeHouse(DisableObjectForXPMode d)
    {
        if (d == null || !InMode) return false;
        var go = d.gameObject;
        if (go == null) return false;
        var name = go.name;
        if (name != "STRSPAWN_LakeCabinD_Prefab" && name != "STRSPAWN_HouseExteriorE_Prefab") return false;
        var scene = go.scene.name;
        if (string.IsNullOrEmpty(scene) || !scene.StartsWith("CoastalRegion", StringComparison.Ordinal)) return false;
        var path = PathOf(d.transform);
        LogOnce("whole:" + path, $"PUR руины: {path} — целый дом оставлен включённым (на Interloper его прячет DisableObjectForXPMode)");
        return true;
    }

    [HarmonyPatch(typeof(DisableObjectForXPMode), nameof(DisableObjectForXPMode.ShouldDisableForCurrentMode))]
    static class KeepCabins
    {
        static bool Prefix(DisableObjectForXPMode __instance, ref bool __result)
        {
            if (!KeepWholeHouse(__instance)) return true;
            __result = false;
            return false;
        }
    }
}
