using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using UnityEngine;

namespace Purgatory;

/// <summary>Правило «ЧИСТИЛИЩА» (решения STRELOK 2026-11-13 и 2026-11-14): готовая еда, ингредиенты,
/// сырая рыба, часть лекарств, спички, шкуры и кишки в мире не спавнятся.
/// Список — в `docs\food.md`, собран разведкой по всем таблицам лута и каталогам игры, а не по памяти.
/// Запрет ставится там, где игра выбирает вещь: таблицы лута (вещь не выпадает, её вес достаётся остальным)
/// и создание в контейнере. Раскладчики сцены держат вещи готовыми объектами — там еда гасится сразу, как её
/// включает раскладчик (приём как у спальников). Сырая рыба — исключение только для прибоя (россыпь и его
/// контейнеры) и рыбалки: их таблицы общие с миром, поэтому в таблицах рыбу не трогаем, а запираем в контейнерах.
/// Растения-дикоросы остаются. Торговец, крафт, консоль и инвентарь игрока не трогаются.</summary>
static class NoSpawn
{
    static bool InMode => Mode.IsCurrent;

    /// <summary>Что не спавнится. Решения STRELOK 2026-11-13 и 2026-11-14; добито аудитом 2026-11-14
    /// (мясо всех зверей, готовые блюда, прочие консервы, соленья и лекарства).</summary>
    static readonly HashSet<string> s_Banned = new(StringComparer.Ordinal)
    {
        // Снеки, батончики, ИРП, еда из самолёта, корм для собак.
        "GEAR_CandyBar", "GEAR_GranolaBar", "GEAR_EnergyBar", "GEAR_BeefJerky", "GEAR_Crackers",
        "GEAR_KetchupChips", "GEAR_PeanutButter", "GEAR_MRE", "GEAR_DogFood",
        "GEAR_AirlineFoodChick", "GEAR_AirlineFoodVeg",
        // Консервы, соленья, сушёное, вяленое.
        "GEAR_CannedBeans", "GEAR_CannedBeansB", "GEAR_CannedPeasAndCarrots", "GEAR_CannedSardines",
        "GEAR_PinnacleCanPeaches", "GEAR_TomatoSoupCan", "GEAR_CannedCorn", "GEAR_CondensedMilk",
        "GEAR_CannedPineapple", "GEAR_CannedHam", "GEAR_Pickles", "GEAR_Pickled_Eggs", "GEAR_Pickled_Onions",
        "GEAR_DriedApples", "GEAR_DriedMangos", "GEAR_CuredMeat", "GEAR_CuredFish",
        // Напитки и питьё.
        "GEAR_Water500ml", "GEAR_Water1000ml", "GEAR_Soda", "GEAR_SodaGrape", "GEAR_SodaOrange",
        "GEAR_SodaEnergy", "GEAR_MapleSyrup", "GEAR_CoffeeTin", "GEAR_GreenTeaPackage", "GEAR_CoffeeCup",
        "GEAR_Broth",
        // Заваренные напитки (решение STRELOK 2026-11-14): чай в чашке и заварки из растений, кофе из жёлудей.
        "GEAR_GreenTeaCup", "GEAR_BirchbarkTea", "GEAR_BurdockTea", "GEAR_RoseHipTea", "GEAR_ReishiTea",
        "GEAR_AcornCoffeeCup",
        // Мясо всех зверей (сырое и готовое) и готовые блюда из холодильников, морозилок и печей.
        "GEAR_RawMeatBear", "GEAR_RawMeatWolf", "GEAR_RawMeatMoose", "GEAR_RawMeatCougar", "GEAR_RawMeatPtarmigan",
        "GEAR_RawMeatDeer", "GEAR_RawMeatRabbit",
        "GEAR_CookedMeatBear", "GEAR_CookedMeatWolf", "GEAR_CookedMeatMoose", "GEAR_CookedMeatCougar",
        "GEAR_CookedMeatPtarmigan", "GEAR_CookedMeatDeer", "GEAR_CookedMeatRabbit",
        "GEAR_CookedCohoSalmon", "GEAR_CookedLakeWhiteFish", "GEAR_CookedRainbowTrout",
        "GEAR_CookedSmallMouthBass", "GEAR_CookedBurbot", "GEAR_CookedGoldeye", "GEAR_CookedRedIrishLord",
        "GEAR_CookedRockfish",
        "GEAR_CookedBannock", "GEAR_CookedBannockAcorn", "GEAR_CookedFishcakes", "GEAR_CookedPancake",
        "GEAR_CookedPancakeAcorn", "GEAR_CookedPancakePeach", "GEAR_CookedPieFishermans",
        "GEAR_CookedPieForagers", "GEAR_CookedPieMeat", "GEAR_CookedPiePeach", "GEAR_CookedPiePredator",
        "GEAR_CookedPiePtarmigan", "GEAR_CookedPieRabbit", "GEAR_CookedPieRoseHip", "GEAR_CookedPieVenison",
        "GEAR_CookedPorridge", "GEAR_CookedPorridgeFruit", "GEAR_CookedSoupPotato", "GEAR_CookedSoupPtarmigan",
        "GEAR_CookedSoupRabbit", "GEAR_CookedStewMeat", "GEAR_CookedStewPtarmigan", "GEAR_CookedStewRabbit",
        "GEAR_CookedStewTrout", "GEAR_CookedStewVegetables", "GEAR_CookedStewVenison",
        // Овощи и ингредиенты TFTFT (в таблицах лута их нет — разложены сценой).
        "GEAR_Carrot", "GEAR_Potato", "GEAR_PotatoCooked", "GEAR_Flour", "GEAR_CookingOil",
        "GEAR_Salt", "GEAR_SaltBag", "GEAR_OatsTin", "GEAR_Cereal_A", "GEAR_Cereal_B",
        // Лекарства.
        "GEAR_BottleHydrogenPeroxide", "GEAR_BottleAntibiotics", "GEAR_BottlePainKillers",
        "GEAR_BottleCaffeine", "GEAR_BottleVitaminC", "GEAR_EmergencyStim", "GEAR_MilitaryStim",
        "GEAR_HeavyBandage", "GEAR_OldMansBeardDressing", "GEAR_WaterPurificationTablets",
        // Спички (решение STRELOK 2026-11-14): картонные и деревянные. Огниво и лупа не трогаются.
        "GEAR_PackMatches", "GEAR_WoodMatches",
        // Шкуры, плетёные кожи и кишки, свежие и сушёные (решение STRELOK 2026-11-14): только с животного.
        "GEAR_BearHide", "GEAR_BearHideDried", "GEAR_MooseHide", "GEAR_MooseHideDried",
        "GEAR_WolfPelt", "GEAR_WolfPeltDried", "GEAR_RabbitPelt", "GEAR_RabbitPeltDried",
        "GEAR_CougarHide", "GEAR_CougarHideDried", "GEAR_LeatherHide", "GEAR_LeatherHideDried",
        "GEAR_Leather", "GEAR_LeatherDried", "GEAR_Gut", "GEAR_GutDried",
        // Наконечники и древки стрел, сухие деревца (решения STRELOK 2026-11-14): только своими руками.
        "GEAR_ArrowHead", "GEAR_ArrowManufacturedHead",
        "GEAR_ArrowShaft", "GEAR_ArrowManufacturedShaft",
        "GEAR_MapleSaplingDried", "GEAR_BirchSaplingDried",
    };

