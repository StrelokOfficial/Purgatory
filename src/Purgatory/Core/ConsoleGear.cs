using HarmonyLib;
using Il2Cpp;

namespace Purgatory;

/// <summary>
/// Свои вещи — в консоль игры: команда add находит их по двум именам («add improvisedfootwraps» и «add gear_improvisedfootwraps»),
/// а DebugPanels (F5 → add) берёт список из того же словаря m_SearchStringToGearNames. Правило пользователя: каждую новую вещь сразу сюда.
/// </summary>
static class ConsoleGear
{
    static readonly List<string> Names = new();

    public static void Register(string gearName)
    {
        if (!Names.Contains(gearName)) Names.Add(gearName);
        Inject();
    }

    static void Inject()
    {
        var dict = ConsoleManager.m_SearchStringToGearNames;
        if (dict == null) return; // словарь ещё не собран — допишем в постфиксе
        foreach (var n in Names)
        {
            var low = n.ToLowerInvariant();
            var shortName = low.StartsWith("gear_") ? low.Substring(5) : low;
            dict[shortName] = n;
            dict["gear_" + shortName] = n;
        }
    }

    /// <summary>Для разведки: как записаны ванильные вещи и наши.</summary>
    public static string Sample()
    {
        var dict = ConsoleManager.m_SearchStringToGearNames;
        if (dict == null) return "словаря нет";
        var l = new List<string>();
        foreach (var kv in dict) if (kv.Key.Contains("improvised")) l.Add($"{kv.Key}→{kv.Value}");
        return $"всего {dict.Count}: {string.Join(", ", l)}";
    }

    [HarmonyPatch(typeof(ConsoleManager), nameof(ConsoleManager.StoreAutoCompleteGearNames))]
    static class AfterStore { static void Postfix() => Inject(); }
}
