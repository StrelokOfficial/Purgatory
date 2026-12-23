using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>На «ЧИСТИЛИЩЕ» нет туш зверей, разложенных сценой (олени, лоси, волки, кролики): и одиночных, и из групп,
/// которые включает раскладчик (SecretSpots, Corpse_Group). Туша сцены — BodyHarvest не из Instantiate (имя без «(Clone)»),
/// без BaseAi или созданный раскладчиком сцены. Звери, умершие в забеге (WILDLIFE_*(Clone) с BaseAi), и туши, восстановленные из сохранения, не трогаем.
/// Убираем штатно (BodyHarvestManager.Destroy) в первом Update активной туши: ловит и позднее включение группой.</summary>
static class NoSceneCarcasses
{
    static bool InMode => Mode.IsCurrent;
    static int s_FromSave;
    static readonly HashSet<int> s_Scene = new();
    /// <summary>Уже проверяли немаркированную тушу — не дёргать компоненты каждый кадр.</summary>
    static readonly HashSet<int> s_Checked = new();

    static string PathOf(Transform t)
    {
        var p = t.name;
        for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    static bool HasAi(BodyHarvest bh) =>
        bh.GetComponentInParent<BaseAi>() != null || bh.GetComponentInChildren<BaseAi>(true) != null;

    /// <summary>Имя туши сцены: `CORPSE_Deer`, `CORPSE_Doe`, `CORPSE_Wolf`… (в т.ч. с `(Clone)`).
    /// Живой зверь, убитый в забеге, — `WILDLIFE_*`; его не трогаем.</summary>
    static bool IsCorpseName(string n) => !string.IsNullOrEmpty(n) && n.StartsWith("CORPSE_");

    [HarmonyPatch(typeof(BodyHarvestManager), nameof(BodyHarvestManager.InstantiateBodyHarvestGameObject))]
    static class FromSave
    {
        static void Prefix() => s_FromSave++;
        static void Finalizer() => s_FromSave--;
    }

    /// <summary>Раскладчик сцены при повторном входе перебрасывает выбор или создаёт запасную тушу из заготовки
    /// (m_OldSaveObject, имя «(Clone)»), если ни одна туша группы не активна: всё, что рождается внутри него, — тоже туши сцены.</summary>
    static int s_InSpawner;

    [HarmonyPatch]
    static class InSpawner
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            var t = typeof(RandomSpawnObject);
            foreach (var n in new[] { nameof(RandomSpawnObject.Start), nameof(RandomSpawnObject.Initialize),
                nameof(RandomSpawnObject.CheckForSpawnInOldSaves), nameof(RandomSpawnObject.MaybeReroll),
                nameof(RandomSpawnObject.ActivateRandomObject), nameof(RandomSpawnObject.LoadObject) })
                yield return AccessTools.Method(t, n);
        }
        static void Prefix() => s_InSpawner++;
        static void Finalizer() => s_InSpawner--;
    }

    [HarmonyPatch(typeof(BodyHarvest), nameof(BodyHarvest.Awake))]
    static class Awake
    {
        static void Prefix(BodyHarvest __instance)
        {
            if (HasAi(__instance)) return;
            bool saved = s_FromSave > 0;
            // 23.12, Волчья гора: после того как правило уничтожило выбранные раскладчиком туши, он при следующем
            // входе включил остальные, а две (Chasm) успели попасть в сохранение и восстанавливались как «из
            // сохранения» — старый `return` их пропускал, и они оставались в мире. Туши сцены `CORPSE_*` убираем
            // независимо от того, пришли они из сцены или из сохранения; прочие сохранённые туши не трогаем.
            if (saved && !IsCorpseName(__instance.name)) return;
            if (__instance.name.Contains("(Clone)"))
            {
                if (!saved && s_InSpawner == 0)
                {
                    if (__instance.GetComponent<GearItem>() == null)
                        PurgatoryMod.Log.Msg($"PUR туша-клон вне раскладчика {PathOf(__instance.transform)} {__instance.transform.position}");
                    return;
                }
                if (!saved) PurgatoryMod.Log.Msg($"PUR раскладчик создал тушу {__instance.name} {__instance.transform.position}");
            }
            if (saved)
                PurgatoryMod.Log.Msg($"PUR туша сцены из сохранения — убираю {PathOf(__instance.transform)} {__instance.transform.position}");
            s_Scene.Add(__instance.GetInstanceID());
        }
    }

    [HarmonyPatch(typeof(BodyHarvest), nameof(BodyHarvest.Update))]
    static class Update
    {
        static bool Prefix(BodyHarvest __instance)
        {
            if (!InMode) return true;
            int id = __instance.GetInstanceID();
            bool marked = s_Scene.Remove(id);
            if (!marked)
            {
                // Страховка на случай, когда Awake туши не пометил (поздний клон раскладчика и т. п.): активная
                // туша сцены без зверя убирается здесь же. Чужие BodyHarvest проверяем не чаще одного раза.
                if (!s_Checked.Add(id) || HasAi(__instance) || !IsCorpseName(__instance.name)) return true;
                PurgatoryMod.Log.Msg($"PUR туша сцены без метки — убираю {PathOf(__instance.transform)} {__instance.transform.position}");
            }
            else
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: туша сцены убрана {PathOf(__instance.transform)} {__instance.transform.position}");
            if (__instance.GetComponent<GearItem>() != null) UnityEngine.Object.Destroy(__instance.gameObject);
            else BodyHarvestManager.Destroy(__instance);
            return false;
        }
    }
}
