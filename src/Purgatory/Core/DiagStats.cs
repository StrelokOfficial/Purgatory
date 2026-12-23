using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace Purgatory;

/// <summary>Разведка вкладки «Статистика» в журнале: где лежат колонки сложностей, сколько их, есть ли
/// запас на шестую колонку и где хранятся вечные рекорды. Только чтение, только в режиме `run.sh diag`.
/// Вид таблицы (`DetailedStatsView`) — не компонент сцены, а обычный объект: берём его из `Panel_Log`.</summary>
static class DiagStats
{
    public static void Run()
    {
        var log = PurgatoryMod.Log;
        try { Types(); } catch (Exception ex) { log.Warning("PUR STATS типы: " + ex.Message); }
        try { Panels(); } catch (Exception ex) { log.Warning("PUR STATS журнал: " + ex.Message); }
        try { Entries(); } catch (Exception ex) { log.Warning("PUR STATS строки: " + ex.Message); }
        try { Records(); } catch (Exception ex) { log.Warning("PUR STATS записи: " + ex.Message); }
    }

    /// <summary>Какие типы со «Stat» лежат в памяти: по этому видно, где вечные рекорды.</summary>
    static void Types()
    {
        var log = PurgatoryMod.Log;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var mb in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
        {
            if (mb == null) continue;
            string n;
            try { n = mb.GetIl2CppType().Name; } catch { continue; }
            if (n == null || n.IndexOf("Stat", StringComparison.OrdinalIgnoreCase) < 0) continue;
            seen.TryGetValue(n, out int c);
            seen[n] = c + 1;
        }
        var parts = new List<string>();
        foreach (var kv in seen) parts.Add($"{kv.Key}×{kv.Value}");
        log.Msg($"PUR STATS типы со Stat в памяти: {(parts.Count == 0 ? "нет" : string.Join(", ", parts))}");
    }

    static void Panels()
    {
        var log = PurgatoryMod.Log;
        var panels = Resources.FindObjectsOfTypeAll<Panel_Log>();
        log.Msg($"PUR STATS журнал: найдено {panels.Length}");
        foreach (var p in panels)
        {
            if (p == null) continue;
            string path = ""; try { path = PathOf(p.transform); } catch { }
            var order = new List<string>();
            try { if (p.m_PanelLogStateOrder != null) foreach (var s in p.m_PanelLogStateOrder) order.Add(s.ToString()); } catch { }
            string pages = "?";
            try { pages = p.m_StatsPages == null ? "нет объекта" : p.m_StatsPages.activeSelf.ToString(); } catch { }
            log.Msg($"PUR STATS журнал {path} | состояние {p.m_State} | порядок разделов [{string.Join(", ", order)}] | страницы статистики активны {pages}");
            try { Detail(p.m_DetailedStatsView, path); } catch (Exception ex) { log.Warning("PUR STATS таблица: " + ex.Message); }
            try { Summary(p.m_SummaryStatsView, path); } catch (Exception ex) { log.Warning("PUR STATS верхние: " + ex.Message); }
        }
    }

    static void Detail(DetailedStatsView v, string panelPath)
    {
        var log = PurgatoryMod.Log;
        if (v == null) { log.Msg($"PUR STATS таблица {panelPath}: вид не подключён (null)"); return; }
        var go = v.m_GameObject;
        string name = "?", active = "?";
        try { name = go == null ? "нет объекта" : go.name; } catch { }
        try { active = go == null ? "?" : go.activeSelf.ToString(); } catch { }
        int order = -1, footer = -1;
        try { order = v.m_StatsOrderToShow == null ? -1 : v.m_StatsOrderToShow.Length; } catch { }
        try { footer = v.m_FooterEmptyColumnCount; } catch { }
        string cur = "?";
        try { cur = v.m_CurrentSandboxName == null ? "?" : v.m_CurrentSandboxName.text; } catch { }
        string sprite = "?";
        try { sprite = v.m_Sprite_CurrentExperienceMode == null ? "?" : v.m_Sprite_CurrentExperienceMode.spriteName; } catch { }
        log.Msg($"PUR STATS таблица «{name}» активна={active} | строк {order}, пустых колонок в подвале {footer}, шапка «{cur}», иконка режима «{sprite}»");
        try { if (go != null) DumpChildren(go.transform, 0, 3); } catch (Exception ex) { log.Msg("PUR STATS таблица, дети: " + ex.Message); }
    }

