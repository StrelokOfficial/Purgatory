using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>Свой пункт в меню выбора сложности: перед «Своей сложностью», картинка — копия картинки основы.</summary>
[HarmonyPatch(typeof(Panel_SelectExperience), nameof(Panel_SelectExperience.ConfigureMenu))]
static class AddMenuItem
{
    static void Prefix(Panel_SelectExperience __instance)
    {
        var items = __instance.m_MenuItems;
        if (items == null || Mode.Config == null) return;
        Panel_SelectExperience.XPModeMenuItem baseItem = null;
        int insertAt = items.Count;
        for (int i = 0; i < items.Count; i++)
        {
            var cfg = items[i].m_SandboxConfig;
            if (cfg == null) continue;
            if (cfg.name == Mode.ConfigName) return;
            if (cfg.name == "Interloper") baseItem = items[i];
            if (cfg.name == "Custom") insertAt = i;
        }
        if (baseItem == null) { PurgatoryMod.Log.Warning("В меню нет «Незваного гостя»: пункт ЧИСТИЛИЩЕ не добавлен"); return; }

        var item = new Panel_SelectExperience.XPModeMenuItem();
        item.m_SandboxConfig = Mode.Config;
        item.m_PlayOnSelect = baseItem.m_PlayOnSelect;
        item.m_PlayOnDeselect = baseItem.m_PlayOnDeselect;
        if (baseItem.m_Display != null)
        {
            var display = UnityEngine.Object.Instantiate(baseItem.m_Display, baseItem.m_Display.transform.parent);
            display.name = Mode.ConfigName;
            display.SetActive(false);
            item.m_Display = display;
        }
        items.Insert(insertAt, item);
        // Значок режима в карточке: он живёт внутри узла этой карточки, поэтому подменяем картинку всему узлу.
        ModeIcon.ApplyIn(item.m_Display);
        PurgatoryMod.Log.Msg($"Пункт ЧИСТИЛИЩЕ добавлен в меню, позиция {insertAt}");
    }

    static void Postfix(Panel_SelectExperience __instance)
    {
        var items = __instance.m_MenuItems;
        if (items == null) return;
        for (int i = 0; i < items.Count; i++)
            PurgatoryMod.Log.Msg($"PUR menu[{i}] cfg={(items[i].m_SandboxConfig == null ? "null" : items[i].m_SandboxConfig.name)}");
        // Ключи локализации подписей карточки — после работы игры: она ставит свои ключи из префаба
        // в теле ConfigureMenu, и запись в Prefix до неё не доживала.
        var mine = CardAnim.Mine(__instance);
        if (mine != null) MenuTexts.ApplyToCard(mine.m_Display);
    }
}

/// <summary>Тексты мода на языке игры: русский и английский вшиты, другие языки — файлами (`Core\Loc.cs`).</summary>
[HarmonyPatch(typeof(Localization), nameof(Localization.Get))]
static class LocGet
{
    static readonly HashSet<string> s_Seen = new();

    static void Postfix(string __0, ref string __result)
    {
        var t = LocTable.Get(__0);
        if (t != null) __result = t;
        // Разведка: какие ключи наших названий игра спрашивает — видно, откуда берётся слово состояния.
        if (__0 != null && __0.StartsWith("CHI_") && s_Seen.Add(__0))
            PurgatoryMod.Log.Msg($"PUR LOC {__0} → {(__result == null || __result.Length == 0 ? "нет" : __result)}");
    }
}

[HarmonyPatch(typeof(Localization), nameof(Localization.Exists))]
static class LocExists
{
    static void Postfix(string __0, ref bool __result)
    {
        if (LocTable.Exists(__0)) __result = true;
    }
}