    /// <summary>Сырая рыба: в контейнерах и на земле не спавнится, но прибой её выносит (решение STRELOK 2026-11-14).
    /// В таблицах лута её не трогаем: из тех же таблиц берут улов рыбалка и россыпь прибоя.</summary>
    static readonly HashSet<string> s_Fish = new(StringComparer.Ordinal)
    {
        "GEAR_RawBurbot", "GEAR_RawGoldeye", "GEAR_RawSmallMouthBass", "GEAR_RawLakeWhiteFish",
        "GEAR_RawRedIrishLord", "GEAR_RawRockfish", "GEAR_RawCohoSalmon", "GEAR_RawRainbowTrout",
    };

    /// <summary>Имя вещи без хвостов Unity: «(Clone)» и номерного дубля «(1)», «(2)».
    /// Номерной хвост — причина, по которой корм на снегу в Одинокой топи не ловился: рядом лежал дубль
    /// с именем вида `GEAR_DogFood (1)` (нашёл STRELOK 2026-11-14).</summary>
    internal static string Clean(string name)
    {
        if (string.IsNullOrEmpty(name)) return "";
        var n = name.Replace("(Clone)", "").Trim();
        int i = n.LastIndexOf('(');
        if (i > 0 && n.EndsWith(")") && int.TryParse(n.Substring(i + 1, n.Length - i - 2).Trim(), out _))
            n = n.Substring(0, i).Trim();
        return n;
    }

