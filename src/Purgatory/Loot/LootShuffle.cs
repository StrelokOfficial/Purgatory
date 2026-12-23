using System;
using System.Collections.Generic;
using System.IO;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using Il2CppTLD.Gear;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>Правило «перемешать лут» (решение STRELOK 2026-11-30, вариант «чистая перестановка»).
///
/// Ничего не создаётся и не уничтожается: имена будущих вещей тасуются между контейнерами (число имён
/// в каждом сохраняется), а вещи на земле меняются местами по своим точкам. Ни `InstantiateGearItem`,
/// ни `AddGear` не зовутся — поэтому лишние вещи появиться не могут, и счёт «до/после» обязан совпасть.
///
/// Один раз на сохранение и сцену (отметка `UserData\Purgatory\shuffled.txt`). Перестановка безопасна
/// и повторно, но STRELOK выбрал один раз: дальние контейнеры, подгружаемые позже, останутся ванильными.
///
/// Точки: контейнеры (кроме замков и прибойных) и места `PrefabSpawn` (кроме тех, где только природное и дрова).
/// Не участвуют (ни вещь, ни её место): камень, палка, уголь, кора, рогоз, деревца, перо вороны, растения;
/// металлолом, газеты и бумага, обычные книги, все дрова; записки и ключи; весь список запрета `NoSpawn`;
/// вещи, побывавшие у игрока (`m_BeenInPlayerInventory` / `m_HasBeenOwnedByPlayer` — решение STRELOK 21.12:
/// выброшенное игроком остаётся на месте).
/// Метки сложности (`DisableObjectForXPMode`) в правиле не читаются вовсе (решение STRELOK 2026-11-30):
/// участвует всё, что заспавнилось после обхода и не попало в исключения — молот и ножовка тоже двигаются.
///
/// Два требования STRELOK 2026-11-30: тасовка идёт **после** всех запретов (ждём конца обхода локации
/// в `NoSpawn`), и ни имя, ни вещь не остаются на своём прежнем месте — имя не возвращается в свой
/// контейнер, вещь уезжает не ближе `AwayFrom` от своей точки (места другие вещи тоже дают).</summary>
static class LootShuffle
{
    static bool Ours => Mode.IsCurrent;

    /// <summary>Что не участвует в перемешивании — ни вещь, ни её точка (решение STRELOK 2026-11-30).</summary>
    static readonly HashSet<string> s_Excluded = new(StringComparer.Ordinal)
    {
        "GEAR_Stone", "GEAR_Stick", "GEAR_Coal", "GEAR_BarkTinder", "GEAR_CattailTinder",
        "GEAR_BirchSapling", "GEAR_MapleSapling", "GEAR_CrowFeather",
        "GEAR_RoseHip", "GEAR_Burdock", "GEAR_OldMansBeard", "GEAR_OldMansBeardHarvested", "GEAR_CattailStalk",
        "GEAR_ScrapMetal", "GEAR_Newsprint", "GEAR_NewsprintRoll", "GEAR_PaperStack",
        "GEAR_Softwood", "GEAR_Hardwood", "GEAR_ReclaimedWoodB", "GEAR_Firelog",
        "GEAR_BookA", "GEAR_BookB", "GEAR_BookC", "GEAR_BookD", "GEAR_BookE", "GEAR_BookF",
        "GEAR_BookG", "GEAR_BookH", "GEAR_BookI", "GEAR_BookManual",
        // Автомобильный аккумулятор вне тасовки (слово STRELOK 14.12 06:04): тяжёлый и крупный, в чужих
        // местах (щели, полки, салоны) выглядит дико. Ни вещь, ни место не участвуют.
        "GEAR_CarBattery",
        // --- 18.12, слово STRELOK: из-за тасовки пошли софт-локи на локациях. Эти вещи — не лут, а ключи
        // механизмов и уникальное снаряжение: ни вещь, ни её место в перестановке не участвуют. ---
        // Рычаг лифта шахты Чёрного камня: Elevator.PerformInteraction без него в инвентаре шлёт
        // GAMEPLAY_NoElevatorCrank и не пускает в кабину (m_ValidCrankGearItems обоих лифтов сцены).
        // GEAR_ElevatorCrank — второе имя из того же списка (сюжетный вариант; в сценах выживания не найден).
        "GEAR_SurvivalElevatorCrank", "GEAR_ElevatorCrank",
        // Рукоятка паровых клапанов: её требуют 10 SteamPipeValveSocket в BlackrockMineA.
        "GEAR_SteamPipeValve",
        // Болторез: им открываются цепные ворота (Lock.m_GearPrefabToForceLock = GEAR_BoltCutters)
        // в BlackrockMineA и MiningRegionMine; сам лежит в MineConcentratorBuilding.
        "GEAR_BoltCutters",
        // Уникальные вещи TFTFT: колесо люка, пояс, респиратор, камера; тактические перчатки и техническая
        // балаклава — тоже не лут, а уникальная одежда (слово STRELOK 18.12 17:43: «из перемешивания эти вещи тоже убери»).
        "GEAR_HatchWheel", "GEAR_ToolBelt", "GEAR_Respirator", "GEAR_Camera",
        "GEAR_TacticalGloves", "GEAR_HatGatorBalaclavaA",
    };

    /// <summary>Записки, дневники, карты, коды и коллекционные карточки, в имени которых нет «Note» или «Key»
    /// (слово STRELOK 18.12: «ключи, записки с ключами и всякое такое… возможно, что-то в DLC лежит»).
    /// Раньше правило «записка или ключ» их не узнавало, и они уезжали с земли и из скриптовых слотов:
    /// в дампах так переставлены CanneryMemo, ClimbersJournal, IronRoadTrainMap, WaxCylinder*, RecipeCard*.</summary>
    static readonly HashSet<string> s_Documents = new(StringComparer.Ordinal)
    {
        // Карточки рецептов и чертежей.
        "GEAR_RecipeCardBarPemmican", "GEAR_RecipeCardFishcakes", "GEAR_RecipeCardPancakePeach",
        "GEAR_RecipeCardPieFishermans", "GEAR_RecipeCardPieForagers", "GEAR_RecipeCardPieMeat",
        "GEAR_RecipeCardPiePredator", "GEAR_RecipeCardPorridgeFruit", "GEAR_RecipeCardSoupPotato",
        "GEAR_RecipeCardSoupPtarmigan", "GEAR_RecipeCardSoupRabbit", "GEAR_RecipeCardSoupWhale",
        "GEAR_RecipeCardStewMeat", "GEAR_RecipeCardStewVegetables", "GEAR_RecipeCardStewWhale",
        "GEAR_BlueprintCard_BushcraftBow", "GEAR_BlueprintCard_WolfSkinHat", "GEAR_BlueprintCard_WolfSkinPants",
        // Фонограф-цилиндры, планшеты, вахтенные журналы, расшифровки, дневники, тайники и зацепки TFTFT.
        "GEAR_WaxCylinder1", "GEAR_WaxCylinder2", "GEAR_WaxCylinder3", "GEAR_WaxCylinder4", "GEAR_WaxCylinder5",
        "GEAR_WaxCylinder6", "GEAR_WaxCylinder7", "GEAR_WaxCylinder8", "GEAR_WaxCylinder9", "GEAR_WaxCylinder10",
        "GEAR_WaxCylinder11", "GEAR_WaxCylinder12", "GEAR_WaxCylinder13", "GEAR_WaxCylinder14", "GEAR_WaxCylinder15",
        "GEAR_WaxCylinder16",
        "GEAR_ClipBoardBunker_A", "GEAR_ClipBoardBunker_B", "GEAR_ClipBoardBunker_C", "GEAR_ClipBoardBunker_D",
        "GEAR_ClipBoardTale2_A", "GEAR_ClipBoardTale2_B", "GEAR_ClipBoardTale2_C", "GEAR_ClipBoardTale2_D",
        "GEAR_Logbook_A01", "GEAR_Logbook_A02", "GEAR_Logbook_A03", "GEAR_Logbook_A04",
        "GEAR_LogbookTale2_A01", "GEAR_LogbookTale2_A02", "GEAR_LogbookTale2_A03", "GEAR_LogbookTale2_A04",
        "GEAR_Tale1Transcript1", "GEAR_Tale1Transcript2", "GEAR_Tale1Transcript3", "GEAR_Tale1Transcript4",
        "GEAR_Tale3ForemanLog1", "GEAR_Tale3ForemanLog2", "GEAR_Tale3ForemanLog3", "GEAR_Tale3ForemanLog4",
        "GEAR_DarkwalkerDiary1", "GEAR_DarkwalkerDiary2", "GEAR_DarkwalkerDiary3", "GEAR_DarkwalkerDiary4",
        "GEAR_DarkwalkerDiary5", "GEAR_DarkwalkerDiary6", "GEAR_DarkwalkerDiary7", "GEAR_DarkwalkerDiary8",
        "GEAR_DarkwalkerDiary9", "GEAR_DarkwalkerDiary10", "GEAR_DarkwalkerDiary11",
        "GEAR_HiddenWallCache", "GEAR_HiddenWallCache2", "GEAR_HiddenWallCache3", "GEAR_HiddenWallCache4",
        "GEAR_BunkerClue1a", "GEAR_BunkerClue1b", "GEAR_BunkerClue1c", "GEAR_BunkerClue1d",
        "GEAR_Tale2SecurityChiefBones", "GEAR_SecurityChiefID", "GEAR_Rudiger_Watch",
        // IronRoad: карты, записка с катера, скрытая история поезда.
        "GEAR_IronRoadAnnaIslandMap1", "GEAR_IronRoadAnnaIslandMap2", "GEAR_IronRoadBoatMessagePlay",
        "GEAR_IronRoadChurchMap", "GEAR_IronRoadHIddenTrainLoreMcLeod", "GEAR_IronRoadTrainMap",
        // Дневники, письма, коды и памфлеты без «Note»/«Key» в имени.
        "GEAR_BankVaultCode", "GEAR_CanneryMemo", "GEAR_CannerySurvivalPath", "GEAR_CanyonFishingHutJournal",
        "GEAR_ClimbersJournal", "GEAR_DamGarbageLetter", "GEAR_Ep4RumoursWolfReport", "GEAR_Trader_Pamphlet",
        "GEAR_TraderWyattBones", "GEAR_TraderWyattBones_Returned", "GEAR_HankJournal1", "GEAR_HankHatchCode",
    };

    /// <summary>Вещи, которые игра убирает из мира сама через полминуты после загрузки (опыт 30.11: банку и баллон
    /// правило не касалось, а в сцене их стало 0). Это не потеря лута — по ним пересчёт пишет спокойной строкой.
    /// Опыт 13.12 (CoastalRegion, забег `sandbox126`): правило эти три вещи не двигало вовсе, а за 30 с игра сняла
    /// 8 батареек из 9, один синий факел из двух и лётную шапку — значит «ПРОПАЛИ» по ним было не нашей потерей.</summary>
    static readonly HashSet<string> s_GameRemoves = new(StringComparer.Ordinal)
    {
        "GEAR_RecycledCan", "GEAR_SprayPaintCan",
        "GEAR_CarBattery", "GEAR_BlueFlare", "GEAR_HatLeatherAviatorA",
    };

    /// <summary>Не участвует: исключение STRELOK, записки/ключи, запрет спавна. Метки сложности не читаются.</summary>
    static bool Skip(string raw) => SkipReason(raw).Length > 0;

    /// <summary>Почему вещь не участвует; пустая строка — участвует. Нужно и правилу, и дампу.</summary>
    static string SkipReason(string raw)
    {
        var n = NoSpawn.Clean(raw);
        if (n.Length == 0 || n == "GEAR_NULL") return "пустое имя";
        if (n.Contains("Note") || n.Contains("Key")) return "записка или ключ";
        if (s_Documents.Contains(n)) return "записка, дневник или коллекция";
        if (n.Contains("Poster")) return "плакат: должен висеть на стене";
        if (n.Contains("PostCard")) return "открытка: коллекционная";
        if (s_Excluded.Contains(n)) return "исключение";
        if (NoSpawn.IsBanned(n)) return "запрет";
        return "";
    }

    /// <summary>Скриптовая вещь остаётся в своём ящике: общие исключения (записка, ключ, запрет, список STRELOK)
    /// и особые вещи — поляроиды, карточки рецептов, мементо (решение STRELOK 2026-11-30).</summary>
    static bool KeepScripted(Container c, string raw)
    {
        var n = NoSpawn.Clean(raw);
        if (n.Length == 0 || n == "GEAR_NULL") return true;
        if (Skip(n)) return true;
        if (Special(n)) return true;
        try
        {
            var t = c.transform;
            for (int guard = 0; t != null && guard < 8; guard++, t = t.parent)
                if (Special(t.name)) return true;
        }
        catch { }
        return false;
    }

    /// <summary>Особые вещи и узлы сцены, которые не двигаем: поляроид, карточка рецепта, мементо.</summary>
    static bool Special(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return name.Contains("PostCard") || name.Contains("RecipeCard")
            || name.Contains("Memento") || name.Contains("Polaroid");
    }

    static string StateFile => Store.PathOf("shuffled.txt");
    static readonly HashSet<string> s_Done = new(StringComparer.Ordinal);
    static readonly Dictionary<string, float> s_DoneAt = new(StringComparer.Ordinal); // когда отметка поставлена в этом заходе
    static bool s_Loaded;

