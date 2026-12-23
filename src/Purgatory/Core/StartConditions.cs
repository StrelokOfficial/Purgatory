using HarmonyLib;
using Il2Cpp;

namespace Purgatory;

/// <summary>Стартовые условия нового забега на «ЧИСТИЛИЩЕ» — первая погода всегда CLEAR, время с 8 до 16 часов
/// (правило STRELOK 2026-11-30; уточнение: ясно только на старте, дальше игра вольна ставить любую).
/// Стартовую погоду выбирает сама игра: `StartSettings.SetWeather` → `SetRandomWeather` по весам. Поэтому не
/// перебиваем её после старта и не запираем: даём выбору вес Clear 100, всем прочим 0, случайная погода включена.
/// Разведка 30.11: без этого выпадал `ClearAurora` на 6,3 часа; с весами — штатный сет `Clear_<регион>` на 3–4,6 часа.
/// Ветер не трогаем (указание STRELOK 30.11: «оставляем в покое и не ломаем»).</summary>
static class StartConditions
{
    static bool Ours => Mode.IsCurrent;

    /// <summary>Первая непустая строка отладки перехода: имя сета и его длительность в часах.</summary>
    static string SetLine()
    {
        try
        {
            var dbg = GameManager.GetWeatherTransitionComponent()?.GetDebugString();
            if (string.IsNullOrEmpty(dbg)) return "нет";
            foreach (var line in dbg.Split('\n'))
                if (!string.IsNullOrWhiteSpace(line)) return line.Trim();
        }
        catch (System.Exception ex) { return "err: " + ex.Message; }
        return "нет";
    }

    /// <summary>Старт забега прошёл — для правила перемешивания лута (не тасовать предстартовый набор).
    /// Счётчик: в одной сессии может быть несколько новых забегов, и каждый старт двигает счётчик.</summary>
    internal static bool StartDone => Starts > 0;
    internal static int Starts;

    [HarmonyPatch(typeof(StartSettings), nameof(StartSettings.SetWeather))]
    static class SettingWeather
    {
        /// <summary>Старт забега уже прошёл: по этой метке перемешивание лута не тасует предстартовый набор
        /// (STRELOK 2026-11-30: на новом забеге игра сперва создаёт временные объекты и заменяет их настоящими).</summary>
        internal static bool Started;

        /// <summary>Выбор стартовой погоды: случайный, но с единственным весом — ясно.</summary>
        static void Prefix(StartSettings __instance)        {
            if (!Ours) return;
            __instance.m_RandomWeather = true;
            __instance.m_LockWeather = false;
            __instance.m_WeatherClearWeight = 100;
            __instance.m_WeatherCloudyWeight = 0;
            __instance.m_WeatherLightSnowWeight = 0;
            __instance.m_WeatherHeavySnowWeight = 0;
            __instance.m_WeatherBlizzardWeight = 0;
            __instance.m_WeatherLightFogWeight = 0;
            __instance.m_WeatherDenseFogWeight = 0;
            __instance.m_WeatherElectrostaticFogWeight = 0;
            __instance.m_WeatherAurora = 0;
            PurgatoryMod.Log.Msg("PUR старт: выбор погоды — Clear 100, остальные веса 0");
        }

        static void Postfix()
        {
            if (!Ours) return;
            SettingWeather.Started = true;
            StartConditions.Starts++;
            var weather = GameManager.GetWeatherComponent();
            PurgatoryMod.Log.Msg($"PUR старт: погода {weather?.GetWeatherStage().ToString()}, IsClear={weather?.IsClear()}, сет={SetLine()}");
        }
    }

    [HarmonyPatch(typeof(StartSettings), nameof(StartSettings.SetTime))]
    static class SettingTime
    {
        static void Postfix()
        {
            if (!Ours) return;
            var tod = GameManager.GetTimeOfDayComponent();
            if (tod == null) { PurgatoryMod.Log.Warning("PUR старт: TimeOfDay не найден, время не поставлено"); return; }
            // «С 8 утра до 16 часов дня», до 16 не включая: часы 8..15, минуты 00.
            int hour = UnityEngine.Random.Range(8, 16);
            tod.SetNormalizedTime(hour / 24f);
            PurgatoryMod.Log.Msg($"PUR старт: время {hour}:00");
        }
    }
}
