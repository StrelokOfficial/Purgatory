using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

[assembly: MelonInfo(typeof(Purgatory.PurgatoryMod), "Purgatory", "0.1.1", "STRELOK")]
[assembly: MelonGame("Hinterland", "TheLongDark")]

namespace Purgatory;

/// <summary>Мод «ЧИСТИЛИЩЕ»: свой уровень сложности со своими правилами.</summary>
public sealed class PurgatoryMod : MelonMod
{
    internal static MelonLogger.Instance Log;
    static string diagFlag;
    /// <summary>Тестовый режим: торговец доступен с нулевого дня (флаг `UserData\Purgatory\test-trader.flag`).</summary>
    internal static bool TestTrader;
    bool diagDone;
    float nextCheck;

    public override void OnInitializeMelon()
    {
        Log = LoggerInstance;
        diagFlag = Store.PathOf("diag.flag");
        TestTrader = File.Exists(Store.PathOf("test-trader.flag"));
        Log.Msg("ЧИСТИЛИЩЕ загружено" + (File.Exists(diagFlag) ? " (режим разведки)" : "") + (TestTrader ? " (торговец с 0-го дня)" : ""));
    }

    public override void OnUpdate()
    {
        WorldClothing.Process();
        NoBedrolls.Process();
        NoSpawn.Process();
        ParkaSleeves.Process();
        // Перемешивание лута (правило STRELOK 30.11, вариант A — обмен парами). Выключалось на время разбора брака.
        LootShuffle.Process();
        StatsAuto.Process();
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + 2f;
        // Список режимов игра грузит при старте; наш режим нужен в нём до загрузки сохранения.
        // Игра пересобирает список режимов при загрузке забега: проверяем каждый раз, а не один.
        Mode.TryRegister();
        BeachLoot.Sweep();
        if (Mode.Registered) Figurine.EnsureLoaded();
        if (Mode.Registered) Figurine.WatchCard();
        if (Mode.Registered) Bedroll.Process();
        if (Mode.Registered) TraderBedroll.Process();
        if (diagDone || !Mode.Registered) return;
        diagDone = true;
        if (File.Exists(diagFlag)) MelonCoroutines.Start(DiagThenQuit());
    }

    static IEnumerator DiagThenQuit()
    {
        yield return new WaitForSecondsRealtime(5f);
        try { Diag.Run(); }
        catch (Exception ex) { Log.Error("PUR разведка упала: " + ex); }
        Log.Msg("PUR итог");
        File.Delete(diagFlag);
        Application.Quit();
    }
}