    internal static bool IsBanned(string name)
    {
        var n = Clean(name);
        return n.Length > 0 && (s_Banned.Contains(n) || s_Fish.Contains(n));
    }

    static bool IsFish(string name) => s_Fish.Contains(Clean(name));

    /// <summary>Убрать вещь из мира целиком. Гашение (`SetActive(false)`) оставляло видимый, но неподбираемый
    /// объект — нашёл STRELOK 2026-11-14: спички в Пепельном каньоне нельзя было взять.</summary>
    static void DestroyGearObject(GearItem gi)
    {
        try
        {
            if (gi != null && gi.gameObject != null) UnityEngine.Object.Destroy(gi.gameObject);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: не удалить вещь: " + ex.Message); }
    }

    static readonly HashSet<string> s_Logged = new();

    static void LogOnce(string key, string line)
    {
        if (s_Logged.Add(key)) PurgatoryMod.Log.Msg(line);
    }

    /// <summary>Идёт `Panel_BodyHarvest.SpawnHideAndGutsAfterQuarter`: игра сама создаёт шкуру и кишки на земле.
    /// Это добыча игрока, а не мировой спавн: помечаем её флагом владения `m_HasBeenOwnedByPlayer` (игра сохраняет
    /// его в сейве), чтобы и после выхода из локации/загрузки правило её не удаляло.</summary>
    static int s_Quartering;

    /// <summary>Вещи, созданные четвертованием в текущей сцене (instance id): их не трогает ни очередь, ни обход.</summary>
    static readonly HashSet<int> s_QuarterDrops = new();

    /// <summary>Ссылки на свежие добычи четвертования до конца метода: в `Postfix` ещё раз ставим флаг владения —
    /// на случай, если игра внутри метода сбрасывает флаги созданной вещи.</summary>
    static readonly List<GearItem> s_QuarterItems = new();

    /// <summary>Таблицы лута (контейнеры, тайники, трупы, прибой): вещь не выпадает, её вес достаётся остальным.</summary>
    [HarmonyPatch(typeof(LootTableData), nameof(LootTableData.ShouldFilterOutPrefab))]
    static class Table
    {
        static void Postfix(GameObject __0, ref bool __result)
        {
            if (__result || __0 == null || !InMode) return;
            var name = Clean(__0.name);
            // Сырую рыбу в таблицах не трогаем: из этих же таблиц её берут рыбалка и россыпь прибоя.
            // В контейнерах её запрещает `InContainer` ниже.
            if (name.Length == 0 || IsFish(name) || !s_Banned.Contains(name)) return;
            __result = true;
            LogOnce("таблица " + name, $"ЧИСТИЛИЩЕ: еда не выпадает из таблиц лута ({name})");
        }
    }

    /// <summary>Контейнер: вещь не создаётся — ни из лута, ни из списка сохранения. Сырая рыба запрещена здесь,
    /// потому что тут известен контейнер: в контейнерах прибоя она остаётся (решение STRELOK 2026-11-14).</summary>
    [HarmonyPatch(typeof(Container), nameof(Container.InstantiateGearPrefabInContainer))]
    static class InContainer
    {
        static bool Prefix(Container __instance, string __0)
        {
            if (!InMode) return true;
            var name = Clean(__0);
            if (name.Length == 0) return true;
            bool fish = IsFish(name);
            if (!fish && !s_Banned.Contains(name)) return true;
            if (fish && BeachLoot.IsBeach(__instance)) return true;
            LogOnce("контейнер " + name, $"ЧИСТИЛИЩЕ: в контейнере не создаётся еда ({name})");
            return false;
        }
    }

    /// <summary>Наполнение контейнера: содержимое может появиться мимо создания по имени (скриптовые префабы
    /// `m_ScriptedItemPrefabs`, ранняя загрузка сцены, восстановление из сохранения). Тогда вычищаем уже созданное —
    /// иначе корм для собак или банка остаются внутри ящика (нашёл STRELOK 2026-11-14, Одинокая топь).
    /// Своё, побывавшее у игрока, не трогаем; прибойные контейнеры рыбу оставляют.</summary>
    [HarmonyPatch]
    static class ContainerFill
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            var t = typeof(Container);
            foreach (var n in new[] { nameof(Container.PopulateContents), nameof(Container.InstantiateContents), "PopulateWithScriptedGear" })
            {
                System.Reflection.MethodBase m = null;
                try { m = AccessTools.Method(t, n); }
                catch (Exception ex) { PurgatoryMod.Log.Warning($"PUR еда: метод контейнера {n} не взят: {ex.Message}"); }
                if (m == null)
                {
                    PurgatoryMod.Log.Warning($"PUR еда: у контейнера не найден метод {n} — этот путь не закрыт");
                    continue;
                }
                yield return m;
            }
        }

