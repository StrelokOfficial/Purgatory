using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>
/// Торговец, пума и авитаминоз на ЧИСТИЛИЩЕ всегда включены: панель их переключателей при старте забега не показывается.
/// Выбор панели игра пишет в статические флаги менеджеров (s_EnableInNewGame) — ставим их сами.
/// </summary>
[HarmonyPatch(typeof(Panel_SurvivalSettings), nameof(Panel_SurvivalSettings.PrepareToShowSurvivalSettings))]
static class ForcedSurvivalSettings
{
    static void Postfix(GameModeConfig __0, ref bool __result)
    {
        if (__0 == null || __0.name != Mode.ConfigName) return;
        Il2CppTLD.Trader.TraderManager.s_EnableInNewGame = true;
        Il2CppTLD.AI.CougarManager.s_EnableInNewGame = true;
        ScurvyManager.s_EnableInNewGame = true;
        PurgatoryMod.Log.Msg($"PUR выживание: панель скрыта (игра хотела показать: {__result}), торговец, пума, авитаминоз включены");
        __result = false;
    }
}
