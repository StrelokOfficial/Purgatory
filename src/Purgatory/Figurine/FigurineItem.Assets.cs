namespace Purgatory;

/// <summary>Ассеты мода, вшитые в dll: раскладка в `Mods\Purgatory` и сверка свежести по каталогу.
/// Часть класса `Figurine`.</summary>
static partial class Figurine
{
    /// <summary>Ассеты вшиты в dll — раскладываем их в папку мода, если там старые.
    /// Так мод раздаётся одним файлом; папка создаётся сама при первом запуске.
    /// «Старые» определяем по m_BuildResultHash каталога, а не по размеру файлов: пересборка, где поменяли
    /// только содержимое (одна текстура), даёт тот же размер, файл не перезаписывался, и игра молча
    /// оставалась на прежнем бандле.</summary>
    static void EnsureBundleFiles(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var asm = typeof(Figurine).Assembly;
            var catalogPath = Path.Combine(dir, "catalog.json");
            var bundlePath = Path.Combine(dir, "chistilishche_assets_all.bundle");
            var want = BuildHash(EmbeddedText(asm, "Chi.catalog.json"));
            var have = File.Exists(catalogPath) ? BuildHash(File.ReadAllText(catalogPath)) : null;
            if (want != null && want == have && File.Exists(bundlePath) && File.Exists(Path.Combine(dir, "guids.txt"))) return;

            int n = 0;
            n += Extract(asm, "Chi.catalog.json", catalogPath);
            n += Extract(asm, "Chi.guids.txt", Path.Combine(dir, "guids.txt"));
            n += Extract(asm, "Chi.assets.bundle", bundlePath);
            var builtin = BuiltinBundleName(catalogPath); // имя бандла Unity зашито в каталог
            if (builtin != null) n += Extract(asm, "Chi.builtin.bundle", Path.Combine(dir, builtin));
            else Log.Warning("PUR ассеты: в каталоге не нашёл бандл встроенных ассетов");
            Log.Msg($"PUR ассеты: распаковал из dll {n} файл(ов) в {dir}");
        }
        catch (Exception ex) { Log.Warning("PUR ассеты: распаковка — " + ex.Message); }
    }

    static string EmbeddedText(System.Reflection.Assembly asm, string res)
    {
        using var s = asm.GetManifestResourceStream(res);
        if (s == null) return null;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    /// <summary>Хэш сборки ассетов из каталога: меняется при любой пересборке, размер бандла — не всегда.</summary>
    static string BuildHash(string catalog)
    {
        const string key = "\"m_BuildResultHash\":\"";
        if (string.IsNullOrEmpty(catalog)) return null;
        int i = catalog.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        i += key.Length;
        int end = catalog.IndexOf('"', i);
        return end > i ? catalog.Substring(i, end - i) : null;
    }

    static int Extract(System.Reflection.Assembly asm, string res, string path)
    {
        using var s = asm.GetManifestResourceStream(res);
        if (s == null) { Log.Warning("PUR ассеты: в dll нет " + res); return 0; }
        using var f = File.Create(path);
        s.CopyTo(f);
        return 1;
    }

    /// <summary>Имя файла бандла встроенных ассетов: берём из каталога, чтобы не зашивать хэш в код.</summary>
    static string BuiltinBundleName(string catalogPath)
    {
        try
        {
            if (!File.Exists(catalogPath)) return null;
            var t = File.ReadAllText(catalogPath);
            int i = t.IndexOf("_unitybuiltinassets_", StringComparison.Ordinal);
            if (i < 0) return null;
            int end = t.IndexOf(".bundle", i, StringComparison.Ordinal);
            if (end < 0) return null;
            int start = i;
            while (start > 0 && (char.IsLetterOrDigit(t[start - 1]) || t[start - 1] == '_')) start--;
            var name = t.Substring(start, end - start + 7).Replace('/', '\\');
            int slash = name.LastIndexOf('\\');
            return slash >= 0 ? name.Substring(slash + 1) : name;
        }
        catch (Exception ex) { Log.Warning("PUR ассеты: имя встроенного бандла — " + ex.Message); return null; }
    }
}