        static void Prefix(Container __instance) => FilterNames(__instance);

        static void Postfix(Container __instance) => Sweep(__instance);
    }

    /// <summary>Вычеркнуть запрещённые имена из списка, который контейнер собирается создать.</summary>
    static void FilterNames(Container c)
    {
        if (!InMode || c == null) return;
        try
        {
            var names = c.m_GearToInstantiate;
            if (names == null) return;
            for (int i = names.Count - 1; i >= 0; i--)
            {
                var name = names[i];
                bool fish = IsFish(name);
                if (!fish && !s_Banned.Contains(Clean(name))) continue;
                if (fish && BeachLoot.IsBeach(c)) continue;
                names.RemoveAt(i);
                LogOnce("контейнер " + name, $"ЧИСТИЛИЩЕ: в контейнере не создаётся еда ({name})");
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: список контейнера: " + ex.Message); }
    }

    /// <summary>Убрать уже созданное из контейнера — через сам контейнер, чтобы не оставлять битую запись.</summary>
    static void Sweep(Container c)
    {
        if (!InMode || c == null) return;
        try
        {
            var list = new Il2CppSystem.Collections.Generic.List<GearItem>();
            c.GetItems(list);
            int n = 0;
            foreach (var gi in list)
            {
                if (gi == null || !IsBanned(gi.name)) continue;
                if (gi.m_InPlayerInventory || gi.m_BeenInPlayerInventory || gi.m_HasBeenOwnedByPlayer) continue;
                if (IsFish(gi.name) && BeachLoot.IsBeach(c)) continue;
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: еда убрана из контейнера {gi.name} ({c.name}, {GearWorld.Where(gi)})");
                try { c.DestroyGear(gi); } catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: контейнер не отдал вещь: " + ex.Message); }
                DestroyGearObject(gi);
                n++;
            }
            if (n > 0) PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: из контейнера {c.name} убрано еды {n}");
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: разбор контейнера: " + ex.Message); }
    }

    /// <summary>Игрок открыл контейнер: чистим его перед показом содержимого. Вещь могла лечь туда до включения
    /// режима (ранняя загрузка сцены, восстановление из сохранения) — тогда ни создания, ни `Awake` под правилом
    /// не было, и в логе её нет. Нашёл STRELOK 2026-11-14: корм для собак в Одинокой топи, газировка в Отрадной долине.</summary>
    [HarmonyPatch(typeof(Panel_Container), nameof(Panel_Container.SetContainer))]
    static class ContainerPanel
    {
        static void Prefix(Container __0) => Sweep(__0);
    }

    /// <summary>Вещь уже была в мире до включения режима — `Awake` прошёл без правила, в очередь она не попала.
    /// Поэтому после загрузки локации делаем разовый обход: без него корм для собак в сарае Одинокой топи висит
    /// в одном и том же месте (нашёл STRELOK 2026-11-14).</summary>
    static string s_Scene;
    static int s_Sweeps;
    static float s_NextSweep;

    /// <summary>Обходы локации закончены (оба) — по этому признаку перемешивание лута ждёт своей очереди
    /// (STRELOK 2026-11-30: сперва запреты убирают своё, потом тасовка; иначе перестановка ставит вещь,
    /// а обход её тут же снимает).</summary>
    internal static bool SweepDoneFor(string scene) => s_Scene == scene && s_Sweeps >= 2 && s_Queue.Count == 0;

    /// <summary>Первый обход локации закончен. Перемешиванию лута хватает его: второй обход — страховка запретов,
    /// он идёт через 10 с и не должен задерживать первую тасовку (дом у STRELOK оставался нетронутым, 16:26).</summary>
    internal static bool FirstSweepDoneFor(string scene) => s_Scene == scene && s_Sweeps >= 1 && s_Queue.Count == 0;

    /// <summary>Сколько обходов сделано для сцены (для строки «чего жду» в правиле перемешивания).</summary>
    internal static int SweepsFor(string scene) => s_Scene == scene ? s_Sweeps : 0;

    /// <summary>Очередь обхода: вещи снимком на старте обхода, проверка порциями по <see cref="SweepChunk"/>
    /// за кадр. Иначе 1136 вещей и 143 удаления на входе в локацию давали провал в 4.4 с.</summary>
    const int SweepChunk = 50;
    static readonly List<GearItem> s_Queue = new();
    static int s_QueueAt;
    static string s_QueueScene;
    static int s_QueueAll;
    static int s_QueueBanned;

    static void SweepSceneIfDue()
    {
        if (!InMode) return;
        string scene;
        try { scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name; }
        catch { return; }
        if (scene != s_Scene)
        {
            s_Scene = scene;
            s_Sweeps = 0;
            s_NextSweep = Time.unscaledTime + 3f; // дать игре загрузить сцену и восстановить инвентарь
            s_QuarterDrops.Clear(); // старые instance id — из прошлой сцены; сохранённые добычи несут флаг владения
            s_QuarterItems.Clear();
            AbortSweep();
            return;
        }
        if (s_Sweeps >= 2 || Time.unscaledTime < s_NextSweep || s_Queue.Count > 0) return;
        s_Sweeps++;
        s_NextSweep = Time.unscaledTime + 10f;
        BeginSweep(scene);
    }

    /// <summary>Снимок всех созданных вещей локации: один проход по ресурсам, дальше проверяем порциями.</summary>
    static void BeginSweep(string scene)
    {
        AbortSweep();
        s_QueueScene = scene;
        try
        {
            foreach (var gi in Resources.FindObjectsOfTypeAll<GearItem>())
            {
                if (gi == null || gi.gameObject == null) continue;
                if (string.IsNullOrEmpty(gi.gameObject.scene.name)) continue; // заготовка из бандла
                s_QueueAll++;
                s_Queue.Add(gi);
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: обход локации: " + ex.Message); }
    }

    /// <summary>Порция обхода в кадре: те же условия, что были в разовом обходе, только по 50 вещей.</summary>
    static void DrainSweep()
    {
        if (s_Queue.Count == 0) return;
        var until = Math.Min(s_QueueAt + SweepChunk, s_Queue.Count);
        try
        {
            for (; s_QueueAt < until; s_QueueAt++)
            {
                var gi = s_Queue[s_QueueAt];
                if (gi == null || gi.gameObject == null) continue;
                var raw = gi.name;
                // Диагностика имён: похоже на запрещённое, но не совпало — пишем, как называется на самом деле.
                if (raw != null && raw.Contains("DogFood") && !IsBanned(raw))
                    LogOnce("имя " + raw, $"PUR еда: похожее имя вне правила «{raw}» ({s_QueueScene})");
                if (!IsBanned(raw)) continue;
                Check(gi);
                s_QueueBanned++;
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: обход локации: " + ex.Message); }
        if (s_QueueAt < s_Queue.Count) return;
        PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: обход локации {s_QueueScene}: вещей {s_QueueAll}, запрещённых {s_QueueBanned}");
        AbortSweep();
    }

    static void AbortSweep()
    {
        s_Queue.Clear();
        s_QueueAt = 0;
        s_QueueScene = null;
        s_QueueAll = 0;
        s_QueueBanned = 0;
    }

    /// <summary>Раскладчик сцены: вещи лежат в нём готовыми объектами и включаются по выбору игры.
    /// Гасим еду сразу после того, как раскладчик отработал (или восстановил вещь из сохранения).</summary>
    static void Kill(RandomSpawnObject s)
    {
        if (!InMode || s == null) return;
        int n = 0;
        foreach (var gi in s.GetComponentsInChildren<GearItem>(true))
        {
            if (gi == null || gi.gameObject == null || !gi.gameObject.activeSelf || !IsBanned(gi.name)) continue;
            DestroyGearObject(gi);
            n++;
            LogOnce("сцена " + gi.name, $"ЧИСТИЛИЩЕ: раскладчик сцены не кладёт еду ({gi.name}, {s.name})");
        }
        if (n > 0) PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: из раскладчика {s.name} убрано еды {n}");
    }

    /// <summary>Четвертование туши: `SpawnHideAndGutsAfterQuarter` создаёт шкуру и кишки через `Object.Instantiate`
    /// (внутри синхронно проходит `GearItem.Awake`). Пока метод идёт, `Placed` помечает такие вещи своими, а `Postfix`
    /// ставит им постоянный флаг владения. Приём как у окон торговца в `GearWorld` плюс сохранённый признак.</summary>
    [HarmonyPatch(typeof(Panel_BodyHarvest), "SpawnHideAndGutsAfterQuarter")]
    static class QuarterDrops
    {
        static void Prefix() => s_Quartering++;
        static void Finalizer() => s_Quartering--;

        static void Postfix()
        {
            for (int i = 0; i < s_QuarterItems.Count; i++)
            {
                var gi = s_QuarterItems[i];
                if (gi == null) continue;
                try { gi.m_HasBeenOwnedByPlayer = true; }
                catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: флаг добычи четвертования: " + ex.Message); }
            }
            s_QuarterItems.Clear();
        }
    }

    /// <summary>Страховка для «на земле»: любая созданная вещь проверяется на следующем кадре — к этому времени
    /// игра уже положила в инвентарь то, что выдала игроку (стартовый набор, крафт, консоль, торговец).
    /// Так ловятся и вещи, разложенные по локациям без раскладчика.</summary>
    [HarmonyPatch(typeof(GearItem), nameof(GearItem.Awake))]
    static class Placed
    {
        static void Postfix(GearItem __instance)
        {
            try
            {
                if (!InMode || __instance == null) return;
                var go = __instance.gameObject;
                // Заготовка из бандла — не вещь в мире: у неё нет сцены.
                if (go == null || string.IsNullOrEmpty(go.scene.name)) return;
                if (!IsBanned(__instance.name)) return;
                // Шкура и кишки из четвертования — добыча игрока: свой постоянный флаг владения (его игра пишет в сейв),
                // не ставим в очередь и запоминаем, чтобы обход не убрал в этом заходе.
                if (s_Quartering > 0)
                {
                    __instance.m_HasBeenOwnedByPlayer = true;
                    if (s_QuarterDrops.Add(__instance.GetInstanceID()))
                    {
                        s_QuarterItems.Add(__instance);
                        PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: добыча четвертования оставлена на земле ({Clean(__instance.name)})");
                    }
                    return;
                }
                PendingGear.Add(__instance, "spawn");
            }
            catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: еда на земле (постановка): " + ex.Message); }
        }
    }

    internal static void Process()
    {
        PendingGear.Each("spawn", Check);
        SweepSceneIfDue();
        DrainSweep();
    }

    /// <summary>Обход локации целиком и сразу, без порций по кадрам. Зовёт правило перемешивания лута перед
    /// тасовкой, пока игрок ещё на тёмном экране загрузки: так запреты и тасовка укладываются в загрузку,
    /// без работ через 3, 10 и 30 секунд после входа (жалоба STRELOK 2026-11-30 на пролаги).</summary>
    internal static void SweepNow(string scene)
    {
        if (!InMode) return;
        int all = 0, banned = 0;
        try
        {
            foreach (var gi in Resources.FindObjectsOfTypeAll<GearItem>())
            {
                if (gi == null || gi.gameObject == null) continue;
                if (string.IsNullOrEmpty(gi.gameObject.scene.name)) continue; // заготовка из бандла
                all++;
                if (!IsBanned(gi.name)) continue;
                Check(gi);
                banned++;
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR обход перед тасовкой: " + ex.Message); }
        s_Scene = scene;
        s_Sweeps = 2;
        AbortSweep();
        PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: обход локации {scene} перед тасовкой: вещей {all}, запрещённых {banned}");
    }

    static void Check(GearItem gi)
    {
        if (!InMode) return;
        try
        {
            if (gi == null) return;
            // Добыча четвертования (шкура, кишки) в этом заходе: создана игрой для игрока, а не спавн мира.
            if (s_QuarterDrops.Contains(gi.GetInstanceID())) return;
            // Торговец — исключение: идёт сделка, вещь в ящике или торговец сам её положил.
            if (GearWorld.InTraderWindow || GearWorld.TakeAllowed(gi) || GearWorld.InTraderBox(gi)) return;
            // Сырую рыбу выносит прибой — его россыпь и его контейнеры: там она остаётся.
            if (IsFish(gi.name) && BeachLoot.IsBeach(gi)) return;
            // Вещь у игрока (руки, камера осмотра) — не мир. Пойманная рыба появляется именно там,
            // и страховка гасила её раньше, чем игра клала улов в инвентарь (нашёл STRELOK 2026-11-14).
            if (GearWorld.OnPlayer(gi))
            {
                if (IsFish(gi.name)) LogOnce("улов " + Clean(gi.name), $"ЧИСТИЛИЩЕ: улов оставлен у игрока ({Clean(gi.name)})");
                return;
            }
            // Своё и выданное игроку не трогаем: крафт, консоль, стартовый набор, вещи из инвентаря.
            // Сюда же попадает сохранённая добыча четвертования: у неё с 25.12 стоит наш флаг владения.
            if (gi.m_InPlayerInventory || gi.m_BeenInPlayerInventory || gi.m_HasBeenOwnedByPlayer) return;
            // Готовится и вялится — действие игрока: из горшка, сковороды и сушилки не забираем
            // (проверка раньше контейнера: посуда тоже может лежать в контейнере).
            if (gi.GetComponentInParent<CookingPotItem>() != null) return;
            if (gi.GetComponentInParent<CookingSlot>() != null) return;
            if (gi.GetComponentInParent<CuringStorage>() != null) return;
            // Контейнер: вещь могла появиться мимо создания по имени — убираем через сам контейнер.
            var box = gi.GetComponentInParent<Container>();
            if (box != null)
            {
                if (IsFish(gi.name) && BeachLoot.IsBeach(box)) return;
                PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: еда убрана из контейнера {gi.name} ({box.name}, {GearWorld.Where(gi)})");
                try { box.DestroyGear(gi); } catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: контейнер не отдал вещь: " + ex.Message); }
                DestroyGearObject(gi);
                return;
            }
            PurgatoryMod.Log.Msg($"ЧИСТИЛИЩЕ: еда или лекарство убрано с земли {gi.name} ({GearWorld.Where(gi)})");
            DestroyGearObject(gi);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: еда на земле: " + ex.Message); }
    }

    [HarmonyPatch]
    static class Spawner
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            var t = typeof(RandomSpawnObject);
            foreach (var n in new[] { "Start", "Initialize", "ActivateRandomObject", "LoadObject", "MaybeReroll", "CheckForSpawnInOldSaves" })
            {
                System.Reflection.MethodBase m = null;
                try { m = AccessTools.Method(t, n); }
                catch (Exception ex) { PurgatoryMod.Log.Warning($"PUR еда: метод раскладчика {n} не взят: {ex.Message}"); }
                if (m == null)
                {
                    PurgatoryMod.Log.Warning($"PUR еда: у раскладчика сцены не найден метод {n} — вещь сцены этим путём не поймается");
                    continue;
                }
                yield return m;
            }
        }

        static void Postfix(RandomSpawnObject __instance) => Kill(__instance);
    }
}