    static void LoadState()
    {
        if (s_Loaded) return;
        s_Loaded = true;
        try
        {
            if (!File.Exists(StateFile)) return;
            var all = new List<string>();
            foreach (var line in File.ReadAllLines(StateFile))
                if (!string.IsNullOrWhiteSpace(line)) all.Add(line.Trim());

            // Чистка: сохранение удалено (смерть или вручную) — его строки выбрасываем, иначе новый забег
            // с тем же именем получил бы «уже перемешано» и остался с ванильным лутом (вопрос STRELOK 30.11).
            var alive = ExistingSaves();
            string now = SaveName();
            int dropped = 0;
            if (alive.Count > 0)
            {
                var kept = new List<string>();
                foreach (var line in all)
                {
                    int bar = line.IndexOf('|');
                    var save = bar > 0 ? line.Substring(0, bar) : line;
                    int hash = save.IndexOf('#'); // ключ `сохранение#признаки`: имя сохранения — до `#`
                    if (hash > 0) save = save.Substring(0, hash);
                    if (save == now || alive.Contains(save)) kept.Add(line);
                    else dropped++;
                }
                if (dropped > 0)
                {
                    // Страховка: чистка не должна сносить историю целиком. Если список сохранений пуст или
                    // выбрасывается больше половины строк — не чистим, только предупреждаем: потерянная
                    // отметка стоит лишней тасовки, а стёртый файл — всех отметок разом (30.11).
                    if (alive.Count < 3 || dropped * 2 > all.Count)
                    {
                        PurgatoryMod.Log.Warning($"PUR лут: чистку отметок отменил — на диске {alive.Count} сохранений, " +
                                                     $"к выбросу {dropped} из {all.Count} строк");
                    }
                    else
                    {
                        try { File.Copy(StateFile, StateFile + ".bak", true); } catch { }
                        File.WriteAllLines(StateFile, kept);
                        PurgatoryMod.Log.Msg($"PUR лут: отметки — выброшено {dropped} строк удалённых сохранений " +
                                                 $"(всего было {all.Count}, осталось {kept.Count})");
                        dropped = 0;
                        all = kept;
                    }
                }
            }
            foreach (var line in all) s_Done.Add(line);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: отметки не прочитаны: " + ex.Message); }
    }

    /// <summary>Какие сохранения сейчас есть на диске. Сохранение — это ФАЙЛ без расширения
    /// (`…\Hinterland\TheLongDark\Survival\sandbox109`), старые лежат прямо в корне `TheLongDark`.
    /// По этому списку и чистим отметки удалённых сохранений.</summary>
    static HashSet<string> ExistingSaves()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var root in new[] { "TheLongDark", "TheLongDarkNoSync" })
            {
                var dir = Path.Combine(local, "Hinterland", root);
                if (!Directory.Exists(dir)) continue;
                foreach (var e in Directory.GetFileSystemEntries(dir))
                {
                    set.Add(Path.GetFileName(e));
                    if (!Directory.Exists(e)) continue;
                    foreach (var s in Directory.GetFileSystemEntries(e)) set.Add(Path.GetFileName(s));
                }
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: список сохранений не прочитан: " + ex.Message); }
        return set;
    }

