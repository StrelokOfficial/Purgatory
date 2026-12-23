using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Il2Cpp;
using Il2CppTLD.Stats;
using MelonLoader.Utils;

namespace Purgatory;

/// <summary>Наши вечные рекорды для колонки «ЧИСТИЛИЩЕ» во вкладке статистики.
/// Своей записи у игры для нашего режима нет (для неё мы «Незваный»), поэтому держим свою:
/// ключ — **код локализации** показателя (`m_LocId`), а не подпись на экране, иначе записи разваливались
/// бы при смене языка игры. Файл — `UserData\Purgatory\best.txt`, строки `код<TAB>значение`.</summary>
static class StatsBest
{
    const string FileName = "best.txt";
    static readonly Dictionary<string, string> s_Best = new(StringComparer.Ordinal);
    static readonly Dictionary<string, string> s_LocByTitle = new(StringComparer.Ordinal);
    static bool s_Loaded, s_Dirty;
    static string s_Lang;
    static string s_Path;

    public static string Path2 => s_Path ??= Store.PathOf(FileName);

    /// <summary>Код локализации по подписи строки таблицы. Подпись в таблице набрана ВЕРХНИМ регистром
    /// («ДНИ ВЫЖИВАНИЯ»), а из локализации приходит обычным («Дни выживания») — поэтому сравниваем
    /// в нормализованном виде, иначе колонка писала вторые ключи-подписи и файл двоился.</summary>
    public static string KeyOf(string title)
    {
        BuildMap();
        var norm = Norm(title);
        return norm != null && s_LocByTitle.TryGetValue(norm, out var loc) ? loc : title;
    }

    static string Norm(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var sb = new System.Text.StringBuilder(s.Length);
        bool space = false;
        foreach (var c in s.Trim())
        {
            if (char.IsWhiteSpace(c)) { if (!space) sb.Append(' '); space = true; continue; }
            sb.Append(char.ToUpperInvariant(c));
            space = false;
        }
        return sb.ToString();
    }

