using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>Режим «ЧИСТИЛИЩЕ»: копия конфига «Незваного гостя» со своим именем, текстами и своей копией настроек.</summary>
static class Mode
{
    public const string ConfigName = "Chistilishche";
    const string BaseName = "Interloper";
    public const string NameKey = "CHI_MODE_NAME";
    public const string DescKey = "CHI_MODE_DESC";
    public const string BulletsKey = "CHI_MODE_BULLETS";

    /// <summary>В игре сейчас наш режим. Один предикат на весь мод (этап 3 плана ремонта 13.12): раньше эта
    /// проверка стояла копипастой в десяти файлах, и любая правка условия требовала десяти одинаковых правок.
    /// Смотреть только через это свойство; где нужен сам конфиг (а не ответ «наш ли»), берут `s_CurrentGameMode`.</summary>
    internal static bool IsCurrent => ExperienceModeManager.s_CurrentGameMode?.name == ConfigName;

    /// <summary>Вступление слева под списком сложностей — дословно от STRELOK (06.12); текст по языку игры — `Core\Loc.cs`.</summary>
    public static string IntroText => LocTable.Get(DescKey) ?? "";

    /// <summary>Пункты справа, в описании сложности — дословно от STRELOK (06.12);
    /// после буллета — два пробела, как в ванильных пунктах (иначе текст липнет к точке). Текст по языку игры — `Core\Loc.cs`.</summary>
    public static string BulletsText => LocTable.Get(BulletsKey) ?? "";

    public static SandboxConfig Config;
    public static bool Registered;
    /// <summary>День появления торговца: 100 по умолчанию, 0 — если лежит тестовый флаг
    /// `Purgatory\test-trader.flag` (чтобы не проматывать сто дней при проверках).</summary>
    public static int TraderDay => PurgatoryMod.TestTrader ? 0 : 100;

    static GameModeConfig s_Stalker;
    /// <summary>Конфиг «Сталкера» из списка режимов (на нём проверяется ассортимент торговца ЧИСТИЛИЩА).</summary>
    public static GameModeConfig Stalker
    {
        get
        {
            if (s_Stalker == null) s_Stalker = ExperienceModeManager.GetGameModeFromName("Stalker");
            return s_Stalker;
        }
    }

    static Il2CppSystem.Collections.Generic.List<GameModeConfig> Modes()
    {
        var mgr = ExperienceModeManager.Instance;
        if (mgr == null) return null;
        try { return mgr.GetAvailableGameModes()?.Cast<Il2CppSystem.Object>().TryCast<Il2CppSystem.Collections.Generic.List<GameModeConfig>>(); }
        catch { return null; }
    }

    public static void TryRegister()
    {
        var list = Modes();
        if (list == null) return;
        SandboxConfig baseCfg = null, stalker = null;
        foreach (var c in list)
        {
            if (c == null) continue;
            if (c.name == ConfigName && c == Config) { Registered = true; return; }
            if (c.name == BaseName) baseCfg = c.TryCast<SandboxConfig>();
            if (c.name == "Stalker") stalker = c.TryCast<SandboxConfig>();
        }
        if (baseCfg == null || stalker == null) return;
        bool recreated = Config == null; // null и для уничтоженного игрой объекта
        if (recreated)
        {
            Create(baseCfg);
            // Выбор стартового региона — как на «Сталкере».
            Config.m_StartRegionSelectionBlocked = stalker.m_StartRegionSelectionBlocked;
            Config.m_AvailableStartRegions = stalker.m_AvailableStartRegions;
            // Без выбора активных подвигов.
            Config.m_NumFeats = 0;
            PurgatoryMod.Log.Msg($"PUR подвиги: Stalker={stalker.m_NumFeats} Interloper={baseCfg.m_NumFeats} {ConfigName}={Config.m_NumFeats}");
            // Торговец: выборка обменов как на «Сталкере», день появления — TraderDay (тест: 0 при флаге).
            var t = stalker.m_XPMode.m_TraderTunables;
            var own = Config.m_XPMode.m_TraderTunables;
            own.m_CommonExchangesDrawn = t.m_CommonExchangesDrawn;
            own.m_RareExchangesDrawn = t.m_RareExchangesDrawn;
            own.m_ExtraRareExchangesDrawn = t.m_ExtraRareExchangesDrawn;
            own.m_DaysBeforeAvailable = TraderDay;
            Config.m_XPMode.m_TraderTunables = own;
            PurgatoryMod.Log.Msg($"PUR торговец: дней до появления {Config.m_XPMode.m_TraderTunables.m_DaysBeforeAvailable}, обменов {own.m_CommonExchangesDrawn}/{own.m_RareExchangesDrawn}/{own.m_ExtraRareExchangesDrawn}");
            // Смерть перманентная: «обман смерти» выключен — слово STRELOK 14.12 («на Страдании смерть
            // перманентная, у нас должно быть так же»). Механизм штатный: у режима есть тунаблы «жизни после
            // смерти» — в них поле `m_AvailableLives` (`ExperienceMode.m_LifeAfterDeathTunables`), и игра
            // решает по нему: `LifeAfterDeathManager.get_IsSystemEnabled` = жизни больше нуля
            // (`LifeAfterDeathManager.txt:3`). Ноль жизней — панели «жизнь после смерти» нет вовсе.
            var lad = Config.m_XPMode.m_LifeAfterDeathTunables;
            int lives = lad.m_AvailableLives;
            lad.m_AvailableLives = 0;
            Config.m_XPMode.m_LifeAfterDeathTunables = lad;
            PurgatoryMod.Log.Msg($"PUR обман смерти: жизней было {lives}, у нас {Config.m_XPMode.m_LifeAfterDeathTunables.m_AvailableLives} — смерть перманентная");
        }
        list.Add(Config);
        PurgatoryMod.Log.Msg(Registered
            ? $"Режим {ConfigName} выпал из списка режимов и возвращён{(recreated ? " (конфиг создан заново)" : "")}"
            : $"Режим {ConfigName} добавлен в список режимов (основа {BaseName})");
        Registered = true;
    }

