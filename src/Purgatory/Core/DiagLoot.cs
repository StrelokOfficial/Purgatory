using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Il2Cpp;
using UnityEngine;

namespace Purgatory;

/// <summary>Разведка `diag` (2026-11-30): всё, что ещё может выпасть в мире, — обход всех таблиц лута игры.
/// Нужно для правила «перемешать лут»: список берётся из игры, а не по памяти.
/// Список таблиц читается из каталогов Addressables на диске (`catalog.json` игры и DLC): ключи вида
/// `Assets/ScriptableObjects/LootTables/…asset`, их грузим по одному. Через `Addressables.ResourceLocators`
/// не работает: перебор уронил игру без строки ошибки (30.11), поэтому ключи берём из файла.
/// Строки в логе: `PUR LOOT таблица …` и `PUR LOOT   тип|имя|название|вес|ЗАПРЕТ`.</summary>
static class DiagLoot
{
    /// <summary>Ключи таблиц из всех каталогов игры, кроме наших (папка `Mods` — свой бандл).</summary>
    static List<string> Keys()
    {
        var log = PurgatoryMod.Log;
        var found = new SortedSet<string>(StringComparer.Ordinal);
        string root;
        try { root = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..")); }
        catch (Exception ex) { log.Warning("PUR LOOT корень игры: " + ex.Message); return new List<string>(); }
        string[] files;
        try { files = System.IO.Directory.GetFiles(root, "catalog.json", System.IO.SearchOption.AllDirectories); }
        catch (Exception ex) { log.Warning("PUR LOOT каталоги Addressables: " + ex.Message); return new List<string>(); }
        log.Msg($"PUR LOOT каталогов найдено: {files.Length}");
        foreach (var f in files)
        {
            if (f.IndexOf("\\Mods\\", StringComparison.OrdinalIgnoreCase) >= 0) continue; // наш собственный бандл
            string txt;
            try { txt = System.IO.File.ReadAllText(f); }
            catch (Exception ex) { log.Warning($"PUR LOOT каталог {f}: {ex.Message}"); continue; }
            int before = found.Count;
            foreach (Match m in Regex.Matches(txt, "Assets/[^\"]*LootTables?/[^\"]+?\\.asset"))
                found.Add(m.Value);
            log.Msg($"PUR LOOT каталог {f}: своих ключей {found.Count - before}, всего {found.Count}");
        }
        return new List<string>(found);
    }

    internal static void Run()
    {
        var log = PurgatoryMod.Log;
        Diag.ClearPrefabCache();
        var keys = Keys();
        int tables = 0, entries = 0;
        foreach (var key in keys)
        {
            LootTableData t = null;
            try { t = Diag.LoadAny((Il2CppSystem.String)key)?.TryCast<LootTableData>(); }
            catch (Exception ex) { log.Warning($"PUR LOOT ключ {key}: {ex.Message}"); }
            if (t == null) { log.Msg($"PUR LOOT ключ {key}: не таблица"); continue; }
            tables++;
            entries += t.m_BaseEntries?.Count ?? 0;
            Diag.DumpTable(t, key.Substring(key.LastIndexOf('/') + 1));
        }
        log.Msg($"PUR LOOT итог: таблиц {tables}, записей {entries}");
    }
}
