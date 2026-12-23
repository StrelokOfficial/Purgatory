using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>Игра пересобирает список режимов перед загрузкой и сразу восстанавливает сохранение: наш режим должен быть в списке.</summary>
[HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.RestoreGlobalData))]
static class ModeBeforeRestore
{
    static void Prefix() => Mode.TryRegister();
}

/// <summary>Корень ошибки трекера исследований: читая сохранение «ЧИСТИЛИЩА», игра не узнаёт режим и вызывает
/// SetGameModeConfig(пусто) — это уничтожает службу заданий, граф которой уже держит TrackableItemsManager
/// (NullReferenceException в WaitForResearchSet), и ломало восстановление сцены (полка проваливалась под пол).
/// Пока читается наше сохранение, сброс на пустой/чужой режим блокируем: режим и служба остаются те же.</summary>
[HarmonyPatch(typeof(ExperienceModeManager), nameof(ExperienceModeManager.SetGameModeConfig))]
static class KeepModeWhileLoading
{
    internal static bool s_LoadingOurs;

    static bool Prefix(GameModeConfig __0)
    {
        if (!s_LoadingOurs) return true;
        bool block = __0 == null || __0.name != Mode.ConfigName;
        if (block) PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: при чтении сохранения сброс режима на «{__0?.name ?? "пусто"}» заблокирован");
        return !block;
    }
}

[HarmonyPatch(typeof(ExperienceModeManager), nameof(ExperienceModeManager.Deserialize))]
static class ModeBeforeModeRestore
{
    static void Prefix(string __0, out GameModeConfig __state)
    {
        KeepModeWhileLoading.s_LoadingOurs = __0 != null && __0.Contains("\"" + Mode.ConfigName + "\"");
        Mode.TryRegister();
        __state = ExperienceModeManager.s_CurrentGameMode;
    }

    /// <summary>Запасной слой: если режим всё же сброшен — вернуть ту же ссылку (без пересоздания службы заданий);
    /// SetGameModeConfig — только если режима не было вовсе.</summary>
    static void Postfix(ExperienceModeManager __instance, string __0, GameModeConfig __state)
    {
        if (__0 == null || !__0.Contains("\"" + Mode.ConfigName + "\"")) return;
        var cur = ExperienceModeManager.s_CurrentGameMode;
        if (cur == null || cur.name != Mode.ConfigName)
        {
            if (__state != null && __state.name == Mode.ConfigName) ExperienceModeManager.s_CurrentGameMode = __state;
            else __instance.SetGameModeConfig(Mode.Ensure());
            cur = ExperienceModeManager.s_CurrentGameMode;
        }
        // Служба заданий (предметы-исследования): без неё загрузка вещей сцены падает в MissionObjectIdentifier.
        if (cur != null && cur.m_MissionServicesManager == null)
        {
            try { cur.CreateMissionServicesManager(); }
            catch (Exception ex) { PurgatoryMod.Log.Error("Служба заданий не создалась: " + ex.Message); }
        }
        PurgatoryMod.Log.Msg($"Режим сохранения выставлен: {cur?.name}, служба заданий {(cur?.m_MissionServicesManager == null ? "НЕТ" : "есть")}");
    }

    /// <summary>Флаг снимается при любом исходе чтения, в том числе на исключении внутри Deserialize: раньше он
    /// снимался только в хвосте Postfix, и после упавшего чтения оставался взведённым до перезапуска — сторож
    /// блокировал сброс режима уже вне загрузки, и забег на чужом режиме не получал свою службу заданий.</summary>
    static void Finalizer() => KeepModeWhileLoading.s_LoadingOurs = false;
}

/// <summary>Меню загрузки открывается — наш режим уже в списке: без двухсекундного окна, когда игра пересобрала
/// список, а мод ещё не вернул режим. (Дописывать режим на каждый запрос списка нельзя: ломает загрузку.)</summary>
[HarmonyPatch(typeof(Panel_ChooseSandbox), nameof(Panel_ChooseSandbox.Enable))]
static class KeepModeInList
{
    static void Prefix() => Mode.TryRegister();
}

/// <summary>Меню загрузки строит карточки по списку сложностей: если наш режим к этому моменту выпал
/// из списка, карточки для забегов на ЧИСТИЛИЩЕ не будет вовсе (STRELOK, 06.12). Поэтому возвращаем режим
/// прямо перед сборкой карточек и перед настройкой меню.</summary>
[HarmonyPatch(typeof(Panel_ChooseSandbox), nameof(Panel_ChooseSandbox.AddSavesOfTypeToMenu))]
static class KeepModeWhenBuildingCards
{
    static void Prefix() => Mode.TryRegister();
}

[HarmonyPatch(typeof(Panel_ChooseSandbox), nameof(Panel_ChooseSandbox.ConfigureMenu))]
static class KeepModeWhenConfiguring
{
    static void Prefix() => Mode.TryRegister();
}

[HarmonyPatch(typeof(ExperienceModeManager), nameof(ExperienceModeManager.GetGameModeFromName))]
static class LogModeLookup
{
    static void Postfix(string __0, ref GameModeConfig __result)
    {
        if (__result != null || __0 != Mode.ConfigName) return;
        __result = Mode.Ensure();
        PurgatoryMod.Log.Msg($"Режим {Mode.ConfigName} не нашёлся по имени: {(__result == null ? "подставить не удалось" : "подставлен свой конфиг")}");
    }
}