    static void SaveState(string key)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile));
            File.AppendAllText(StateFile, key + Environment.NewLine);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: отметка не записана: " + ex.Message); }
    }

    static string SaveName()
    {
        try { return SaveGameSystem.GetCurrentSaveName() ?? "?"; } catch { return "?"; }
    }

    /// <summary>Файл сохранения на диске — ради времени создания (`…\TheLongDark\Survival\sandbox111`,
    /// старые лежат прямо в `…\TheLongDark`). Сохранение — файл (или папка) без расширения.</summary>
    static string SavePath(string save)
    {
        if (string.IsNullOrEmpty(save) || save == "?") return null;
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var root in new[] { "TheLongDark", "TheLongDarkNoSync" })
            {
                var dir = Path.Combine(local, "Hinterland", root);
                if (!Directory.Exists(dir)) continue;
                var direct = Path.Combine(dir, save);
                if (File.Exists(direct) || Directory.Exists(direct)) return direct;
                foreach (var sub in Directory.GetDirectories(dir))
                {
                    var deep = Path.Combine(sub, save);
                    if (File.Exists(deep) || Directory.Exists(deep)) return deep;
                }
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: файл сохранения не найден: " + ex.Message); }
        return null;
    }

    static string s_Token, s_TokenSave, s_TokenSeed;
    static bool s_TokenNoFile;
    static float s_TokenAt = -99f;

    /// <summary>Признаки забега: `зерно+время создания файла`. Имя файла забег НЕ идентифицирует: игра
    /// раздаёт свободный номер (`max+N`, начиная с 1), и номер удалённого забега достаётся новому —
    /// нашлось 14.12: отметка эпохи забегов 110–112 не пустила тасовку в новый `sandbox111`. Зерно мира
    /// (`GameManager.m_SceneTransitionData.m_GameRandomSeed`) бросается один раз при старте забега и живёт
    /// весь забег; время создания файла сохранения от записей не меняется (14.12: создан 03:41, записан
    /// 04:08 — время создания то же). Берём оба, чтобы смена одного не сбрасывала отметки.
    /// 23.12: кэш обязан сверять и зерно, а не только имя файла. После смерти сохранение удаляется, и новый
    /// забег получает то же имя (`sandbox83`) — со старым кэшем ключ оставался от погибшего забега, отметка
    /// `sandbox83#старое_зерно|MountainTownRegion` читалась как «уже перемешана», и Милтон остался ванильным.</summary>
    static string RunToken()
    {
        string save = SaveName();
        string seed = "?";
        try
        {
            var data = GameManager.m_SceneTransitionData;
            if (data != null) seed = data.m_GameRandomSeed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception ex) { seed = "?"; if (s_TokenSeed != seed) PurgatoryMod.Log.Warning("PUR лут: зерно забега не прочитано: " + ex.Message); }

        if (s_Token != null && s_TokenSave == save && s_TokenSeed == seed
            && (!s_TokenNoFile || Time.unscaledTime - s_TokenAt < 3f))
            return s_Token;

        string stamp = "?";
        var path = SavePath(save);
        try
        {
            if (path != null)
                stamp = File.GetCreationTimeUtc(path)
                    .ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch { }

        var token = seed + "+" + stamp;
        if (s_Token != token || s_TokenSave != save)
            PurgatoryMod.Log.Msg($"PUR лут: забег {save} — признаки {token} (зерно+время создания файла)");
        s_Token = token;
        s_TokenSave = save;
        s_TokenSeed = seed;
        s_TokenNoFile = path == null;
        s_TokenAt = Time.unscaledTime;
        return token;
    }

    /// <summary>Ключ отметки: `сохранение#признаки|сцена` (было `сохранение|сцена`, см. `RunToken`).</summary>
    static string CurrentKey(string scene) => SaveName() + "#" + RunToken() + "|" + scene;

    /// <summary>Строка отметки про ЭТОТ забег: сохранение совпало и хотя бы один признак забега тоже.
    /// Строка старого формата (без `#`) забегу не верит — вместо догадки сцена один раз перемешается
    /// заново (слово STRELOK 14.12).</summary>
    static bool Mine(string line, string save, string token)
    {
        int bar = line.IndexOf('|');
        if (bar <= 0) return false;
        var head = line.Substring(0, bar);
        int hash = head.IndexOf('#');
        if (hash <= 0) return false;
        if (!string.Equals(head.Substring(0, hash), save, StringComparison.OrdinalIgnoreCase)) return false;
        return SameRun(head.Substring(hash + 1), token);
    }

    /// <summary>Один ли забег: зерно и время создания сравниваем по отдельности, `?` — признак неизвестен.</summary>
    static bool SameRun(string known, string now)
    {
        var a = known.Split('+');
        var b = now.Split('+');
        for (int i = 0; i < 2; i++)
        {
            var x = i < a.Length ? a[i] : "";
            var y = i < b.Length ? b[i] : "";
            if (x.Length > 1 && y.Length > 1 && x == y) return true;
        }
        return false;
    }

    /// <summary>Перемешана ли сцена в этом забеге: точный ключ либо строка того же забега с другим
    /// признаком (например, файл сохранения ещё не был создан, а потом появился).</summary>
    static bool IsDone(string key)
    {
        if (s_Done.Contains(key)) return true;
        int bar = key.IndexOf('|');
        if (bar < 0) return false;
        string tail = key.Substring(bar);
        foreach (var line in s_Done)
            if (line.EndsWith(tail, StringComparison.Ordinal) && Mine(line, SaveName(), RunToken())) return true;
        return false;
    }

    /// <summary>Объект принадлежит локации, если его сцена — сама локация или её подсцена (`Имя_…`).</summary>
    static bool InLocation(string objScene, string scene) =>
        objScene == scene || (objScene != null && objScene.Length > scene.Length &&
                              objScene.StartsWith(scene, StringComparison.Ordinal) && objScene[scene.Length] == '_');

    static string s_Scene;
    static string s_Key;
    static bool s_Tried;
    static int s_PlayerId; // объект игрока: меняется при загрузке локации, даже если имя сцены то же

    internal static void Process()
    {
        if (!Ours) return;
        string scene;
        try { scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name; }
        catch { return; }
        if (string.IsNullOrEmpty(scene)) return;
        bool playing;
        GameObject player = null;
        try { player = GameManager.GetPlayerObject(); playing = player != null; } catch { playing = false; }
        string active = null;
        try { active = GameManager.m_ActiveScene; } catch { active = null; }
        if (!playing || string.IsNullOrEmpty(active) || active != scene) return;
        int playerId = 0;
        try { playerId = player.GetInstanceID(); } catch { }

        LoadState();
        string key = CurrentKey(scene);
        float now = Time.unscaledTime;

        // Ушли из локации, не дождавшись пересчёта, — его ожидание к ней больше не относится. Иначе на возврате
        // RecountDue замерит контейнеры посреди загрузки сцены (21.12: LakeRegion 45 → 122 → снова 45) и ложно
        // снимет отметку — регион тасуется заново при каждом заходе. Пересчёт — только в том же заходе (30 с).
        bool newVisit = scene != s_Scene || key != s_Key || playerId != s_PlayerId;
        if (newVisit && s_Key != null) s_Recounts.Remove(s_Key);

        // Отложенная самопроверка (одна проверка, без опроса): срабатывает, когда сцена активна и время пришло.
        RecountDue(scene, now);

        // Если тасовка успела пройти ДО старта забега (на предстартовом наборе), сразу после старта
        // снимаем отметку и перемешиваем настоящий набор — без ожидания пересчёта через 30 с (Волчья гора, 17:22).
        if (s_ProvisionalKey != null && s_ProvisionalKey == key && StartConditions.StartDone)
        {
            PurgatoryMod.Log.Msg($"PUR лут: старт забега прошёл — {key}: перемешиваю заново на настоящем наборе");
            Forget(key);
            s_ProvisionalKey = null;
            s_Tried = false;
            s_Samples = 0;
            s_LastBoxes = -1;
            s_SceneAt = now;
        }

        // Отметку проверяем до всех ожиданий: повторный заход должен сразу писать «уже перемешана».
        if (IsDone(key))
        {
            if (s_LoggedKeys.Add(key))
            {
                bool justNow = s_DoneAt.TryGetValue(key, out var doneAt) && now - doneAt < 5f;
                PurgatoryMod.Log.Msg(justNow
                    ? $"PUR лут: {scene} только что перемешана в этом заходе ({key}) — пропускаю повтор"
                    : $"PUR лут: {scene} в этом сохранении уже перемешана ({key}) — пропускаю");
            }
            return;
        }

        // Самопроверка (нашёл STRELOK 2026-11-30: пропала куртка дровосека). На новом забеге игра сперва
        // создаёт предстартовый набор объектов и через ~20 с строит настоящий: правило перетасовало первый,
        // и имена уехали в контейнеры, которых больше нет. Пересчёт ведёт RecountDue выше — по каждой локации
        // отдельно, одной проверкой, без опроса по секундам.

        if (s_Tried && scene == s_Scene && key == s_Key) return;

        if (newVisit)
        {
            s_Scene = scene;
            s_Key = key;
            s_PlayerId = playerId;
            s_SceneAt = now;
            s_Samples = 0;
            s_LastBoxes = -1;
            s_NextSample = 0f;
            s_Tried = false;
            // Тип сцены по классификации игры (SceneSet.m_IsOutdoors): помещение — быстрый замер, улица — старый.
            // Ошибка чтения — считаем улицей, чтобы не спешить с тасовкой.
            s_Indoor = false;
            try { s_Indoor = !GameManager.IsOutDoorsScene(scene); }
            catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: тип сцены не определён, считаю улицей: " + ex.Message); }
            // Ждать старт нужно только у нового забега: у загрузки сохранения старта не бывает вовсе,
            // и ждать там нечего (вход должен тасоваться быстро). Признак новый забег — сохранения ещё
            // нет на диске: игра пишет файл через несколько секунд после старта (30.11: `sandbox98`
            // появился в 19:57:11, а предстартовая тасовка была в 19:56:54).
            s_Settled = false;
            s_StartsAtEntry = StartConditions.Starts;
            s_NewRaid = !ExistingSaves().Contains(SaveName());
        }

        // Новый забег: игру сперва строит предстартовый набор и через ~25 с настоящий. Ждём отметку старта
        // (её ставит StartSettings.SetWeather), считая время от входа в эту сцену; если старта нет вовсе
        // (загрузка сохранения) — идём сразу. Тяжёлых списков тут не трогаем.
        if (!s_Settled)
        {
            bool started = StartConditions.Starts > s_StartsAtEntry;
            if (started || !s_NewRaid || now - s_SceneAt > 45f) s_Settled = true;
            else return;
        }

        // Сцена устоялась: несколько одинаковых замеров ЧИСЛА КОНТЕЙНЕРОВ подряд. Замер берём не каждый кадр,
        // а по шагу: вызов сам по себе — скан типа на 15–30 мс (урок 68), и в кадре он валил fps до 60 с.
        // Помещение — шаг 0,1 с и два совпадения подряд (3 одинаковых числа); улица — шаг 0,5 с и три совпадения
        // (4 одинаковых числа). Не дольше 60 с — дальше перемешиваем как есть.
        float step = s_Indoor ? IndoorStep : SampleStep;
        int need = s_Indoor ? IndoorMatches : SampleMatches;
        if (now < s_NextSample && now - s_SceneAt < 60f) return;
        s_NextSample = now + step;
        int boxes = Count(scene, "box");
        if (boxes == s_LastBoxes) s_Samples++;
        else { s_LastBoxes = boxes; s_Samples = 0; }
        if (s_Samples < need && now - s_SceneAt < 60f) return;

        s_Tried = true;

        // Всё — одним проходом сразу: сперва запреты целиком, потом тасовка. Так запреты и тасовка
        // укладываются в загрузку и не дёргают игру через 5–10 секунд после входа.
        float at = Time.unscaledTime;
        try { NoSpawn.SweepNow(scene); }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: обход перед тасовкой: " + ex.Message); }

        bool ok = false;
        try { ok = Run(scene); }
        catch (Exception ex) { PurgatoryMod.Log.Error("PUR лут: перемешивание упало: " + ex); }
        if (!ok)
        {
            PurgatoryMod.Log.Warning($"PUR лут: {scene} перемешана не полностью — отметку не ставлю, повторю при следующем входе");
            return;
        }
        s_Done.Add(key);
        s_DoneAt[key] = at;
        SaveState(key);
        s_ProvisionalKey = StartConditions.StartDone ? null : key;
        s_Recounts[key] = new Pending
        {
            At = at + 30f, Scene = scene, Boxes = s_RunBoxes, Items = s_RunItems, Starts = StartConditions.Starts,
        };
    }

    /// <summary>Ожидающий пересчёт после тасовки: когда сцена снова станет активной, сверим числа.</summary>
    struct Pending
    {
        public float At;
        public string Scene;
        public int Boxes, Items, Starts;
    }

    static readonly Dictionary<string, Pending> s_Recounts = new(StringComparer.Ordinal);
    static string s_ProvisionalKey;
    static float s_SceneAt;
    static int s_Samples, s_LastBoxes = -1;
    static bool s_Settled, s_Indoor;
    /// <summary>Шаг замера «сцена устоялась» для улицы. Сам замер — это `FindObjectsOfType<Container>`, то есть
    /// сканирование типа (15–30 мс, урок 68), поэтому в каждом кадре его держать нельзя: раз в полсекунды,
    /// три совпадения подряд — четыре одинаковых числа. Улица/регионы колышутся до ~1,2–1,5 с
    /// (MarshRegion 21.12: 97 → 90 → 52, стабильно с 1,24 с), поэтому у них шаг прежний.</summary>
    const float SampleStep = 0.5f;
    const int SampleMatches = 3;
    /// <summary>Помещение (замер `PUR ЗОНД2` 21.12): счётчики ровные с первого кадра (~0,4 с) до конца окна 4 с —
    /// CampOffice 10, Dam 110, SafeHouseA 5. Затемнение в домах чёрное (Alpha 1,00) до ~0,55–0,6 с, к 0,63 с
    /// альфа ещё 0,87. Быстрый шаг 0,1 с и два совпадения подряд (3 одинаковых числа, ~0,2 с): тасовка
    /// (0,06–0,08 с) заканчивается под затемнением. Решение STRELOK 21.12: адаптивный замер для помещений.</summary>
    const float IndoorStep = 0.1f;
    const int IndoorMatches = 2;
    static float s_NextSample;
    /// <summary>Счётчик стартов на входе в сцену: старт забега — это его рост, а не «Starts больше нуля»
    /// (в одной сессии бывает несколько забегов).</summary>
    static int s_StartsAtEntry;
    /// <summary>Сохранения ещё нет на диске — значит забег только начали, и старт ещё будет.</summary>
    static bool s_NewRaid;
    static int s_RunBoxes, s_RunItems;
    /// <summary>Участники тасовки по сценам (instanceID → имя): по ним пересчёт через 30 с видит, кто ушёл
    /// из правила и почему — в котелок, в контейнер или из мира вовсе (30.11: участников стало меньше на 7).</summary>
    static readonly Dictionary<string, Dictionary<int, (string name, string scene)>> s_Participants = new(StringComparer.Ordinal);
    static readonly HashSet<string> s_LoggedKeys = new(StringComparer.Ordinal);

    /// <summary>Отложенная самопроверка: единственная работа после тасовки, один вызов, без опроса по секундам.</summary>
    static void RecountDue(string scene, float now)
    {
        if (s_Recounts.Count == 0) return;
        foreach (var kv in new List<KeyValuePair<string, Pending>>(s_Recounts))
        {
            var p = kv.Value;
            if (p.Scene != scene) continue;

            // После тасовки в этой сессии прошёл ещё один старт забега — значит тасовали предстартовый
            // набор, настоящий пришёл позже (MountainTown 17:41). Снимаем отметку и тасуем заново сразу.
            if (StartConditions.Starts > p.Starts)
            {
                s_Recounts.Remove(kv.Key);
                PurgatoryMod.Log.Warning($"PUR лут: старт забега прошёл после тасовки — {kv.Key}: " +
                                           "снимаю отметку и перемешиваю настоящий набор");
                Forget(kv.Key);
                s_Tried = false;
                s_Samples = 0;
                s_LastBoxes = -1;
                s_SceneAt = now;
                return;
            }

            if (now < p.At) continue;
            s_Recounts.Remove(kv.Key);
            int after = Count(scene, "box");
            // Набор сменился — неважно, вырос он или уменьшился: на Волчьей горе предстартовый набор был
            // меньше настоящего (35 → 99), и проверка «стало вдвое меньше» рост пропускала (17:22).
            int big = Math.Max(after, p.Boxes);
            if (after > 0 && big > 0 && Math.Abs(after - p.Boxes) > big * 0.4f)
            {
                PurgatoryMod.Log.Warning($"PUR лут: набор сменился после тасовки (контейнеров {p.Boxes} → {after}) — " +
                                           $"{kv.Key}: снимаю отметку и перемешиваю заново");
                Forget(kv.Key);
                s_Tried = false;
                s_Samples = 0;
                s_LastBoxes = -1;
                s_SceneAt = now;
                return;
            }
            // Две разные величины — называем их по-разному: «участники» (те, что правило двигает) и «все вещи
            // сцены» (включая исключения). Раньше печатались одной парой «было/стало» и пугали ростом (30.11).
            PurgatoryMod.Log.Msg($"PUR лут: через 30 с после тасовки контейнеров {after} (было {p.Boxes}), " +
                                     $"участников на земле {GroundItems(scene).Count} (было {p.Items}), " +
                                     $"всего вещей в сцене {Count(scene, "item")}");
            ReportLeft(p.Scene);
        }
    }

    /// <summary>Убрать отметку о перемешивании: из памяти и из файла, чтобы правило отработало заново.</summary>
    static void Forget(string key)
    {
        s_Done.Remove(key);
        s_DoneAt.Remove(key);
        try
        {
            if (!File.Exists(StateFile)) return;
            int bar = key.IndexOf('|');
            string tail = bar >= 0 ? key.Substring(bar) : "";
            var rest = new List<string>();
            foreach (var line in File.ReadAllLines(StateFile))
            {
                var t = line.Trim();
                if (t.Length == 0) continue;
                if (t == key) continue;
                // Та же сцена того же забега под другим признаком — тоже снимаем, иначе отметка вернётся.
                if (tail.Length > 0 && t.EndsWith(tail, StringComparison.Ordinal) && Mine(t, SaveName(), RunToken()))
                    continue;
                rest.Add(t);
            }
            File.WriteAllLines(StateFile, rest);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: отметка не снята: " + ex.Message); }
    }

    static Container[] ContainersOf(string scene)
    {
        var list = new List<Container>();
        foreach (var c in UnityEngine.Object.FindObjectsOfType<Container>())
            if (c != null && c.gameObject != null && InLocation(c.gameObject.scene.name, scene)) list.Add(c);
        return list.ToArray();
    }

    static PrefabSpawn[] SpawnsOf(string scene)
    {
        var list = new List<PrefabSpawn>();
        foreach (var s in UnityEngine.Object.FindObjectsOfType<PrefabSpawn>())
            if (s != null && s.gameObject != null && InLocation(s.gameObject.scene.name, scene)) list.Add(s);
        return list.ToArray();
    }

    static int Count(string scene, string what)
    {
        if (what == "box") return ContainersOf(scene).Length;
        if (what == "spot") return SpawnsOf(scene).Length;
        int n = 0;
        foreach (var g in UnityEngine.Object.FindObjectsOfType<GearItem>())
            if (g != null && g.gameObject != null && InLocation(g.gameObject.scene.name, scene)) n++;
        return n;
    }

    /// <summary>Имена будущих вещей контейнера: записи `m_Items` без созданной вещи и `m_GearToInstantiate`.</summary>
    static void NamesOf(Container c, List<string> movable, List<string> fixedNames)
    {
        void Add(string n)
        {
            if (string.IsNullOrEmpty(n)) return;
            if (Skip(n)) fixedNames.Add(n); else movable.Add(n);
        }
        try
        {
            if (c.m_Items != null)
                foreach (var o in c.m_Items)
                {
                    if (o == null || o.m_GearItem != null) continue;
                    Add(o.m_GearItemName);
                }
            if (c.m_GearToInstantiate != null)
                foreach (var n in c.m_GearToInstantiate) Add(n);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning($"PUR лут: имена {c.name}: {ex.Message}"); }
    }

    /// <summary>Заменить имена контейнера на новый список: созданные вещи внутри остаются на месте.
    /// Возвращает true, только если запись действительно прошла.</summary>
    static bool SetNames(Container c, List<string> names)
    {
        try
        {
            if (c.m_Items != null)
                for (int i = c.m_Items.Count - 1; i >= 0; i--)
                {
                    var o = c.m_Items[i];
                    if (o == null || o.m_GearItem == null) c.m_Items.RemoveAt(i);
                }
            c.m_GearToInstantiate?.Clear();
            foreach (var n in names) c.m_GearToInstantiate.Add(n);
            return true;
        }
        catch (Exception ex)
        {
            PurgatoryMod.Log.Warning($"PUR лут: имена не записаны в {c.name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Вещи на земле локации — те же условия, что в DebugPanels F2 (не в инвентаре, не в сумке, не в контейнере).
    /// Вещь, побывавшая у игрока, — не лут мира: брошенные факел, приманка или что угодно иное остаются там, где их
    /// бросили (решение STRELOK 21.12; зонд подтвердил: после броска `m_BeenInPlayerInventory` и `m_HasBeenOwnedByPlayer` — True).</summary>
    static List<GearItem> GroundItems(string scene)
    {
        var list = new List<GearItem>();
        foreach (var g in UnityEngine.Object.FindObjectsOfType<GearItem>())
        {
            if (g == null || g.gameObject == null) continue;
            if (!InLocation(g.gameObject.scene.name, scene)) continue;
            bool skip = false;
            try
            {
                skip = g.m_InPlayerInventory || g.m_BeenInPlayerInventory || g.m_HasBeenOwnedByPlayer
                    || g.m_InsideContainer || g.m_IsInSatchel || InsideDevice(g);
            }
            catch { }
            if (skip || GearWorld.OnPlayer(g) || Skip(g.name)) continue;
            try { if (BeachLoot.IsBeach(g)) continue; } catch { }
            list.Add(g);
        }
        return list;
    }

    static bool Run(string scene)
    {
        var log = PurgatoryMod.Log;
        s_Moved.Clear();

        // --- контейнеры: участвуют все, кроме прибойных. Замковые (монтировка, ключ, ножовка, кодовый) тоже
        // тасуются — решение STRELOK 2026-11-30; их содержимое просто появляется при вскрытии. ---
        var boxes = new List<Container>();
        int nLock = 0, nBeach = 0, nTara = 0, nAll = 0; // nAll — все контейнеры сцены, как считает Count(scene,"box")
        foreach (var c in ContainersOf(scene))
        {
            if (c == null || c.gameObject == null) continue;
            nAll++;
            bool locked = false, beach = false;
            try { locked = c.IsLocked(); } catch { }
            try { beach = BeachLoot.IsBeach(c); } catch { }
            if (locked) nLock++;
            if (beach) { nBeach++; continue; }
            // Своя тара (чемоданчик сигнального пистолета) вне тасовки с обеих сторон: чужие имена туда
            // не пишем и её собственные не двигаем — у неё слоты под ракеты и пистолет (слово STRELOK 14.12).
            if (PlaceForbidden(c.transform, out string tara))
            {
                nTara++;
                log.Msg($"PUR лут: контейнер {c.name} {P(c.transform.position)} — своя тара ({tara}), не трогаю");
                continue;
            }
            boxes.Add(c);
        }

        var spots = new List<PrefabSpawn>();
        foreach (var s in SpawnsOf(scene))
        {
            if (s == null || s.gameObject == null) continue;
            var names = new List<string>();
            try
            {
                if (s.m_PrefabList != null)
                    foreach (var e in s.m_PrefabList)
                    {
                        var go = e?.m_Prefab;
                        if (go != null) names.Add(go.name);
                    }
            }
            catch { }
            if (names.Count == 0) continue;
            bool useful = false;
            foreach (var n in names) if (!Skip(n)) { useful = true; break; }
            if (!useful) continue;
            spots.Add(s);
        }

        // --- имена: собрать, перемешать так, чтобы ни одно не осталось в своём контейнере ---
        var movable = new Dictionary<Container, List<string>>();
        var fixedNames = new Dictionary<Container, List<string>>();
        var pool = new List<(string name, Container origin)>();
        foreach (var c in boxes)
        {
            var mov = new List<string>();
            var fix = new List<string>();
            NamesOf(c, mov, fix);
            movable[c] = mov;
            fixedNames[c] = fix;
            foreach (var n in mov) pool.Add((n, c));
        }
        int namesBefore = pool.Count;
        var rng = new System.Random(unchecked(Environment.TickCount ^ scene.GetHashCode()));

        // Слоты: сколько имён получает каждый контейнер (число сохраняется) и чьи имена в них стоят.
        var owner = new List<Container>();
        foreach (var c in boxes)
            for (int i = 0; i < movable[c].Count; i++) owner.Add(c);
        var mixed = AssignNoOwn(owner, pool, rng, out int tries, out int ownLeft, out var originAt);

        // Раскладка по контейнерам вместе с тем, откуда имя пришло: так видно «своё» имя и можно его перенести.
        var layout = new Dictionary<Container, List<(string name, Container origin)>>();
        int at = 0;
        foreach (var c in boxes)
        {
            var mine = new List<(string name, Container origin)>();
            int keep = movable[c].Count;
            for (int i = 0; i < keep && at < mixed.Count; i++)
            {
                mine.Add((mixed[at], at < originAt.Count ? originAt[at] : null));
                at++;
            }
            layout[c] = mine;
        }

        // Если тасовка не смогла убрать имя из родного контейнера (все имена лежат в одном ящике — обмен
        // невозможен), переносим его в любой другой контейнер: общее число имён сохраняется.
        int carried = 0;
        foreach (var c in boxes)
        {
            var mine = layout[c];
            for (int i = mine.Count - 1; i >= 0; i--)
            {
                if (mine[i].origin != c) continue;
                // Цель берём из чужих ящиков, а не «любой»: при двух контейнерах и одном имени
                // `boxes[rng.Next(boxes.Count)]` в половине случаев возвращал родной ящик, имя оставалось дома,
                // и в лог шла красная строка «осталось 1» (IceCaveA, 13.12).
                var target = Other(boxes, c, rng);
                if (target == null) continue; // контейнер один — переносить некуда, это не поломка
                var name = mine[i];
                mine.RemoveAt(i);
                layout[target].Add(name);
                carried++;
                log.Msg($"PUR лут: имя {name.name} | своего места не нашлось — перенесено {At(c)} → {At(target)}");
            }
        }

        /// <summary>Случайный контейнер, кроме указанного; <c>null</c> — других нет.</summary>
        static Container Other(List<Container> list, Container self, System.Random rng)
        {
            if (list.Count < 2) return null;
            int start = rng.Next(list.Count);
            for (int k = 0; k < list.Count; k++)
            {
                int i = (start + k) % list.Count;
                if (list[i] != self) return list[i];
            }
            return null;
        }

        // Перенос состоялся — «своих мест» стало меньше на перенесённое. Считаем до строки итога, иначе
        // она врёт: «своих мест 1 (перенесено 1)» (проверка 13.12 в IceCaveA).
        if (carried > 0) ownLeft = Math.Max(0, ownLeft - carried);

        int written = 0;
        bool ok = true;
        foreach (var c in boxes)
        {
            var mine = new List<string>(fixedNames[c]);
            foreach (var e in layout[c])
            {
                if (e.origin != null && e.origin != c)
                    log.Msg($"PUR лут: имя {e.name} | {At(e.origin)} → {At(c)}");
                mine.Add(e.name);
            }
            if (SetNames(c, mine)) written += mine.Count;
            else ok = false;
        }

        // --- скриптовые вещи контейнеров (`m_ScriptedItemPrefabs` — массив ссылок на префабы, не имена):
        // двигаем той же чистой перестановкой. Вещь та же, ящик другой, ничего не создаётся.
        // Поляроиды, карточки рецептов и мементо остаются на месте (решение STRELOK 2026-11-30).
        // Уже вскрытые ящики пропускаем: их содержимое игра уже создала, ссылку двигать поздно. ---
        var slots = new List<(Container c, int idx)>();
        var pairs = new List<(GameObject go, Container from)>();
        int nScripted = 0, scriptedStayed = 0;
        foreach (var c in boxes)
        {
            bool inspected = false;
            try { inspected = c.IsInspected(); } catch { }
            if (inspected) continue;
            var arr = c.m_ScriptedItemPrefabs;
            if (arr == null) continue;
            for (int i = 0; i < arr.Length; i++)
            {
                var go = arr[i];
                if (go == null) continue;
                nScripted++;
                if (KeepScripted(c, go.name)) { scriptedStayed++; continue; }
                slots.Add((c, i));
                pairs.Add((go, c));
            }
        }
        int scriptedMoved = 0;
        if (slots.Count > 1)
        {
            Shuffle(pairs, rng);
            var prefs = new List<GameObject>(pairs.Count);
            var prefFrom = new List<Container>(pairs.Count);
            var ownerOf = new List<Container>(slots.Count);
            foreach (var p in pairs) { prefs.Add(p.go); prefFrom.Add(p.from); }
            foreach (var s in slots) ownerOf.Add(s.c);
            Repair(ownerOf, prefs, prefFrom, rng);
            for (int i = 0; i < slots.Count; i++)
            {
                try
                {
                    var arr = slots[i].c.m_ScriptedItemPrefabs;
                    if (arr == null || slots[i].idx >= arr.Length) continue;
                    arr[slots[i].idx] = prefs[i];
                }
                catch (Exception ex)
                {
                    log.Warning($"PUR лут: скриптовая ссылка не записана в {slots[i].c.name}: {ex.Message}");
                    continue;
                }
                if (prefFrom[i] != slots[i].c)
                {
                    scriptedMoved++;
                    log.Msg($"PUR лут: скриптовая вещь {prefs[i].name} | {At(prefFrom[i])} → {At(slots[i].c)}");
                }
            }
        }

        // --- вещи на земле: каждая уходит на чужое место. Места — точки раскладчиков и места других
        // вещей, поэтому вещь сдвигается, даже когда раскладчиков меньше, чем вещей (STRELOK 30.11).
        // Места чистятся по расстоянию: вещь часто лежит ровно на своём раскладчике, и без чистки одно
        // место попадало в список дважды — на нём оказывались две вещи (нашёл STRELOK 30.11). ---
        var items = GroundItems(scene);
        int itemsBefore = items.Count;
        // Запомнить участников: пересчёт через 30 с по этому списку скажет, кто ушёл из правила и почему.
        var mine0 = new Dictionary<int, (string name, string scene)>();
        foreach (var g in items)
            try { mine0[g.GetInstanceID()] = (g.name, g.gameObject.scene.name); } catch { }
        s_Participants[scene] = mine0;

        var places = new List<Vector3>();
        int lowPlaces = 0;
        void AddPlace(Vector3 p, Transform src)
        {
            foreach (var q in places)
                if ((q - p).sqrMagnitude < Spacing * Spacing) return;
            // Щель опорой не считается (слово STRELOK 14.12): под лобовым стеклом машины влезает только
            // батончик, а правило ставило туда аккумулятор. Мерим, сколько места над точкой.
            if (Headroom(p, out float h, out string above))
            {
                bool underGlass = above.Contains("Glass") && h < GlassHeadroom;
                if (h < MinHeadroom || underGlass)
                {
                    lowPlaces++;
                    log.Msg($"PUR лут: место {P(p)} пропущено — {(underGlass ? "под стеклом машины" : "над точкой низко")}, " +
                            $"сверху {h * 100f:0f} см ({above})");
                    return;
                }
            }
            // Три точки под лобовым стеклом в каждой машине (середина и два края) — не наши места. Имена взяты
            // из дампа сцены: `…/ENCAMPMENT_CarSedan*/GearSpawners/` (STRELOK 14.12: «их три, а не одна»).
            string carFront = CarFrontSpot(src);
            if (carFront.Length > 0)
            {
                lowPlaces++;
                log.Msg($"PUR лут: место {P(p)} пропущено — под лобовым стеклом машины ({carFront})");
                return;
            }
            // Ремонт 23.12: точка `SpawnPrefab_TruckLoot` в разбитом грузовике (`ENCAMPMENT_CarTruck_Damaged`) —
            // между сиденьями. Сидя в машине, персонаж не доворачивает голову; мелкую книгу (`GEAR_BookIceFishing`,
            // 01:48:43) там не поднять. Такие точки в перестановку не берём — как и три точки под лобовым стеклом.
            string carCabin = CarCabinSpot(src);
            if (carCabin.Length > 0)
            {
                lowPlaces++;
                log.Msg($"PUR лут: место {P(p)} пропущено — в кабине машины не дотянуться ({carCabin})");
                return;
            }
            // Места внутри своих ящиков и чемоданчиков тоже не наши: у чемоданчика сигнального пистолета
            // слоты под ракеты и сам пистолет, трос туда не лезет (слово STRELOK 14.12).
            if (PlaceForbidden(src, out string where))
            {
                lowPlaces++;
                log.Msg($"PUR лут: место {P(p)} пропущено — своя тара ({where})");
                return;
            }
            // Место на крыше/высокой опоре — не наше (ремонт 23.12): если опора под точкой висит над полом
            // выше MaxSupportDrop, ставить туда нечего. 21.12 так уехала сковорода на `Aurora_Control` вышки.
            if (CastDown(p + Vector3.up * 0.5f, out var hit))
            {
                // Почтовые ящики (STRELOK 23.12 03:04): `INTERACTIVE_MailBoxA` с точками `SpawnPrefab_mailbox`
                // и лежащими сверху книгами. Предмет крупнее внутреннего объёма встаёт на крышку ящика и торчит
                // как бельмо (в логе 03:03:01 так встали 5 вещей, в том числе `GEAR_BookMending`).
                if (IsMailbox(hit.collider, out string mailboxName))
                {
                    lowPlaces++;
                    log.Msg($"PUR лут: место {P(p)} пропущено — почтовый ящик ({mailboxName})");
                    return;
                }
                float drop = SupportDrop(p, hit.collider, hit.point.y, out string below);
                if (drop > MaxSupportDrop && !UnderCeiling(p, hit.point.y))
                {
                    lowPlaces++;
                    log.Msg($"PUR лут: место {P(p)} пропущено — высоко над полом, {drop:0.0} м ({hit.collider.name} → {below})");
                    return;
                }
            }
            places.Add(p);
        }
        // Места берём как заданы — точка раскладчика или место другой вещи. Пол под вещью ищет `PlaceOnGround`:
        // ближайшая поверхность вниз от точки, поэтому полка и стол остаются собой, а вещь встаёт на свою
        // поверхность по своему низу.
        foreach (var s in spots) AddPlace(s.transform.position, s.transform);
        foreach (var g in items) AddPlace(g.transform.position, g.transform);
        Shuffle(places, rng);

        var used = new bool[places.Count];
        int moved = 0, stayed = 0, unusable = 0, loose = 0, raw = 0;
        var whyStats = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var g in items)
        {
            var from = g.transform.position;
            var fromRot = g.transform.rotation;
            bool placed = false;

            // Три круга по свободным местам: сначала как надо (пол + сторож), потом без сторожа, потом без пола.
            // Ни одна вещь не должна остаться там, где лежала (решение STRELOK 30.11) — сторож только выбирает
            // место, а не запрещает постановку. «Осталась на месте» остаётся лишь когда свободных мест нет вовсе.
            for (int phase = 0; phase < 3 && !placed; phase++)
            {
                for (int p = 0; p < places.Count && !placed; p++)
                {
                    if (used[p] || Vector3.Distance(places[p], from) <= AwayFrom) continue;
                    if (!TryPlace(g, from, fromRot, places[p], rng, phase, out float gap, out string why))
                    {
                        if (phase == 0)
                        {
                            unusable++;
                            whyStats[why] = whyStats.TryGetValue(why, out int c) ? c + 1 : 1;
                        }
                        continue;
                    }
                    used[p] = true;
                    s_Moved.Add(g.GetInstanceID());
                    placed = true;
                    moved++;
                    if (phase == 1) loose++;
                    if (phase == 2) raw++;
                    var note = phase == 0 ? "" : phase == 1 ? " (место тесное)" : " (опоры нет)";
                    log.Msg($"PUR лут: вещь {g.name} | {P(from)} → {P(places[p])} | низ над поверхностью {gap * 100f:0.0} см | опора {why}{note}");
                }
            }
            if (!placed)
            {
                stayed++;
                log.Msg($"PUR лут: вещь {g.name} | {P(from)} → осталась на месте: свободных мест нет");
            }
        }
        int itemsAfter = GroundItems(scene).Count;
        int doubles = Doubles(scene);
        // Двойники: место могло достаться от вещи, которой самой места не хватило — она осталась на своём, и соседняя
        // села ей ровно в точку (14.12: `Torch` на `KeroseneLamp`, `FlareGunAmmoSingle` на `Fuse`, 0.00 м).
        if (doubles > 0)
        {
            int separated = ReSpaceDoubles(scene, rng);
            int left = Doubles(scene);
            log.Msg($"PUR лут: двойников было {doubles}, разведено {separated}, осталось {left}");
            doubles = left;
        }
        // Почему места не годились — топ-3 строкой: без этого отказ приходилось разбирать догадками
        // (14.12: «переставлено 0» и ни одной причины в логе).
        if (whyStats.Count > 0)
        {
            var top = new List<KeyValuePair<string, int>>(whyStats);
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            var parts2 = new List<string>();
            for (int i = 0; i < top.Count && i < 3; i++) parts2.Add($"{top[i].Key} ×{top[i].Value}");
            log.Msg("PUR лут: почему места не годились — " + string.Join("; ", parts2));
        }

        log.Msg($"PUR лут: сцена {scene} перемешана (перестановка) | контейнеров {boxes.Count}, мест на земле {spots.Count} (годных {places.Count}, щелей {lowPlaces}) | " +
                $"имён было {namesBefore}, записано {written} (имён в пуле {at}) | своих мест у имён {ownLeft} (прогонов {tries}, перенесено {carried}) | " +
                $"вещей на земле было {itemsBefore}, переставлено {moved}, осталось на месте {stayed}, стало {itemsAfter}, двойников {doubles} | " +
                $"мест не годилось {unusable}, без сторожа {loose}, без пола {raw} | " +
                $"скриптовых {nScripted} (тасуются {slots.Count}, переставлено {scriptedMoved}, остались {scriptedStayed}) | " +
                $"пропущено: прибойных {nBeach}; замков {nLock} (участвуют); своей тары {nTara} | сцены: {SceneBreakdown(scene)}");
        // Та же мера, что у пересчёта через 30 с (`Count(scene,"box")`): иначе «было» (без прибойных и своей тары)
        // сравнивалось бы со «стало» (все контейнеры) и на прибойных сценах давало бы ложную смену набора.
        s_RunBoxes = nAll;
        s_RunItems = itemsBefore;
        // Один ящик — переносить некуда, «своё место» у имени не убрать по определению: это не поломка
        // правила, а пустая работа (IceCaveA, 13.12). Ошибкой зовём только случай, когда ящики есть.
        if (ownLeft > 0 && carried == 0)
        {
            if (boxes.Count < 2)
                log.Msg($"PUR лут: имён в пуле {ownLeft}, контейнер для имён один — убрать «своё место» некуда, оставляю как есть");
            else
                log.Error($"PUR лут: не удалось убрать все имена из своих контейнеров — осталось {ownLeft}");
        }
        if (doubles > 0)
            log.Warning($"PUR лут: на одной точке больше одной вещи — двойников {doubles}");
        int namesTotal = namesBefore + CountFixed(fixedNames);
        if (itemsAfter != itemsBefore || written != namesTotal)
            log.Error($"PUR лут: СВЕРКА НЕ СОШЛАСЬ — вещей на земле было {itemsBefore}, стало {itemsAfter}; имён было {namesTotal}, записано {written}");
        WriteDump(scene);
        return ok;
    }

    static int CountFixed(Dictionary<Container, List<string>> fixedNames)
    {
        int n = 0;
        foreach (var kv in fixedNames) n += kv.Value.Count;
        return n;
    }

    /// <summary>Дамп того, что правило видит: все контейнеры и раскладчики локации с координатами, содержимым
    /// и пометками. Пишется при перемешивании в `UserData\Purgatory\loot-containers.txt` — по нему видно,
    /// 25 контейнеров это или 91 (STRELOK 2026-11-30: просил список, чтобы не спорить о цифрах).</summary>
    static void WriteDump(string scene)
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            var boxes = ContainersOf(scene);
            var spots = SpawnsOf(scene);
            sb.AppendLine($"сцена {scene} | контейнеров {boxes.Length} | раскладчиков {spots.Length} | {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            foreach (var c in boxes)
            {
                var mov = new List<string>();
                var fix = new List<string>();
                NamesOf(c, mov, fix);
                string path = "";
                try
                {
                    var t = c.transform;
                    var chain = new List<string>();
                    while (t != null && chain.Count < 8) { chain.Insert(0, t.name); t = t.parent; }
                    path = string.Join("/", chain);
                }
                catch { }
                bool locked = false, beach = false, corpse = false;
                try { locked = c.IsLocked(); } catch { }
                try { beach = BeachLoot.IsBeach(c); } catch { }
                try { corpse = c.m_IsCorpse; } catch { }
                var p = c.transform.position;
                var scripted = new List<string>();
                try
                {
                    if (c.m_ScriptedItemPrefabs != null)
                        foreach (var e in c.m_ScriptedItemPrefabs)
                            if (e != null) scripted.Add(e.ToString());
                }
                catch { }
                sb.AppendLine($"контейнер {c.name} | сцена {c.gameObject.scene.name} | поз ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) | " +
                              $"имена {mov.Count} (+{fix.Count} не участвуют) | замок {locked} | скрипт {scripted.Count} | труп {corpse} | прибой {beach} | путь {path} | " +
                              $"тасуются: {Names(mov)} | остаются: {Names(fix)} | скриптовые: {Names(scripted)}");
            }
            foreach (var s in spots)
            {
                var p = s.transform.position;
                int variants = 0;
                try { variants = s.m_PrefabList == null ? 0 : s.m_PrefabList.Length; } catch { }
                string path = "";
                try
                {
                    var t = s.transform;
                    var chain = new List<string>();
                    while (t != null && chain.Count < 8) { chain.Insert(0, t.name); t = t.parent; }
                    path = string.Join("/", chain);
                }
                catch { }
                sb.AppendLine($"раскладчик {s.name} | сцена {s.gameObject.scene.name} | поз ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) | вариантов {variants} | " +
                              $"мест {s.m_NumToSpawnMax} | шанс пусто {s.m_ChanceOfNoSpawn} | рядом вещей {Near(p, scene)} | путь {path} | " +
                              $"кладёт: {VariantNames(s)}");
            }
            // Вещи на земле с причиной: почему вещь не участвует — видно строкой, а не догадкой
            // (STRELOK 2026-11-30: тяжёлый молот остаётся на месте, причина была неизвестна).
            sb.AppendLine();
            foreach (var g in GearItemsOf(scene))
            {
                var p = g.transform.position;
                sb.AppendLine($"вещь {g.name} | поз ({p.x:0.0}, {p.y:0.0}, {p.z:0.0}) | {Why(g)}");
            }
            var file = Store.PathOf($"loot-containers-{scene}.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, sb.ToString(), System.Text.Encoding.UTF8);
            PurgatoryMod.Log.Msg($"PUR лут: дамп контейнеров — {file}");
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: дамп не записан: " + ex.Message); }
    }

    /// <summary>Кто из переставленных вещей больше не участник — с причиной, и кто пропал из мира вовсе.
    /// Нужно, чтобы отличить «вещь ушла в котелок, контейнер или инвентарь» от потери лута (30.11).</summary>
    static void ReportLeft(string scene)
    {
        if (!s_Participants.TryGetValue(scene, out var was) || was.Count == 0) return;
        var live = new Dictionary<int, GearItem>();
        foreach (var g in GearItemsOf(scene))
            try { live[g.GetInstanceID()] = g; } catch { }
        var were = new List<string>();
        var lost = new List<(string name, string scene)>();
        foreach (var kv in was)
        {
            if (!live.TryGetValue(kv.Key, out var g)) { lost.Add(kv.Value); continue; }
            string why;
            try { why = Why(g); } catch { why = "причина не прочитана"; }
            if (why.StartsWith("на земле, участвует", StringComparison.Ordinal)) continue;
            were.Add($"{kv.Value.name} — {why}");
        }
        if (were.Count > 0)
            PurgatoryMod.Log.Msg($"PUR лут: из участников вышли {were.Count}: {Names(were)}");
        if (lost.Count == 0) return;

        // Вещь из выгруженной подсцены (SANDBOX, DLC) не пропала: игра её пересоздаст при загрузке.
        // Ошибкой называем только то, чья сцена всё ещё жива, — иначе красная строка пугала зря (13.12).
        var real = new List<string>();
        var unloaded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in lost)
        {
            bool loaded;
            try
            {
                var s = UnityEngine.SceneManagement.SceneManager.GetSceneByName(e.scene);
                loaded = s.IsValid() && s.isLoaded;
            }
            catch { loaded = true; }
            if (loaded) real.Add(e.name); else unloaded.Add(e.scene);
        }
        if (unloaded.Count > 0)
            PurgatoryMod.Log.Msg($"PUR лут: подсцены выгружены ({string.Join(", ", unloaded)}) — " +
                                     $"{lost.Count - real.Count} вещей ушли из подсчёта, это не потеря");
        if (real.Count == 0) return;

        // Сколько таких же вещей есть в сцене сейчас: если меньше — вещь правда ушла из мира. Вещи, которые
        // игра убирает сама (`s_GameRemoves`), пишем спокойной строкой, а не ошибкой (опыт 30.11).
        // Смена номера (instance ID) при пересоздании подсцены — не потеря: вещь есть, она просто новая (13.12).
        var groups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var n in real) groups[n] = groups.TryGetValue(n, out var cnt) ? cnt + 1 : 1;
        var known = new List<string>();
        var recreated = new List<string>();
        var parts = new List<string>();
        foreach (var kv in groups)
        {
            int alive = 0;
            foreach (var g in live.Values) if (g != null && g.name == kv.Key) alive++;
            var text = $"{kv.Key} ×{kv.Value} (таких в сцене сейчас {alive})";
            if (s_GameRemoves.Contains(kv.Key)) known.Add(text);
            else if (alive >= kv.Value) recreated.Add(text);
            else parts.Add(text);
        }
        if (known.Count > 0)
            PurgatoryMod.Log.Msg("PUR лут: игра убрала сама: " + string.Join(", ", known) +
                                     " — это не потеря (проверено опытом 30.11)");
        if (recreated.Count > 0)
            PurgatoryMod.Log.Msg("PUR лут: вещи на месте, сменился номер (пересозданы игрой): " +
                                     string.Join(", ", recreated));
        if (parts.Count > 0)
            PurgatoryMod.Log.Error($"PUR лут: ПРОПАЛИ из мира {real.Count}: " + string.Join(", ", parts));
    }

    /// <summary>Что раскладчик кладёт — до 6 имён префабов строкой. Нужно, чтобы понять точку по содержимому:
    /// `SpawnPrefab_Dash` (панель) не спутать с нишей для воды (STRELOK 14.12: «странные имена, это точно панель?»).</summary>
    static string VariantNames(PrefabSpawn s)
    {
        try
        {
            if (s.m_PrefabList == null) return "—";
            var names = new List<string>();
            foreach (var e in s.m_PrefabList)
            {
                var go = e?.m_Prefab;
                if (go != null && names.Count < 6) names.Add(go.name);
            }
            return names.Count == 0 ? "—" : string.Join(", ", names);
        }
        catch { return "—"; }
    }

    static void Shuffle<T>(List<T> list, System.Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    /// <summary>Поставить вещь на поверхность по универсальному правилу (слова STRELOK 14.12: коллайдер,
    /// нижняя грань, поворот при укладке).
    ///
    /// Раньше мы просто присваивали `transform.position` из точки: у моделей TLD разный низ (пивот не на
    /// нижней грани), поэтому чужая вещь в чужой точке уходила в землю, под снег или внутрь геометрии.
    ///
    /// Правило: 1) луч вниз из точки (+0,5 м) находит **ближайшую** поверхность — в будке это пол будки,
    /// на полке — полка, крыша над вещью не мешает; 2) вещь поворачивается вокруг вертикали и наклоняется
    /// по нормали пола, если уклон до <see cref="MaxTilt"/>; 3) низ вещи (`Renderer.bounds`) ставится на
    /// поверхность с зазором <see cref="SnapGap"/>; 4) сторож <see cref="Clear"/> — вещь не должна влезать
    /// в чужие коллайдеры. `false` — место не годится, вещь возвращается где стояла.
    ///
    /// Штатный `GearItem.StickToGroundAndOrientOnSlope` пробовали первым (14.12): его луч в 24 случаях из 26
    /// не нашёл пола на тех же точках, где наш простой `Physics.RaycastAll` его находит, а низ ставил на
    /// 1–2 см ниже поверхности. Поэтому правило своё, из тех же примитивов, что уже работали в игре.</summary>
    static bool TryPlace(GearItem gi, Vector3 from, Quaternion fromRot, Vector3 to, System.Random rng, int phase,
                         out float gap, out string why)
    {
        gap = 0f;
        why = "";
        try
        {
            // 1. Ставим вещь в точку и доворачиваем вокруг вертикали — от исходного поворота.
            float yaw = fromRot.eulerAngles.y + (float)rng.NextDouble() * 360f;
            var q = Quaternion.Euler(0f, yaw, 0f);
            gi.transform.rotation = q;
            gi.transform.position = new Vector3(to.x, to.y, to.z);
            if (!WorldBounds(gi, out var b))
            {
                Put(gi, from, fromRot);
                why = "у вещи нет габаритов";
                return false;
            }

            // 2. Поверхность ищем ПОД ПОДОШВОЙ вещи (центр коробки и четыре края), а не под точкой привязки:
            // пивот у моделей TLD часто сбоку, поэтому вещь вставала «на соседнюю» поверхность и висела.
            // Из найденного берём самое высокое — вещь ляжет на то, что реально под ней (жалоба STRELOK 05:40).
            if (!SurfaceUnder(b, out float surface, out var n, out string support, out Collider supportCol))
            {
                // Опора не нашли (обрыв, шахта, глубокий овраг). Это третий круг — ставим в точку как задана:
                // лучше поставить, чем оставить вещь на её прежнем месте (решение STRELOK 30.11).
                if (phase < 2) { why = "пола под точкой нет"; return false; }
                surface = to.y;
                n = Vector3.up;
                support = "опоры нет";
                supportCol = null;
            }
            // 3б. Почтовый ящик не становится опорой даже для соседней точки: крупная вещь зацепилась бы
            // лучом от верха габарита за крышку ящика и села бы на виду (STRELOK 23.12 03:04).
            if (IsMailbox(supportCol, out string mailboxName))
            {
                why = $"опора — почтовый ящик ({mailboxName})";
                Put(gi, from, fromRot);
                return false;
            }
            // Ремонт 23.12: опора не должна быть крышей/верхотуров над полом. Ловит и случай, когда вещь
            // сама «взобралась» на крышу лучом от верха габарита (замер 21.12: сковорода → `Aurora_Control`).
            if (surface - to.y > MaxSurfaceRise)
            {
                why = $"опора выше точки на {surface - to.y:0.0} м — не дотянуться ({support})";
                Put(gi, from, fromRot);
                return false;
            }
            if (supportCol != null)
            {
                float drop = SupportDrop(new Vector3(b.center.x, surface, b.center.z), supportCol, surface, out string below);
                if (drop > MaxSupportDrop && !UnderCeiling(new Vector3(b.center.x, surface, b.center.z), surface))
                {
                    why = $"высоко над полом {drop:0.0} м — не дотянуться ({support} → {below})";
                    Put(gi, from, fromRot);
                    return false;
                }
            }

            // 3. Наклон по нормали опоры, если склон не круче MaxTilt.
            float tilt = Vector3.Angle(Vector3.up, n);
            if (tilt > 1f && tilt <= MaxTilt)
            {
                gi.transform.rotation = Quaternion.FromToRotation(Vector3.up, n) * q;
                if (!WorldBounds(gi, out b))
                {
                    Put(gi, from, fromRot);
                    why = "у вещи нет габаритов";
                    return false;
                }
            }

            // 4. Низ — на поверхность: смещение низа от точки привязки зависит от поворота, меряем после него.
            // X/Z НЕ трогаем: вещь остаётся ровно на своём месте. Сдвиг на центр коробки ломал правило
            // «одна точка — одна вещь»: вещь уезжала на соседнюю точку (нашёл STRELOK 14.12 06:16).
            //
            // Низ берём по КОЛЛАЙДЕРУ, как это делает сама игра (урок 14: «игра ставит вещь на землю низом
            // коллайдера»), а меш — когда коллайдера нет или он явно выше главного меша (>5 см, ремонт 23.12:
            // столярные инструменты и книга оружейника уходили под землю). Причина прежней привязки к коллайдеру:
            // у факела в габарит мешей попадал огонь; эффекты отфильтрованы в MainMeshBounds.
            if (!BottomY(gi, out float bottomY, out float meshY, out bool hasMesh, out string src))
            {
                Put(gi, from, fromRot);
                why = "у вещи нет ни коллайдера, ни модели";
                return false;
            }
            float bottom = bottomY - gi.transform.position.y;
            gi.transform.position = new Vector3(to.x, surface + SnapGap - bottom, to.z);

            // 4б. Доводка: после сдвига под вещь попадает уже другая точка поверхности, поэтому подтягиваем
            // по её же зазору — два прохода доводят низ ровно на поверхность (STRELOK 06:04: «висят»).
            for (int k = 0; k < 2; k++)
            {
                float g = GapToSurface(gi);
                if (Mathf.Abs(g) < 0.003f) break;
                gi.transform.position += Vector3.up * -g;
            }

            // 5. Сторож: не влезла ли вещь во что-то (машина, ящик, стена). Только первый круг: дальше место
            // уже выбрано, и оставить вещь на прежнем месте хуже, чем поставить в тесноте.
            if (phase == 0 && !Clear(gi, out int blocked))
            {
                why = $"вещь влезает в геометрию ({blocked} коллайдеров)";
                Put(gi, from, fromRot);
                return false;
            }
            gap = GapToSurface(gi);
            // Жёсткий сторож: вещь не может уехать по высоте далеко от точки. 14.12 вещи улетели в небо —
            // у части коллайдер с мусорными габаритами в мировом нуле, и «самый низкий» поднимал вещь на сотни
            // метров. Теперь такой случай отбивается здесь, а не виден в игре.
            if (Mathf.Abs(gi.transform.position.y - to.y) > 3f)
            {
                why = $"вещь уехала по высоте на {gi.transform.position.y - to.y:0} м";
                Put(gi, from, fromRot);
                return false;
            }
            // Самопроверка: измеренный зазор обязан совпасть с тем, что мы поставили. Не совпал — значит под
            // вещью не та поверхность, на которую мы её положили (14.12: акселерант сел под полку на −42 см).
            if (phase < 2 && Mathf.Abs(gap - SnapGap) > GapTolerance)
            {
                why = $"низ не на месте ({gap * 100f:0.0} см)";
                Put(gi, from, fromRot);
                return false;
            }
            why = support;
            // Диагностика «факел висит» (STRELOK 06:16): если по мешу низ ниже коллайдера, пишем цифру —
            // значит в габарит мешей попадает то, что не является самой вещью (огонь, шлейф).
            // Сравниваем только когда меши есть: иначе получались «меш ниже коллайдера на 13524 см».
            if (hasMesh && meshY < bottomY - 0.01f)
                why += $", меш ниже коллайдера на {(bottomY - meshY) * 100f:0} см (низ: {src})";
            else
                why += $", низ: {src}";
            return true;
        }
        catch (Exception ex)
        {
            why = "постановка упала: " + ex.Message;
            Put(gi, from, fromRot);
            return false;
        }
    }

    /// <summary>Поверхность под подошвой вещи. Главный луч — под центром коробки: именно по нему вещь читается
    /// «лежит на этом». Четыре края нужны только когда под центром пусто (вещь свисает над ямой) — тогда берём
    /// самое высокое из краёв. Луч идёт сверху от верха коробки, поэтому в саму вещь не упирается; чужие вещи
    /// и триггеры опорой не считаются.
    ///
    /// Почему не «самое высокое из всех пяти» (первая версия 14.12): у машины верхнее попадание — стекло или
    /// крыша, вещь вставала на них и висела в 12–19 см над землёй под собой; а внутри салона наоборот уходила
    /// на 48 см ниже видимой поверхности. Опора должна быть одна — та, что под вещью.</summary>
    static bool SurfaceUnder(Bounds b, out float surface, out Vector3 normal, out string support, out Collider supportCol)
    {
        surface = b.min.y;
        normal = Vector3.up;
        support = "—";
        supportCol = null;
        if (CastDown(new Vector3(b.center.x, b.max.y + 0.5f, b.center.z), out var mid))
        {
            surface = mid.point.y;
            normal = mid.normal;
            support = mid.collider.name + " (слой " + mid.collider.gameObject.layer + ")";
            supportCol = mid.collider;
            return true;
        }
        bool found = false;
        float dx = b.extents.x * 0.9f, dz = b.extents.z * 0.9f;
        var points = new[]
        {
            new Vector2(dx, dz), new Vector2(-dx, dz), new Vector2(dx, -dz), new Vector2(-dx, -dz),
        };
        foreach (var o in points)
        {
            var from = new Vector3(b.center.x + o.x, b.max.y + 0.5f, b.center.z + o.y);
            if (!CastDown(from, out var hit)) continue;
            if (found && hit.point.y <= surface) continue;
            surface = hit.point.y;
            normal = hit.normal;
            support = hit.collider.name + " (слой " + hit.collider.gameObject.layer + ")";
            supportCol = hit.collider;
            found = true;
        }
        return found;
    }

    /// <summary>Ремонт 23.12: насколько опора выше следующей поверхности под ней (пола/стола/полки).
    /// Крыша вышки/будки или сугроб на ней дают 2+ м и отбиваются; стол, стойка, верстак, полка — до 1,5–1,8 м.
    /// Луч вниз идёт из-под опоры, свои коллайдеры опоры, вещи и нетриггеры пропускаются; нижняя поверхность
    /// берётся только «лицом вверх» (normal.y ≥ 0.5), чтобы потолок/оборот крыши не сошёл за пол. Нет ничего
    /// в пределах 8 м (земля, скала) — 0, не высоко.</summary>
    internal static float SupportDrop(Vector3 at, Collider support, float surfaceY, out string below)
    {
        below = "";
        if (support == null) return 0f;
        float best = float.MaxValue;
        try
        {
            var origin = new Vector3(at.x, surfaceY - 0.03f, at.z);
            foreach (var h in UnityEngine.Physics.RaycastAll(origin, Vector3.down, 8f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || h.distance < 0.01f) continue;
                if (h.normal.y < 0.5f) continue;
                if (h.collider == support || h.collider.transform.IsChildOf(support.transform)) continue;
                if (h.collider.GetComponentInParent<GearItem>() != null) continue;
                // Снег/подстилка/обшивка вплотную под опорой — это слои той же крыши/стола, а не пол.
                // Без этого сугроб на крыше считался бы «полкой в 10 см над крышей».
                if (h.distance < SupportLayerSkip) continue;
                if (h.distance >= best) continue;
                best = h.distance;
                below = h.collider.name;
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: высота опоры не прочитана: " + ex.Message); return 0f; }
        return best == float.MaxValue ? 0f : best + 0.03f;
    }

    /// <summary>Ближайшая поверхность вниз от точки; вещи и триггеры не считаются.</summary>
    static bool CastDown(Vector3 from, out RaycastHit hit)
    {
        hit = default;
        bool any = false;
        float best = float.MaxValue;
        var hits = UnityEngine.Physics.RaycastAll(from, Vector3.down, 6f, GroundMask, QueryTriggerInteraction.Ignore);
        foreach (var h in hits)
        {
            if (h.collider == null || h.distance >= best) continue;
            if (h.collider.GetComponentInParent<GearItem>() != null) continue;
            best = h.distance;
            hit = h;
            any = true;
        }
        return any;
    }

    /// <summary>Развод двойников: две вещи ближе <see cref="Spacing"/>. Ту, которую двигало правило, отводим в
    /// сторону по случайному направлению и снова ставим на поверхность теми же правилами; не вышло — возвращаем
    /// как было. Вещи, которых правило не касалось (палки, дрова), не трогаем: они так и лежали.
    /// Возвращает число пар, которые удалось развести.</summary>
    static int ReSpaceDoubles(string scene, System.Random rng)
    {
        int fixedPairs = 0;
        var items = GroundItems(scene);
        for (int i = 0; i < items.Count; i++)
        {
            var a = items[i];
            if (a == null) continue;
            for (int j = i + 1; j < items.Count; j++)
            {
                var b = items[j];
                if (b == null) continue;
                if ((a.transform.position - b.transform.position).sqrMagnitude >= Spacing * Spacing) continue;
                GearItem mover = s_Moved.Contains(a.GetInstanceID()) ? a
                               : s_Moved.Contains(b.GetInstanceID()) ? b : null;
                if (mover == null) continue;
                var other = mover == a ? b : a;
                var from = mover.transform.position;
                var fromRot = mover.transform.rotation;
                bool ok = false;
                for (int k = 0; k < 8 && !ok; k++)
                {
                    float ang = (float)(rng.NextDouble() * 360.0);
                    var to = from + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (Spacing + 0.25f);
                    if (TryPlace(mover, from, fromRot, to, rng, 1, out _, out _))
                    {
                        if ((mover.transform.position - other.transform.position).sqrMagnitude >= Spacing * Spacing) ok = true;
                        else Put(mover, from, fromRot);
                    }
                }
                if (ok) fixedPairs++;
            }
        }
        return fixedPairs;
    }


    static void Put(GearItem gi, Vector3 pos, Quaternion rot)
    {
        try
        {
            gi.transform.position = pos;
            gi.transform.rotation = rot;
        }
        catch { }
    }

    /// <summary>Зазор постановки. Был 2 см — STRELOK увидел, что вещи «висят в паре сантиметров над поверхностью»
    /// (14.12 06:04), поэтому низ ставим ровно на поверхность: 0.</summary>
    const float SnapGap = 0f;

    /// <summary>Маска для лучей и сторожа: всё, кроме слоя 2 (`Ignore Raycast`). На этом слое у игры лежат
    /// служебные невидимые коллайдеры (`PlacementCollider`), и вещь, поставленная на них, висит над мебелью —
    /// так висел термос в рыболовной будке (STRELOK 14.12). Штатная маска игры (`0x181C1B41`) слой 2 тоже
    /// не содержит.</summary>
    static readonly int GroundMask = ~(1 << 2);

    /// <summary>Круче этого уклон не наклоняем: на стене и в глыбе вещь лучше поставить ровно, чем плашмя.</summary>
    const float MaxTilt = 35f;

    /// <summary>Ремонт 23.12: опора выше следующей поверхности под ней больше чем на это — не полка и не стол,
    /// а крыша/сугроб/верхотура, куда игрок не дотянется. Замер 21.12: сковорода на `Aurora_Control` вышки
    /// (Лесная вышка, `LakeRegion`) — под ней пол на 2+ м ниже; обычные стойки/столы/верстаки — 0,7–1,2 м.</summary>
    const float MaxSupportDrop = 1.8f;

    /// <summary>Ближайшие к опоре верхние слои тоньше этого (снег на крыше, скатерть/обшивка на столе)
    /// считаются частью опоры, а не полом под ней.</summary>
    const float SupportLayerSkip = 0.25f;

    /// <summary>Ремонт 23.12: опора не может оказаться заметно ВЫШЕ точки-места — это значит, что луч от верха
    /// габарита вещи зацепил крышу/полку над местом и вещь «взобралась» наверх. 0,5 м — запас на поворот
    /// и пивот исходной вещи; выше — отказ.</summary>
    const float MaxSurfaceRise = 0.5f;

    /// <summary>Меньше этого места над точкой — не место для вещи: в щель под лобовым стеклом влезает батончик,
    /// а аккумулятор выглядит дико (слово STRELOK 14.12).</summary>
    const float MinHeadroom = 0.30f;

    /// <summary>Под стеклом машины порог выше: стекло нависает косо, и 30 см там обманчивы.</summary>
    const float GlassHeadroom = 0.60f;

    /// <summary>Насколько измеренный зазор может разойтись с поставленным, прежде чем место считается
    /// ошибочным. 6 см — это уже не зазор постановки, а другая поверхность.</summary>
    const float GapTolerance = 0.06f;

    /// <summary>Сколько свободного места над точкой: луч вверх, вещи и триггеры не считаются.
    /// `true` — нашли, что нависает, высота в `height`; `false` — над точкой пусто до 3 м.</summary>
    static bool Headroom(Vector3 p, out float height, out string above)
    {
        height = 3f;
        above = "";
        try
        {
            var hits = UnityEngine.Physics.RaycastAll(p + Vector3.up * 0.02f, Vector3.up, 3f, GroundMask,
                                                      QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var h in hits)
            {
                if (h.collider == null || h.distance >= best) continue;
                if (h.collider.GetComponentInParent<GearItem>() != null) continue;
                best = h.distance;
                above = h.collider.name;
            }
            if (best == float.MaxValue) return false;
            height = best;
            return true;
        }
        catch { return false; }
    }

    /// <summary>Насколько глубоко коробка вещи может зайти в чужой коллайдер, прежде чем место считается занятым.</summary>
    const float ClearMargin = 0.05f;

    /// <summary>Три точки под лобовым стеклом в каждой машине (середина и два края) — не наши места.
    /// Имена из дампа сцены: `…/ENCAMPMENT_CarSedan*/GearSpawners/SpawnPrefab_Dash` (панель),
    /// `…/SpawnPrefab_FrontStick`, `…/SpawnPrefab_FrontWellLiquids`.
    ///
    /// Первую версию я сузил до одной `Dash` — по ванильному содержимому решил, что две другие «нормальные»
    /// (чипсы, ИРП, вода). STRELOK проверил в игре 14.12: подобрал баллончик, канистру и жидкость для розжига —
    /// все три лежали под лобовым стеклом, на `FrontStick` и `FrontWellLiquids`. Значит содержимое точки ничего
    /// не говорит о её размере: смотрим на имя, и все три исключены.
    /// Возвращает имя найденной точки или пустую строку.</summary>
    // Ремонт 23.12: добавлены `SpawnPrefab_FrontWellFlares` и `SprayCan_random` — по логу 02:28–02:29 они
    // в одном переднем колодце с `FrontWellLiquids` (например, town1: (789.3,25.4,692.6) и (789.3,25.4,692.4)
    // против (789.3,25.4,692.7)): большая канистра торчит через лобовое стекло/капот. Раньше их случайно
    // отбивал только `SupportDrop` в части машин; после `UnderCeiling` они вернулись бы в пул.
    static readonly string[] s_CarFrontSpots = { "SpawnPrefab_Dash", "SpawnPrefab_FrontStick", "SpawnPrefab_FrontWellLiquids", "SpawnPrefab_FrontWellFlares", "SprayCan_random" };

    static string CarFrontSpot(Transform t)
    {
        if (t == null) return "";
        var name = t.name ?? "";
        foreach (var m in s_CarFrontSpots)
            if (name.Contains(m)) return m;
        return "";
    }

    /// <summary>Точки в машине, где сидящий персонаж не достаёт мелкий предмет из-за ограниченного поворота
    /// головы. `SpawnPrefab_TruckLoot` — между сиденьями/под днищем пикапа: `ENCAMPMENT_CarTruck`,
    /// `CarTruck_Damaged`, `CarTruck Variant_A`; а также `ENCAMPMENT_RailwayTruckCannery` и `RailwayTruck`
    /// (в CanneryRegion 03:13:31 на такой точке `(2.3,122.6,145.6)` оказался `GEAR_SewingKit` — на земле под
    /// днищем). Поэтому ищем предка с `Truck` (CarTruck, RailwayTruckCannery, RailwayTruck), а не только
    /// `CarTruck`. Исключаем только у машин без заднего сиденья: если под корнем есть `SpawnPrefab_RearSeat`,
    /// с него вещь взять можно — такую точку не трогаем.</summary>
    static readonly string[] s_CarCabinSpots = { "SpawnPrefab_TruckLoot" };

    static string CarCabinSpot(Transform t)
    {
        if (t == null) return "";
        var name = t.name ?? "";
        string spot = "";
        foreach (var m in s_CarCabinSpots)
            if (name.Contains(m)) { spot = m; break; }
        if (spot.Length == 0) return "";

        Transform truck = null;
        for (var x = t.parent; x != null; x = x.parent)
        {
            var n = x.name ?? "";
            if (n.Contains("Truck")) { truck = x; break; }
        }
        if (truck == null || HasRearSeat(truck)) return "";
        return spot + ", Truck без заднего сиденья";
    }

    static bool HasRearSeat(Transform t)
    {
        if (t == null) return false;
        var name = t.name ?? "";
        if (name.Contains("SpawnPrefab_RearSeat")) return true;
        int n = t.childCount;
        for (int i = 0; i < n; i++)
            if (HasRearSeat(t.GetChild(i))) return true;
        return false;
    }

    /// <summary>Почтовый ящик: `INTERACTIVE_MailBoxA`, `INTERACTIVE_MailBoxA (N)` или `SpawnPrefab_mailbox`
    /// в пути коллайдера/его предков. Имена из лога 23.12 03:03:01 (`опора INTERACTIVE_MailBoxA (3)`, …) и
    /// дампа CoastalRegion (`Art/Object_Group/INTERACTIVE_MailBoxA (N)/SpawnPrefab_mailbox`).</summary>
    static bool IsMailbox(Collider support, out string name)
    {
        name = "";
        if (support == null) return false;
        try
        {
            for (var t = support.transform; t != null; t = t.parent)
            {
                var n = t.name ?? "";
                if (n.IndexOf("mailbox", StringComparison.OrdinalIgnoreCase) >= 0) { name = n; return true; }
            }
        }
        catch { }
        return false;
    }

    /// <summary>Метки в пути родителя, по которым место принадлежит своей таре, а не земле: у чемоданчика
    /// сигнального пистолета слоты под ракеты и сам пистолет, трос туда не лезет (слово STRELOK 14.12).
    /// Метка взята из пути сцены (`…/PlaneFlareGun/…` в дампе Волчьей горы), а не придумана.</summary>
    static readonly string[] s_OwnTara = { "FlareGun" };

    /// <summary>Место лежит внутри своей тары — участвовать не должно. Причина уходит в лог.</summary>
    static bool PlaceForbidden(Transform t, out string where)
    {
        where = "";
        try
        {
            for (int guard = 0; t != null && guard < 8; guard++, t = t.parent)
                foreach (var mark in s_OwnTara)
                    if (t.name.Contains(mark)) { where = t.name; return true; }
        }
        catch { }
        return false;
    }

    /// <summary>Общая коробка вещи по её МЕШ-рендерерам — то, чем игра меряет низ (`Renderer.bounds`).
    /// Частицы и шлейфы не считаются: у факела они тянут границы вниз, и вещь вставала в воздухе
    /// (нашёл STRELOK 14.12 06:16: «факел висит»).
    ///
    /// Запрашиваем по типам отдельно: `is MeshRenderer` на объектах из Interop не работает —
    /// `GetComponentsInChildren&lt;Renderer&gt;()` отдаёт обёртки типа `Renderer`, и проверка всегда ложна
    /// (14.12: из-за этого «у вещи нет габаритов» у всех вещей и ни одна не переставилась).</summary>
    static bool WorldBounds(GearItem gi, out Bounds bounds)
    {
        var box = default(Bounds);
        bool any = false;
        void Add(Renderer r)
        {
            if (r == null || !r.enabled) return;
            if (!any) { box = r.bounds; any = true; }
            else box.Encapsulate(r.bounds);
        }
        try
        {
            foreach (var r in gi.GetComponentsInChildren<MeshRenderer>()) Add(r);
            foreach (var r in gi.GetComponentsInChildren<SkinnedMeshRenderer>()) Add(r);
        }
        catch { bounds = default; return false; }
        bounds = box;
        return any;
    }

    /// <summary>Низ вещи, по которому её ставят на поверхность: самый низкий включённый коллайдер (так ставит
    /// сама игра — урок 14), а если коллайдеров нет — низ мешей. `meshY` возвращается для диагностики:
    /// у факела меш уходит ниже коллайдера, потому что в габарит попадает огонь.</summary>
    static bool BottomY(GearItem gi, out float bottomY, out float meshY, out bool hasMesh, out string src)
    {
        bottomY = 0f;
        meshY = 0f;
        src = "";
        hasMesh = MainMeshBounds(gi, out var mb, out string meshName);
        if (hasMesh) meshY = mb.min.y;

        bool hasCol = false;
        float colMin = 0f;
        try
        {
            var pos = gi.transform.position;
            foreach (var c in gi.GetComponentsInChildren<Collider>())
            {
                if (c == null || !c.enabled || c.isTrigger) continue;
                var cb = c.bounds;
                if (cb.size.sqrMagnitude < 1e-6f) continue;                 // пустая коробка — не габарит
                if ((cb.center - pos).sqrMagnitude > 9f) continue;          // коробка «не про эту вещь» (мусор в нуле)
                if (!hasCol || cb.min.y < colMin) { colMin = cb.min.y; hasCol = true; }
            }
        }
        catch { hasCol = false; }
        // Ремонт 23.12: коллайдер бывает кривой (у `GEAR_WoodworkingTools` его низ на 81 см выше меша,
        // у `GEAR_BookGunsmithing` — на 195 см). Ставили по коллайдеру — вещь уходила под землю и её не найти.
        // Если главный меш ниже коллайдера больше чем на 5 см, низ берём по мешу; у нормальных вещей разница
        // 1–4 см (лёгкий зазор) или коллайдер ниже — там всё по-старому. Меши-эффекты (`flame`, `glow`…) уже
        // отфильтрованы в MainMeshBounds, поэтому факел не всплывает.
        if (hasCol && hasMesh && meshY < colMin - MeshBelowTolerance)
        {
            bottomY = meshY;
            src = $"меш {meshName} (ниже коллайдера на {(colMin - meshY) * 100f:0} см)";
            return true;
        }
        if (hasCol) { bottomY = colMin; src = "коллайдер"; return true; }
        if (hasMesh) { bottomY = meshY; src = "меш " + meshName; return true; }
        return false;
    }

    /// <summary>Ремонт 23.12 02:25: потолок/крыша прямо над опорой. В кабине машины дно салона висит над
    /// водой/землёй на 2,3–2,8 м, и проверка `SupportDrop` принимала заднее сиденье/бардачок за крышу
    /// (лог 02:15: `место (790.4,25.4,691.5) пропущено — высоко над полом, 2.3 м (OBJ_CarSedanInteriorDetail_Prefab
    /// → Terrain_CoastalWater)` — это `SpawnPrefab_RearWell`). Если сверху есть перекрытие, место закрытое —
    /// высокий пол под ним не повод отбрасывать. У крыши вышки/будки/сугроба сверху пусто, их отсечение остаётся.</summary>
    internal static bool UnderCeiling(Vector3 at, float surfaceY)
    {
        try
        {
            var origin = new Vector3(at.x, surfaceY + 0.03f, at.z);
            foreach (var h in UnityEngine.Physics.RaycastAll(origin, Vector3.up, CeilingProbe, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || h.distance < 0.01f) continue;
                if (h.collider.GetComponentInParent<GearItem>() != null) continue;
                return true;
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR лут: потолок над опорой не прочитан: " + ex.Message); }
        return false;
    }

    /// <summary>Как далеко над опорой ищем перекрытие: потолок кабины машины/комнаты/полка над столом —
    /// в пределах 3 м; у открытой крыши сверху ничего нет.</summary>
    const float CeilingProbe = 3f;

    /// <summary>Ремонт 23.12: насколько главный меш должен быть ниже низа коллайдера, чтобы не верить коллайдеру
    /// и ставить вещь по видимому мешу. Мелкая разница 1–4 см — норма (обёртка/ремень), большая — кривой
    /// коллайдер; порог 5 см.</summary>
    const float MeshBelowTolerance = 0.05f;

    /// <summary>Меши-эффекты, которые не являются самой вещью: у факела рядом с палкой лежит светящийся
    /// `RadialGradient` (нашлось по логу 14.12 06:46: `низ: меш RadialGradient`), и он крупнее палки, поэтому
    /// и выбирался «главным» — палка висела в воздухе. Имена взяты из лога, а не придуманы.</summary>
    static readonly string[] s_EffectMesh = { "radialgradient", "gradient", "glow", "halo", "billboard", "flame", "fireglow" };

    static bool EffectMesh(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        var s = name.ToLowerInvariant();
        foreach (var m in s_EffectMesh) if (s.Contains(m)) return true;
        return false;
    }

    /// <summary>Коробка САМОГО КРУПНОГО меша вещи — то, что игрок видит как саму вещь. Объединение всех мешей
    /// не годится: у факела в него попадает огонь (отдельный меш), низ уезжает вниз, и палка висит в воздухе
    /// (STRELOK 14.12: «работаем конкретно по факелу, он висит»). Меши-эффекты пропускаем по имени.</summary>
    static bool MainMeshBounds(GearItem gi, out Bounds best, out string name)
    {
        var box = default(Bounds);
        string boxName = "";
        bool any = false;
        float volume = -1f;
        void Take(Renderer r)
        {
            if (r == null || !r.enabled) return;
            if (EffectMesh(r.gameObject.name)) return;
            var b = r.bounds;
            float v = b.size.x * b.size.y * b.size.z;
            if (v <= volume) return;
            volume = v;
            box = b;
            boxName = r.gameObject.name;
            any = true;
        }
        try
        {
            foreach (var r in gi.GetComponentsInChildren<MeshRenderer>()) Take(r);
            foreach (var r in gi.GetComponentsInChildren<SkinnedMeshRenderer>()) Take(r);
        }
        catch { best = default; name = ""; return false; }
        best = box;
        name = boxName;
        return any;
    }

    /// <summary>Низ вещи против поверхности под ней (луч сверху, под центром подошвы): минус — утоплена,
    /// плюс — висит. Для лога, по нему видно висящее строкой, а не глазами.</summary>
    static float GapToSurface(GearItem gi)
    {
        if (!WorldBounds(gi, out var b)) return 0f;
        if (!BottomY(gi, out float bottomY, out _, out _, out _)) return 0f;
        try
        {
            var from = new Vector3(b.center.x, b.max.y + 0.5f, b.center.z);
            return CastDown(from, out var hit) ? bottomY - hit.point.y : 0f;
        }
        catch { return 0f; }
    }

    /// <summary>Не влезла ли вещь во что-то: коробка по её габаритам, ужатая на <see cref="ClearMargin"/>,
    /// против чужих коллайдеров. Ужатие нужно, чтобы пол, на котором вещь стоит (2 см ниже её низа), не считался
    /// помехой. Свои коллайдеры и другие вещи не в счёт — их место на земле. Крыша над вещью помехой НЕ является:
    /// будки, салоны и полки под полкой остаются законными местами (поправка STRELOK 14.12).</summary>
    static bool Clear(GearItem gi, out int hits)
    {
        hits = 0;
        if (!WorldBounds(gi, out var b)) return true;
        try
        {
            var half = b.extents - Vector3.one * ClearMargin;
            if (half.x <= 0f || half.y <= 0f || half.z <= 0f) return true;
            var found = UnityEngine.Physics.OverlapBox(b.center, half, Quaternion.identity, GroundMask,
                                                       QueryTriggerInteraction.Ignore);
            foreach (var c in found)
            {
                if (c == null) continue;
                if (c.GetComponentInParent<GearItem>() != null) continue;
                hits++;
            }
            return hits == 0;
        }
        catch { return true; }
    }

    /// <summary>Насколько вещь должна уехать от своей точки, чтобы это считалось перестановкой, м.</summary>
    const float AwayFrom = 1.0f;

    /// <summary>Координаты строкой для лога: «(12.3, 4.5, 67.8)».</summary>
    static string P(Vector3 p) => $"({p.x:0.0}, {p.y:0.0}, {p.z:0.0})";

    /// <summary>Контейнер с координатами для лога; `null` — имя пришло не из контейнера.</summary>
    static string At(Container c)
    {
        if (c == null) return "не из контейнера";
        try { return $"{c.name} {P(c.transform.position)}"; }
        catch { return c.name; }
    }

    /// <summary>До восьми имён строкой: остальное — «…ещё N» (дамп не должен разрастись до мегабайта).</summary>
    static string Names(List<string> items)
    {
        if (items == null || items.Count == 0) return "—";
        const int max = 8;
        var s = string.Join(", ", items.GetRange(0, Math.Min(max, items.Count)));
        return items.Count > max ? $"{s} …ещё {items.Count - max}" : s;
    }

    /// <summary>Ближе этого места считаются одним: вещь часто лежит ровно на своём раскладчике.
    /// Меньше метра — потому что два раскладчика рядом (снедь и растопка в 1 м) это два разных места.</summary>
    const float Spacing = 0.7f;

    /// <summary>Все вещи локации, включая лежащие в контейнерах и в инвентаре — для дампа.</summary>
    static List<GearItem> GearItemsOf(string scene)
    {
        var list = new List<GearItem>();
        foreach (var g in UnityEngine.Object.FindObjectsOfType<GearItem>())
            if (g != null && g.gameObject != null && InLocation(g.gameObject.scene.name, scene)) list.Add(g);
        return list;
    }

    /// <summary>Сколько вещей лежит в радиусе <see cref="Spacing"/> от точки.</summary>
    static int Near(Vector3 p, string scene)
    {
        int n = 0;
        foreach (var g in GearItemsOf(scene))
            if ((g.transform.position - p).sqrMagnitude < Spacing * Spacing) n++;
        return n;
    }

    /// <summary>Вещи, которые правило в этом прогоне переставило — для пометки в дампе.</summary>
    static readonly HashSet<int> s_Moved = new();

    /// <summary>Содержимое устройства двигать нельзя, а само устройство можно: игра спавнит котелки, сковороды,
    /// слоты готовки и сушилки **только пустыми**, содержимое туда кладёт игрок (поправка STRELOK 2026-11-30).
    /// Поэтому пустое устройство участвует наравне с вещами, а занятое стоит на месте.
    /// `GetComponentInParent` находит компонент и на самом объекте — из-за этого котелки раньше стояли как
    /// «содержимое» (нашёл STRELOK 2026-11-30).</summary>
    static bool InsideDevice(GearItem g)
    {
        try
        {
            bool device = g.GetComponent<CookingPotItem>() != null || g.GetComponent<CookingSlot>() != null
                          || g.GetComponent<CuringStorage>() != null;
            if (device) return HasContents(g);
            return g.GetComponentInParent<CookingPotItem>() != null
                   || g.GetComponentInParent<CookingSlot>() != null
                   || g.GetComponentInParent<CuringStorage>() != null;
        }
        catch { return false; }
    }

    /// <summary>Есть ли внутри устройства вещь (тогда его не двигаем: разорвётся готовка или сушка).</summary>
    static bool HasContents(GearItem g)
    {
        foreach (var t in g.GetComponentsInChildren<Transform>(true))
        {
            if (t == null || t.gameObject == g.gameObject) continue;
            if (t.GetComponent<GearItem>() != null) return true;
        }
        return false;
    }

    /// <summary>Почему вещь участвует или нет — строка для дампа (молот, 30.11: причина была неизвестна).</summary>
    static string Why(GearItem g)
    {
        try
        {
            string baseWhy;
            if (g.m_InPlayerInventory) baseWhy = "в инвентаре игрока";
            else if (g.m_BeenInPlayerInventory || g.m_HasBeenOwnedByPlayer) baseWhy = "вещь игрока: вне тасовки";
            else if (g.m_InsideContainer) baseWhy = "в контейнере";
            else if (g.m_IsInSatchel) baseWhy = "в сумке";
            else if (GearWorld.OnPlayer(g)) baseWhy = "у игрока";
            else if (InsideDevice(g)) baseWhy = "внутри котелка, слота готовки или сушилки";
            else if (BeachLoot.IsBeach(g)) baseWhy = "прибой";
            else
            {
                var reason = SkipReason(g.name);
                baseWhy = reason.Length == 0 ? "на земле, участвует" : "не участвует: " + reason;
            }
            return baseWhy + (s_Moved.Contains(g.GetInstanceID()) ? " (переставлена)" : "");
        }
        catch (Exception ex) { return "ошибка проверки: " + ex.Message; }
    }

    /// <summary>Пары вещей ближе <see cref="Spacing"/> — то, что в игре видно как «две вещи на одной точке».</summary>
    static int Doubles(string scene)
    {
        int n = 0;
        var items = GroundItems(scene);
        for (int i = 0; i < items.Count; i++)
            for (int j = i + 1; j < items.Count; j++)
                if ((items[i].transform.position - items[j].transform.position).sqrMagnitude < Spacing * Spacing) n++;
        return n;
    }

    /// <summary>Разложить имена по слотам так, чтобы ни одно не осталось в своём контейнере:
    /// тасовка и починка обменами, до 12 раундов. `ownLeft` — сколько осталось (в норме 0),
    /// `originAt` — откуда пришло имя на каждой позиции (для строки лога).</summary>
    static List<string> AssignNoOwn(List<Container> owner, List<(string name, Container origin)> pool, System.Random rng,
                                    out int tries, out int ownLeft, out List<Container> originAt)
    {
        var flat = new List<string>(pool.Count);
        var orig = new List<Container>(pool.Count);
        var work = new List<(string name, Container origin)>(pool.Count);
        tries = 0;
        ownLeft = 0;
        for (; tries < 12; tries++)
        {
            work.Clear();
            work.AddRange(pool);
            Shuffle(work, rng);
            flat.Clear();
            orig.Clear();
            foreach (var w in work) { flat.Add(w.name); orig.Add(w.origin); }
            ownLeft = Repair(owner, flat, orig, rng);
            if (ownLeft == 0) { tries++; originAt = orig; return flat; }
        }
        originAt = orig;
        return flat;
    }

    /// <summary>Починка обменами: имя уходит в чужой слот, чужое — в его слот. Возвращает число «своих» мест.
    /// Обобщена, потому что тем же обменом двигаются и скриптовые префабы (ссылки, а не имена).</summary>
    static int Repair<T>(List<Container> owner, List<T> flat, List<Container> orig, System.Random rng)
    {
        int n = Math.Min(owner.Count, orig.Count);
        int bad = CountOwn(owner, orig);
        for (int guard = 0; guard < 4000 && bad > 0; guard++)
        {
            int i = -1;
            for (int k = 0; k < n; k++)
            {
                int p = (k + guard) % n;
                if (orig[p] == owner[p]) { i = p; break; }
            }
            if (i < 0) break;
            bool ok = false;
            for (int t = 0; t < 300 && !ok; t++)
            {
                int j = rng.Next(n);
                if (j == i || owner[j] == owner[i]) continue;
                if (orig[j] == owner[i] || orig[i] == owner[j]) continue;
                (flat[i], flat[j]) = (flat[j], flat[i]);
                (orig[i], orig[j]) = (orig[j], orig[i]);
                ok = true;
            }
            bad = CountOwn(owner, orig);
            if (!ok) break;
        }
        return bad;
    }

    static int CountOwn(List<Container> owner, List<Container> orig)
    {
        int n = Math.Min(owner.Count, orig.Count), bad = 0;
        for (int i = 0; i < n; i++) if (orig[i] == owner[i]) bad++;
        return bad;
    }

    static string SceneBreakdown(string scene)
    {
        var all = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in UnityEngine.Object.FindObjectsOfType<Container>())
            if (c != null && c.gameObject != null && InLocation(c.gameObject.scene.name, scene))
                all["к:" + c.gameObject.scene.name] = all.TryGetValue("к:" + c.gameObject.scene.name, out var k) ? k + 1 : 1;
        foreach (var s in UnityEngine.Object.FindObjectsOfType<PrefabSpawn>())
            if (s != null && s.gameObject != null && InLocation(s.gameObject.scene.name, scene))
                all["м:" + s.gameObject.scene.name] = all.TryGetValue("м:" + s.gameObject.scene.name, out var k) ? k + 1 : 1;
        return string.Join(", ", all);
    }
}
