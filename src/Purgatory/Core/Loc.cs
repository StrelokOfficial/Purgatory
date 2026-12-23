using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2Cpp;

namespace Purgatory;

/// <summary>Тексты мода по языкам. Русский — дословно от STRELOK (06.12), английский — черновик Напарника
/// на правку; оба вшиты в dll. Язык берём у игры (`Localization.Language`): русский → RU, любой другой → EN.
/// Другие языки добавляются файлом без пересборки: `…\Purgatory\lang\&lt;язык&gt;.txt`
/// (например `french.txt` или `fr.txt`), строки `ключ<TAB>текст`, кодировка UTF-8, перевод строки внутри
/// текста — `\n`. Файл перекрывает вшитые значения: положил `english.txt` — правишь английский без сборки.</summary>
static class LocTable
{
    /// <summary>Слова состояния одежды. Суффиксы — как у игры (STRELOK 06.12: у одежды в игре `New`),
    /// пороги — наши пять (90 / 70 / 40 / 10 / 0). Русские слова согласуются с родом названия (м/ж/с/мн),
    /// английские — те же суффиксы, что игра подставляет у своих вещей.</summary>
    static readonly Dictionary<string, string[]> s_CondRu = new(StringComparer.Ordinal)
    {
        ["New"] = new[] { "Новый", "Новая", "Новое", "Новые" },
        ["Decent"] = new[] { "Приличный", "Приличная", "Приличное", "Приличные" },
        ["Worn"] = new[] { "Поношенный", "Поношенная", "Поношенное", "Поношенные" },
        ["Ragged"] = new[] { "Потрёпанный", "Потрёпанная", "Потрёпанное", "Потрёпанные" },
        ["Ruined"] = new[] { "Изодранный", "Изодранная", "Изодранное", "Изодранные" },
    };

    static readonly Dictionary<string, string> s_CondEn = new(StringComparer.Ordinal)
    {
        ["New"] = "New", ["Decent"] = "Decent", ["Worn"] = "Worn", ["Ragged"] = "Ragged", ["Ruined"] = "Ruined",
    };

    /// <summary>Язык игры русский — от него зависит и слово состояния (русское с родом, иначе английское).</summary>
    public static bool Russian
    {
        get
        {
            _ = Table; // собрать таблицу, если ещё не собирали: оттуда же код языка
            return s_CodeUsed == "ru";
        }
    }

    /// <summary>Слово состояния по суффиксу игры и роду названия: `m`, `f`, `n`, `p`. Неизвестный суффикс — null.</summary>
    public static string Cond(string suffix, char gender)
    {
        if (string.IsNullOrEmpty(suffix)) return null;
        _ = Table;
        if (Russian)
        {
            if (!s_CondRu.TryGetValue(suffix, out var w)) return null;
            return w[gender == 'f' ? 1 : gender == 'n' ? 2 : gender == 'p' ? 3 : 0];
        }
        return s_CondEn.TryGetValue(suffix, out var en) ? en : null;
    }