    /// <summary>Подписи → коды локализации, по данным самого `StatsManager`. Карта **пересобирается при смене
    /// языка игры**: подписи в таблице меняются, и старая карта перестаёт совпадать — от этого в файл
    /// попадали вторые ключи на другом языке (183 строки вместо 94).</summary>
    static void BuildMap()
    {
        string lang = null;
        try { lang = Localization.Language; } catch { }
        if (s_LocByTitle.Count > 0 && lang == s_Lang) return;
        s_LocByTitle.Clear();
        s_Lang = lang;
        try
        {
            var all = UnityEngine.Resources.FindObjectsOfTypeAll<StatsManager>();
            var mgr = all != null && all.Length > 0 ? all[0] : null;
            if (mgr == null) { PurgatoryMod.Log.Msg("PUR STATS ключи: менеджер статистики недоступен, ключи — подписи"); return; }
            int n = (int)StatID.NumStats;
            for (int i = 0; i < n; i++)   // строго до NumStats: сам NumStats отдаёт служебную запись «Error»
            {
                if ((StatID)i == StatID.Invalid) continue;   // служебная запись с кодом «Error»
                var info = StatsManager.GetStatInfo((StatID)i);
                if (info?.m_LocId == null) continue;
                if (info.m_Hidden) continue;   // скрытые игра не рисует — и нам они не нужны
                var title = StatsAccess.Title(info.m_LocId);
                var norm = Norm(title);
                if (norm == null) continue;
                if (!s_LocByTitle.ContainsKey(norm)) s_LocByTitle[norm] = info.m_LocId;
            }
            PurgatoryMod.Log.Msg($"PUR STATS ключи: показателей {s_LocByTitle.Count}, язык «{Localization.Language}»");
            int sample = 0;
            foreach (var kv in s_LocByTitle)
            {
                if (sample++ >= 3) break;
                PurgatoryMod.Log.Msg($"PUR STATS ключ образец: «{kv.Key}» → {kv.Value}");
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR STATS ключи: " + ex.Message); }
    }

    static void Load()
    {
        if (s_Loaded) return;
        s_Loaded = true;
        try
        {
            if (File.Exists(Path2))
            {
                foreach (var line in File.ReadAllLines(Path2))
                {
                    int tab = line.IndexOf('\t');
                    if (tab <= 0 || tab >= line.Length - 1) continue;
                    s_Best[line.Substring(0, tab)] = line.Substring(tab + 1);
                }
                PurgatoryMod.Log.Msg($"PUR STATS рекорды: прочитано {s_Best.Count} из {Path2}");
            }
            // Старые записи с подписями вместо кодов — переводим на коды, чтобы не потерять.
            BuildMap();
            if (s_LocByTitle.Count > 0)
            {
                foreach (var key in new List<string>(s_Best.Keys))
                {
                    var loc = KeyOf(key);
                    if (loc == key || string.IsNullOrEmpty(loc)) continue;
                    s_Best[loc] = s_Best[key];
                    s_Best.Remove(key);
                    s_Dirty = true;
                }
                // Что перевести не удалось и кодом не является — выбрасываем: иначе в файле копятся
                // дубли «подпись + код» и подписи от прежнего языка.
                var valid = new HashSet<string>(s_LocByTitle.Values, StringComparer.Ordinal);
                int dropped = 0;
                foreach (var key in new List<string>(s_Best.Keys))
                {
                    if (valid.Contains(key) && key != "Error") continue;
                    s_Best.Remove(key);
                    dropped++;
                }
                if (dropped > 0)
                {
                    s_Dirty = true;
                    PurgatoryMod.Log.Msg($"PUR STATS рекорды: выброшено {dropped} строк без кода локализации, осталось {s_Best.Count}");
                }
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR STATS рекорды не прочитаны: " + ex.Message); }
    }

    public static string Value(string title)
    {
        Load();
        var key = KeyOf(title);
        return key != null && s_Best.TryGetValue(key, out var v) ? v : "";
    }

    /// <summary>Учесть значение из подписи строки таблицы. Пишем только если подпись нашлась в карте:
    /// у строк бывают французские заготовки из префаба («HEURES DE SOMMEIL»), и они раньше попадали
    /// в файл как отдельные ключи — отсюда двоение 183 строки вместо 94.</summary>
    public static void Note(string title, string current)
    {
        BuildMap();
        var norm = Norm(title);
        if (norm == null || !s_LocByTitle.TryGetValue(norm, out var loc)) return;
        NoteKey(loc, current);
    }
    /// <summary>Учесть значение показателя. Числа сравниваются как числа, прочее — первое непустое.
    /// Возвращает true, если рекорд обновился (чтобы зря не писать файл).</summary>
    public static bool NoteKey(string key, string current)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(current)) return false;
        Load();
        if (!s_Best.TryGetValue(key, out var old)) { s_Best[key] = current; s_Dirty = true; return true; }
        if (old == current) return false;
        if (TryNumber(current, out double now) && TryNumber(old, out double was))
        {
            if (now > was) { s_Best[key] = current; s_Dirty = true; return true; }
        }
        return false;
    }

    static bool TryNumber(string s, out double value)
    {
        value = 0;
        var digits = new System.Text.StringBuilder();
        foreach (var c in s)
            if (char.IsDigit(c) || c == '.' || c == ',') digits.Append(c == ',' ? '.' : c);
        if (digits.Length == 0) return false;
        return double.TryParse(digits.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    public static void Save()
    {
        if (!s_Dirty) return;
        s_Dirty = false;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path2));
            var lines = new List<string>();
            foreach (var kv in s_Best) lines.Add(kv.Key + "\t" + kv.Value);
            lines.Sort(StringComparer.Ordinal);
            File.WriteAllLines(Path2, lines);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR STATS рекорды не записаны: " + ex.Message); }
    }

    /// <summary>Сброс вместе с игрой: кнопка «сбросить статистику» обнуляет вечные рекорды игры, а наши
    /// лежат в своём файле — без этого они оставались бы нетронутыми. Зовётся из `StatsReset` (Prefix).</summary>
    public static void Clear()
    {
        Load();
        int had = s_Best.Count;
        s_Best.Clear();
        s_Dirty = false;
        try { File.Delete(Path2); }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR STATS рекорды не удалены: " + ex.Message); }
        PurgatoryMod.Log.Msg($"PUR STATS рекорды: сброшены вместе с игрой (было {had})");
    }
}
