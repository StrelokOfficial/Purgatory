using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gear;

namespace Purgatory;

/// <summary>
/// Название предмета по состоянию. Игра берёт его так: от ключа названия отрезает «_Name»
/// и добавляет хвост состояния — у донора получается «GAMEPLAY_WoolSocks_Decent» → «Приличные шерстяные носки».
/// У наших предметов ключ «CHI_VI_NAME», хвост не подставляется, и название при любом состоянии одно.
/// Считаем по тем же диапазонам сами: слово согласуем с названием по роду и числу.
/// </summary>
[HarmonyPatch(typeof(GearItemData), nameof(GearItemData.GetDisplayNameWithCondition))]
static class NameByCondition
{
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;

    // Ключи названий одежды, у которой есть состояние (фигурку и чертёж сюда не берём).
    static readonly HashSet<string> Clothes = new() { "CHI_FT_NAME", "CHI_UW_NAME", "CHI_IBL_NAME", "CHI_VI_NAME", "CHI_SH_NAME", "CHI_PJ_NAME", "CHI_IM_NAME", "CHI_IH_NAME" };

    static readonly HashSet<string> s_Logged = new();

    /// <summary>Название с условием: «Поношенная самодельная пуховая куртка» (русский) или
    /// «Worn Improvised Down Jacket» (английский). Суффиксы и пороги — как в таблице игры (`SCRIPT_ConditionTable`),
    /// слова — из `Core\Loc.cs`.</summary>
    public static string For(float normalizedCondition, string baseName)
    {
        if (string.IsNullOrEmpty(baseName)) return null;
        var word = LocTable.Cond(Suffix(normalizedCondition), Gender(baseName));
        if (word == null) return null;
        return word + " " + (LocTable.Russian ? LowerFirst(baseName) : baseName);
    }

    /// <summary>Суффикс состояния по таблице игры, но первой ступенью — `New` (в игре у одежды «New», STRELOK 06.12).</summary>
    static string Suffix(float normalized)
    {
        float pct = normalized * 100f;
        if (pct >= 90f) return "New";
        if (pct >= 70f) return "Decent";
        if (pct >= 40f) return "Worn";
        if (pct >= 10f) return "Ragged";
        return "Ruined";
    }

    /// <summary>Род и число — по первому слову названия («Самодельная …» — женский, «Портянки» — множественное).</summary>
    static char Gender(string name)
    {
        var first = name.Split(' ')[0];
        if (first.EndsWith("ая") || first.EndsWith("яя")) return 'f';
        if (first.EndsWith("ые") || first.EndsWith("ие")) return 'p';
        if (first.EndsWith("ый") || first.EndsWith("ий") || first.EndsWith("ой")) return 'm';
        if (first.EndsWith("ое") || first.EndsWith("ее")) return 'n';
        if (name.EndsWith("а") || name.EndsWith("я")) return 'f';
        if (name.EndsWith("и") || name.EndsWith("ы")) return 'p';
        if (name.EndsWith("о") || name.EndsWith("е")) return 'n';
        return 'm';
    }

    static string LowerFirst(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        return char.ToLowerInvariant(text[0]) + text.Substring(1);
    }

    static void Postfix(GearItemData __instance, float __0, string __1, ref string __result)
    {
        try
        {
            var key = __instance?.m_LocalizedName?.m_LocalizationID;
            if (string.IsNullOrEmpty(key) || !Clothes.Contains(key)) return;
            if (!Figurine.Texts.TryGetValue(key, out var name)) return;
            var text = For(__0, name);
            if (text == null) return;
            __result = text;
            if (s_Logged.Add(key)) Log.Msg($"PUR NAME {key}: {__0:P0} → {text}");
        }
        catch (System.Exception ex)
        {
            Log.Warning("PUR NAME: " + ex.Message);
        }
    }

    /// <summary>Общая правка названия предмета: подставляем слово состояния, если у нас его ещё нет.</summary>
    public static void PatchItem(GearItem gi, ref string result, string how)
    {
        try
        {
            if (gi == null) return;
            var key = gi.m_GearItemData?.m_LocalizedName?.m_LocalizationID;
            if (string.IsNullOrEmpty(key) || !Clothes.Contains(key)) return;
            if (!Figurine.Texts.TryGetValue(key, out var name)) return;
            float cond;
            try { cond = gi.GetNormalizedCondition(); } catch { cond = 1f; }
            var text = For(cond, name);
            if (text == null) return;
            // Пишем в лог каждый путь отдельно: видно, каким инвентарь берёт название.
            if (s_Logged.Add(how + ":" + key))
                Log.Msg($"PUR NAME {how} {key}: '{result}' → '{text}'");
            result = text;
        }
        catch (System.Exception ex)
        {
            Log.Warning("PUR NAME (" + how + "): " + ex.Message);
        }
    }

    /// <summary>Таблица состояний: сюда приходят готовые locID, если игра сама собирает название.</summary>
    public static void PatchTable(string locId, float normalized, ref string result, string how)
    {
        try
        {
            if (string.IsNullOrEmpty(locId) || !Clothes.Contains(locId)) return;
            if (!Figurine.Texts.TryGetValue(locId, out var name)) return;
            var text = For(normalized, name);
            if (text == null) return;
            if (s_Logged.Add(how + ":" + locId))
                Log.Msg($"PUR NAME {how} {locId}: '{result}' → '{text}'");
            result = text;
        }
        catch (System.Exception ex)
        {
            Log.Warning("PUR NAME (" + how + "): " + ex.Message);
        }
    }
}

[HarmonyPatch(typeof(GearItem), nameof(GearItem.GetDisplayNameForInventoryInterfaces))]
static class ItemNameForInventory
{
    static void Postfix(GearItem __instance, ref string __result) => NameByCondition.PatchItem(__instance, ref __result, "inventory");
}

[HarmonyPatch(typeof(ConditionTable), nameof(ConditionTable.GetDisplayNameWithCondition))]
static class TableName
{
    static void Postfix(string __0, float __2, ref string __result) => NameByCondition.PatchTable(__0, __2, ref __result, "table");
}

[HarmonyPatch(typeof(GearItem), "get_DisplayNameWithCondition")]
static class ItemNameWithCondition
{
    static void Postfix(GearItem __instance, ref string __result) => NameByCondition.PatchItem(__instance, ref __result, "withcond");
}
