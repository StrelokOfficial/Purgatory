using System;
using System.IO;
using MelonLoader.Utils;

namespace Purgatory;

/// <summary>Папка собственных файлов мода: вечные рекорды, отметки перемешивания лута, дампы, тестовые флаги.
/// Держим её ВНЕ папки игры — `%LOCALAPPDATA%\Hinterland\TheLongDark\Purgatory`, рядом с сохранениями игры:
/// при сносе MelonLoader и модов и при переустановке игры пользовательские файлы в папке игры пропадают,
/// а папка сохранений остаётся. Старые места (папка `Chistilishche` рядом с сохранениями и `UserData\Chistilishche`,
/// путь которого даёт MelonLoader) при первом запуске копируются сюда; оригиналы не удаляем — откат и разбор остаются возможными.
/// Сам забег мод не хранит: сохранения игры лежат в той же папке `Hinterland` и от модов не зависят.</summary>
static class Store
{
    const string Folder = "Purgatory";
    const string OldFolder = "Chistilishche";
    static string s_Dir;

    public static string Dir => s_Dir ??= Prepare();

    public static string PathOf(string name) => Path.Combine(Dir, name);

    static string Prepare()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string dir = Path.Combine(local, "Hinterland", "TheLongDark", Folder);
        string[] legacy =
        {
            Path.Combine(MelonEnvironment.UserDataDirectory, OldFolder),
            Path.Combine(MelonEnvironment.UserDataDirectory, Folder),
            Path.Combine(local, "Hinterland", "TheLongDark", OldFolder),
        };
        try
        {
            Directory.CreateDirectory(dir);
            int copied = 0, failed = 0;
            foreach (var srcDir in legacy)
            {
                if (!Directory.Exists(srcDir)) continue;
                // Рекурсивно: в каталоге данных бывают подпапки (например `lang\ru.txt`).
                foreach (var src in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
                {
                    var dst = Path.Combine(dir, Path.GetRelativePath(srcDir, src));
                    if (File.Exists(dst)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    try { File.Copy(src, dst); copied++; }
                    catch { failed++; }
                }
            }
            if (copied > 0 || failed > 0)
                PurgatoryMod.Log?.Msg($"PUR хранилище: {dir} — перенесено {copied}" +
                    (failed > 0 ? $", не скопировано {failed}" : "") + "; старые файлы оставлены");
            return dir;
        }
        catch (Exception ex)
        {
            PurgatoryMod.Log?.Warning("PUR хранилище: новый путь недоступен (" + ex.Message + "), работаю в старом");
            return Path.Combine(MelonEnvironment.UserDataDirectory, OldFolder);
        }
    }
}