    /// <summary>Наш конфиг, при нужде заново созданный и возвращённый в список.</summary>
    public static GameModeConfig Ensure()
    {
        TryRegister();
        return Config;
    }

    static void Create(SandboxConfig baseCfg)
    {
        Config = UnityEngine.Object.Instantiate(baseCfg);
        Config.name = ConfigName;
        Config.hideFlags = HideFlags.DontUnloadUnusedAsset;
        var xp = UnityEngine.Object.Instantiate(baseCfg.m_XPMode);
        xp.name = "EXPERIENCEMODE_" + ConfigName;
        xp.hideFlags = HideFlags.DontUnloadUnusedAsset;
        xp.m_LocalizedDisplayName = Loc(NameKey);
        xp.m_LocalizedDescription = Loc(BulletsKey); // пункты справа в описании сложности
        Config.m_XPMode = xp;
        Config.m_ModeName = Loc(NameKey);
        Config.m_Description = Loc(DescKey);
        Config.m_SpriteName = ModeIcon.Key; // значок режима: своя картинка, см. Core\ModeIcon.cs
    }

    static LocalizedString Loc(string key) => new LocalizedString { m_LocalizationID = key };
}

/// <summary>Ассортимент торговца — как на «Сталкере»: проверки «годится ли обмен, награда, сдаваемое для этой сложности»
/// на время вызова видят режим «Сталкер». Решение пользователя 2026-11-05.</summary>
static class TraderStalkerStock
{
    public static int Calls;
    static int s_Depth; // >0 — идёт проверка торговца на ЧИСТИЛИЩЕ: тип сложности = Stalker
    public static bool Swapped => s_Depth > 0;
    static void Swap(ref GameModeConfig __state)
    {
        Calls++;
        __state = null;
        var cur = ExperienceModeManager.s_CurrentGameMode;
        if (cur == null || cur.name != Mode.ConfigName) return;
        var st = Mode.Stalker;
        if (st == null) return;
        __state = cur;
        s_Depth++;
        ExperienceModeManager.s_CurrentGameMode = st;
    }
    static void Back(GameModeConfig __state)
    {
        if (__state == null) return;
        ExperienceModeManager.s_CurrentGameMode = __state;
        s_Depth--;
    }

    // Выключатели вещей (DisableObjectForXPMode) и запреты оружия смотрят тип сложности — у ЧИСТИЛИЩА он Interloper.
    [HarmonyPatch(typeof(ExperienceModeManager), nameof(ExperienceModeManager.GetCurrentExperienceModeType))]
    static class ModeType { static void Postfix(ref ExperienceModeType __result) { if (s_Depth > 0) __result = ExperienceModeType.Stalker; } }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.TraderManager), nameof(Il2CppTLD.Trader.TraderManager.RollExchanges))]
    static class Roll
    {
        static void Prefix(ref GameModeConfig __state) => Swap(ref __state);
        static void Finalizer(GameModeConfig __state) => Back(__state);
    }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.TradeExchangeData), nameof(Il2CppTLD.Trader.TradeExchangeData.IsValidInCurrentGamemode))]
    static class Exchange { static void Prefix(ref GameModeConfig __state) => Swap(ref __state); static void Finalizer(GameModeConfig __state) => Back(__state); }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.TradeExchangeData), nameof(Il2CppTLD.Trader.TradeExchangeData.IsGainedItemValidInCurrentGamemode))]
    static class Gained { static void Prefix(ref GameModeConfig __state) => Swap(ref __state); static void Finalizer(GameModeConfig __state) => Back(__state); }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.ExchangeItem), nameof(Il2CppTLD.Trader.ExchangeItem.IsValidInCurrentGamemode))]
    static class Item { static void Prefix(ref GameModeConfig __state) => Swap(ref __state); static void Finalizer(GameModeConfig __state) => Back(__state); }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.ExchangeItemCategory), nameof(Il2CppTLD.Trader.ExchangeItemCategory.IsValidInCurrentGamemode))]
    static class Category { static void Prefix(ref GameModeConfig __state) => Swap(ref __state); static void Finalizer(GameModeConfig __state) => Back(__state); }
}
