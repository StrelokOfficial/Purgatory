using System;
using Il2Cpp;
using Il2CppTLD.Stats;

namespace Purgatory;

/// <summary>Мостик к статистике игры: сами данные берутся статикой `StatsManager`, а вот форматирование
/// текста (`GetFormattedTitle` / `GetFormattedValue`) — методы экземпляра `StatsView`, поэтому вид берём
/// у панели журнала. Нет панели — подстраховка через `Localization.Get` и простое число.</summary>
static class StatsAccess
{
    static StatsView s_View;

    public static StatsView View()
    {
        if (s_View != null) return s_View;
        try
        {
            var panels = UnityEngine.Resources.FindObjectsOfTypeAll<Panel_Log>();
            if (panels == null) return null;
            foreach (var p in panels)
            {
                if (p == null) continue;
                StatsView v = null;
                try { v = p.m_DetailedStatsView; } catch { }
                if (v == null) { try { v = p.m_SummaryStatsView; } catch { } }
                if (v != null) { s_View = v; return v; }
            }
        }
        catch { }
        return null;
    }

    public static string Title(string locId)
    {
        var v = View();
        if (v != null) { try { return v.GetFormattedTitle(locId); } catch { } }
        try { return Localization.Get(locId); } catch { return null; }
    }

    public static string Value(StatInfo info, float value)
    {
        var v = View();
        if (v != null && info != null) { try { return v.GetFormattedValue(info.m_Format, value); } catch { } }
        return value.ToString("0.##");
    }
}