    static void Summary(SummaryStatsView v, string panelPath)
    {
        var log = PurgatoryMod.Log;
        if (v == null) { log.Msg($"PUR STATS верхние цифры {panelPath}: вид не подключён (null)"); return; }
        int vis = -1, rnd = -1, pref = -1;
        try { vis = v.m_VisibleStatIDs == null ? -1 : v.m_VisibleStatIDs.Count; } catch { }
        try { rnd = v.m_RandomStatIDs == null ? -1 : v.m_RandomStatIDs.Count; } catch { }
        try { pref = v.m_VisibleStatsPrefabs == null ? -1 : v.m_VisibleStatsPrefabs.Count; } catch { }
        string name = "?"; try { name = v.m_GameObject == null ? "нет" : v.m_GameObject.name; } catch { }
        log.Msg($"PUR STATS верхние цифры «{name}» | показано {vis}, случайных {rnd}, готовых строк {pref}");
    }

    static void Entries()
    {
        var log = PurgatoryMod.Log;
        var rows = Resources.FindObjectsOfTypeAll<Panel_Stats_DetailedEntry>();
        log.Msg($"PUR STATS строки таблицы: найдено {rows.Length}");
        int n = 0;
        foreach (var r in rows)
        {
            if (r == null || n >= 3) continue;
            n++;
            string path = ""; try { path = PathOf(r.transform); } catch { }
            log.Msg($"PUR STATS строка {r.name} путь={path}");
            Label("заголовок", r.m_Label_Title);
            Label("сейчас", r.m_Label_CurrentValue);
            Label("Пиллигрим", r.m_Label_AllTimeValuePilgrim);
            Label("Странник", r.m_Label_AllTimeValueVoyageur);
            Label("Сталкер", r.m_Label_AllTimeValueStalker);
            Label("Незваный", r.m_Label_AllTimeValueInterloper);
            Label("Мизери", r.m_Label_AllTimeValueMisery);
        }

        var sm = Resources.FindObjectsOfTypeAll<Panel_Stats_SummaryEntry>();
        log.Msg($"PUR STATS строки верхних цифр: найдено {sm.Length}");
        foreach (var r in sm)
        {
            if (r == null) continue;
            string path = ""; try { path = PathOf(r.transform); } catch { }
            log.Msg($"PUR STATS верхняя строка {r.name} путь={path}");
            Label("заголовок", r.m_Label_Title);
            Label("значение", r.m_Label_Value);
            string icon = "?";
            try { icon = r.m_Sprite_Icon == null ? "нет" : r.m_Sprite_Icon.spriteName; } catch { }
            log.Msg($"PUR STATS   иконка «{icon}»");
        }
    }

    static void Records()
    {
        var log = PurgatoryMod.Log;
        var lists = Resources.FindObjectsOfTypeAll<SandboxRecordList>();
        log.Msg($"PUR STATS список записей забегов: найдено {lists.Length}");
        foreach (var l in lists)
        {
            if (l == null) continue;
            string path = ""; try { path = PathOf(l.transform); } catch { }
            string mode = "?", name = "?", hours = "?", start = "?";
            try { mode = l.SelectedSandboxRecord?.m_ExperienceModeType; } catch { }
            try { name = l.SelectedSandboxRecord?.m_SandboxName; } catch { }
            try { hours = l.SelectedSandboxRecord?.m_ElapsedHours.ToString(); } catch { }
            try { start = l.SelectedSandboxRecord?.m_StartRegion; } catch { }
            log.Msg($"PUR STATS список записей {path} | выбранная: режим «{mode}», имя «{name}», часов {hours}, старт «{start}»");
        }
    }

    static void Label(string what, UILabel l)
    {
        if (l == null) { PurgatoryMod.Log.Msg($"PUR STATS   {what}: нет"); return; }
        var p = l.transform.localPosition;
        int w = -1, h = -1;
        try { w = l.width; h = l.height; } catch { }
        PurgatoryMod.Log.Msg($"PUR STATS   {what}: «{l.text}» x={p.x:0.0} y={p.y:0.0} w={w} h={h}");
    }

    static void DumpChildren(Transform t, int depth, int maxDepth)
    {
        if (t == null || depth > maxDepth) return;
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            if (c == null) continue;
            var p = c.localPosition;
            string extra = "";
            try
            {
                var l = c.GetComponent<UILabel>();
                if (l != null) extra += $" [UILabel «{l.text}» w={l.width} h={l.height}]";
                var s = c.GetComponent<UISprite>();
                if (s != null) extra += $" [UISprite {s.spriteName}]";
            }
            catch { }
            PurgatoryMod.Log.Msg($"PUR STATS   {new string('.', depth + 1)}{c.name} активен={c.gameObject.activeSelf} x={p.x:0.0} y={p.y:0.0}{extra}");
            DumpChildren(c, depth + 1, maxDepth);
        }
    }

    static string PathOf(Transform t)
    {
        var chain = new List<string>();
        while (t != null && chain.Count < 10) { chain.Insert(0, t.name); t = t.parent; }
        return string.Join("/", chain);
    }
}