    /// <summary>Ключ → [русский, английский]. Первый текст — оригинал, второй — перевод.</summary>
    static readonly Dictionary<string, string[]> s_Base = new(StringComparer.Ordinal)
    {
        [Mode.NameKey] = new[] { "ЧИСТИЛИЩЕ", "PURGATORY" },
        [Mode.DescKey] = new[]
        {
            "Ваша жизнь уже позади. Но остров вас не отпустит. Ведь он с вами ещё не закончил…",
            "Your life is already behind you. But the island won't let you go. It isn't finished with you yet…"
        },
        [Mode.BulletsKey] = new[]
        {
            "•  Настоящий вызов для самых суровых и опытных специалистов по выживанию.\n" +
            "•  Отыскать на острове готовую одежду и провизию вам не удастся. Придётся добывать и изготавливать всё самостоятельно.\n" +
            "•  Надежда на удачу здесь не поможет. Потребуется опыт, знания и готовность рисковать.\n" +
            "•  Нет активных подвигов.",
            "•  A true challenge for the most hardened and experienced survivalists.\n" +
            "•  You won't find ready-made clothing or food on the island. You'll have to gather and craft everything yourself.\n" +
            "•  Luck won't help you here. It takes experience, knowledge and a willingness to take risks.\n" +
            "•  No active feats."
        },
        ["CHI_FIG_NAME"] = new[] { "Фигурка «Удивлённый медведь»", "Figurine «Surprised Bear»" },
        ["CHI_FIG_DESC"] = new[]
        {
            "В память об одном точном выстреле.",
            "In memory of one precise shot."
        },
        ["CHI_FIGCARD_NAME"] = new[] { "Чертёж: резная фигурка", "Blueprint: Carved Figurine" },
        ["CHI_FIGCARD_DESC"] = new[]
        {
            "Схема коллекционной резной фигурки",
            "A plan for a collectible carved figurine."
        },
        ["CHI_FT_NAME"] = new[] { "Портянки", "Foot Wraps" },
        ["CHI_FT_DESC"] = new[]
        {
            "Сшиты из пары кусков ткани. Быстро, просто и эффективно.",
            "Made from a couple of pieces of cloth. Fast, simple and effective."
        },
        ["CHI_UW_NAME"] = new[] { "Самодельные кальсоны", "Improvised Long Underwear" },
        ["CHI_UW_DESC"] = new[]
        {
            "Простые самодельные подштанники из обрезков ткани. Не очень тёплые. Лучше чем ничего.",
            "Simple handmade long johns made from cloth scraps. Not very warm. Better than nothing."
        },
        ["CHI_IBL_NAME"] = new[] { "Самодельные пуховые вкладыши", "Improvised Down Liners" },
        ["CHI_IBL_DESC"] = new[]
        {
            "Самодельные стёганые вкладыши для обуви. Сшиты из ткани и набиты пухом.",
            "Handmade quilted boot liners. Sewn from cloth and stuffed with down."
        },
        ["CHI_VI_NAME"] = new[] { "Самодельные пуховые ватники", "Improvised Down Trousers" },
        ["CHI_VI_DESC"] = new[]
        {
            "Самодельные стёганые ватники из ткани и пуха. Довольно сложные в изготовлении, но очень тёплые.",
            "Handmade quilted padded trousers of cloth and down. Fairly hard to make, but very warm."
        },
        ["CHI_PJ_NAME"] = new[] { "Самодельная пуховая куртка", "Improvised Down Jacket" },
        ["CHI_PJ_DESC"] = new[]
        {
            "Самодельная стёганая куртка. Сшита из ткани и набита пухом. Сложна в изготовлении, но определённо стоит потраченного времени.",
            "A handmade quilted jacket. Sewn from cloth and stuffed with down. Hard to make, but definitely worth the time."
        },
        ["CHI_IM_NAME"] = new[] { "Самодельные пуховые рукавицы", "Improvised Down Mittens" },
        ["CHI_IM_DESC"] = new[]
        {
            "Стёганые пуховые рукавички. На ощупь как подушка. Довольно тёплые.",
            "Quilted down mittens. They feel like a pillow. Fairly warm."
        },
        ["CHI_SH_NAME"] = new[] { "Самодельная рубаха", "Improvised Shirt" },
        ["CHI_SH_DESC"] = new[]
        {
            "Самодельная рубаха из обрезков ткани. Не самая модная. Сойдёт, если нет альтернативы.",
            "A handmade shirt made of cloth scraps. Not the most fashionable. It will do if there is no alternative."
        },
        ["CHI_IH_NAME"] = new[] { "Самодельный пуховый подшлемник", "Improvised Down Balaclava" },
        ["CHI_IH_DESC"] = new[]
        {
            "Стёганый пуховый подшлемник. Такой простой и такой уютный.",
            "A quilted down balaclava. So simple and so cozy."
        },
        // Спальник: описание — дословно из таблицы, лист ХАРАКТЕРИСТИКИ, столбец Q.
        ["CHI_BR_NAME"] = new[] { "Самодельный спальный мешок", "Improvised Bedroll" },
        ["CHI_BR_DESC"] = new[] { "Изготовить такой непросто. Но оно того стоит.", "Crafting one isn't easy. But it's worth it." },
    };

    /// <summary>Названия языков игры → код для файла перевода (и для лога).</summary>
    static readonly Dictionary<string, string> s_Code = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Russian"] = "ru", ["English"] = "en", ["French"] = "fr", ["German"] = "de", ["Spanish"] = "es",
        ["Italian"] = "it", ["Polish"] = "pl", ["Portuguese"] = "pt", ["Turkish"] = "tr", ["Ukrainian"] = "uk",
        ["Japanese"] = "ja", ["Korean"] = "ko", ["Chinese"] = "zh", ["Dutch"] = "nl", ["Czech"] = "cs",
    };

    static Dictionary<string, string> s_Table;
    static string s_BuiltFor, s_Lang, s_CodeUsed, s_File;

    /// <summary>Ключ → текст на языке игры. Пересобирается при смене языка: игра умеет менять его без перезапуска
    /// (`Localization.SetLanguage`), и кэш «собрал один раз» оставлял бы русский текст в английском меню.</summary>
    public static Dictionary<string, string> Table
    {
        get
        {
            var lang = GameLanguage();
            if (s_Table == null || lang != s_BuiltFor)
            {
                s_BuiltFor = lang;
                s_Table = Build(lang);
            }
            return s_Table;
        }
    }

    public static string Get(string key) => key != null && Table.TryGetValue(key, out var v) ? v : null;

    public static bool Exists(string key) => key != null && Table.ContainsKey(key);

    static string GameLanguage()
    {
        try
        {
            var l = Localization.Language;
            if (!string.IsNullOrEmpty(l)) return l;
        }
        catch { }
        return "English";
    }

    static Dictionary<string, string> Build(string lang)
    {
        s_Lang = lang;
        bool ru = lang.StartsWith("Rus", StringComparison.OrdinalIgnoreCase) || lang == "ru";
        s_CodeUsed = ru ? "ru" : "en";
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in s_Base) table[kv.Key] = ru ? kv.Value[0] : kv.Value[1];

        // Внешний файл языка: сначала код («fr.txt»), потом полное имя («french.txt»); файл перекрывает вшитое.
        s_File = null;
        string code = s_Code.TryGetValue(lang, out var c) ? c : lang.ToLowerInvariant();
        foreach (var name in new[] { code + ".txt", lang.ToLowerInvariant() + ".txt" })
        {
            try
            {
                var path = Store.PathOf(Path.Combine("lang", name));
                if (!File.Exists(path)) continue;
                int n = Overlay(table, path);
                s_File = $"{name} ({n} строк)";
                s_CodeUsed = code;
                break;
            }
            catch (Exception ex) { PurgatoryMod.Log?.Warning("PUR LOC файл " + name + ": " + ex.Message); }
        }
        PurgatoryMod.Log?.Msg($"PUR LOC язык «{s_Lang}» → {s_CodeUsed}, ключей {table.Count}" +
            (s_File == null ? ", вшитые тексты" : $", файл {s_File}"));
        return table;
    }

    static int Overlay(Dictionary<string, string> table, string path)
    {
        int n = 0;
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            int tab = line.IndexOf('\t');
            if (tab <= 0 || tab >= line.Length - 1) continue;
            var key = line.Substring(0, tab).Trim();
            var text = line.Substring(tab + 1).Replace("\\n", "\n");
            if (key.Length == 0) continue;
            table[key] = text;
            n++;
        }
        return n;
    }
}
