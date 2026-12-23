using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;

namespace Purgatory;

/// <summary>Общее для правил мира: где лежит вещь, не в ящике ли торговца и не идёт ли сейчас сделка.
/// Торговец — исключение из всех правил (решение 2026-11-04): его ящик создаёт награды заранее, до выдачи игроку,
/// а сдаваемое и награды переставляются ещё в нескольких окнах сделки.</summary>
static class GearWorld
{
    /// <summary>Вещь в ящике торговца — цена, награда или выданное: правила мира её не трогают.</summary>
    internal static bool InTraderBox(GearItem gi)
    {
        if (gi == null) return false;
        try { return gi.GetComponentInParent<Il2CppTLD.Trader.ExchangeBox>() != null; }
        catch { return false; }
    }

    /// <summary>Вещь у игрока: в руках, в камере осмотра — это не мир, правила её не трогают.
    /// Нашёл STRELOK 2026-11-14 в игре: пойманная рыба появляется в `InspectGearCamera` под игроком,
    /// страховка «на земле» гасила её через кадр — улов не попадал в инвентарь.
    /// Сначала спрашиваем игру про игрока, запасной путь — имя узла в цепочке родителей.</summary>
    static int s_PlayerFail;

    internal static bool OnPlayer(GearItem gi)
    {
        if (gi == null) return false;
        try
        {
            var player = GameManager.GetPlayerTransform();
            if (player != null && gi.transform != null && gi.transform.IsChildOf(player)) return true;
        }
        catch (Exception ex) { if (s_PlayerFail++ == 0) PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: игрок не определён: " + ex.Message); }
        try
        {
            for (var t = gi.transform.parent; t != null; t = t.parent)
            {
                var n = t.name;
                if (n == null) continue;
                if (n == "InspectGearCamera" || n.StartsWith("CHARACTER_", System.StringComparison.Ordinal)) return true;
            }
        }
        catch (Exception ex) { if (s_PlayerFail++ == 0) PurgatoryMod.Log.Warning("ЧИСТИЛИЩЕ: родители вещи: " + ex.Message); }
        return false;
    }

    /// <summary>Где лежит: сцена, цепочка родителей, был ли в контейнере, место.</summary>
    internal static string Where(GearItem gi)
    {
        var path = "";
        for (var t = gi.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
        var p = gi.transform.position;
        return $"сцена {gi.gameObject.scene.name}, путь /{path}, в контейнере {gi.m_BeenInContainer}, место ({p.x:0.#},{p.y:0.#},{p.z:0.#})";
    }

    static int s_Trader;
    static readonly HashSet<int> s_Allowed = new();

    /// <summary>Идёт сделка торговца: вещи в это время рождаются и переставляются, правила их не трогают.</summary>
    internal static bool InTraderWindow => s_Trader > 0;

    /// <summary>Вещь, которую торговец положил сам: оставляем, даже если через кадр она ещё не у игрока.
    /// Метку снимает первый, кто спросил (спальники) — поэтому для «просто узнать» есть <see cref="TraderAdded"/>.</summary>
    internal static bool TakeAllowed(GearItem gi) => gi != null && s_Allowed.Remove(gi.GetInstanceID());

    /// <summary>Эту вещь положил торговец (метку не снимает). Раньше у `WorldClothing` был свой такой же набор
    /// и свои патчи на те же методы — сведено в один счётчик 14.12 (этап 2 плана ремонта).</summary>
    internal static bool TraderAdded(GearItem gi) => gi != null && s_Allowed.Contains(gi.GetInstanceID());

    /// <summary>Снять метку «положил торговец»: вещь ушла из внимания правила.</summary>
    internal static void Forget(GearItem gi) { if (gi != null) s_Allowed.Remove(gi.GetInstanceID()); }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.ExchangeBox), nameof(Il2CppTLD.Trader.ExchangeBox.PrepareAndShowRewards))]
    static class TraderRewards
    {
        static void Prefix() => s_Trader++;
        static void Finalizer() => s_Trader--;
    }

    /// <summary>Сдача цены и завершение сделки — тоже окна торговца.</summary>
    [HarmonyPatch(typeof(Il2CppTLD.Trader.ExchangeBox), nameof(Il2CppTLD.Trader.ExchangeBox.PrepareItemsInExchange))]
    static class TraderPrice
    {
        static void Prefix() => s_Trader++;
        static void Finalizer() => s_Trader--;
    }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.TraderManager), nameof(Il2CppTLD.Trader.TraderManager.CompleteTrade))]
    static class TraderComplete
    {
        static void Prefix() => s_Trader++;
        static void Finalizer() => s_Trader--;
    }

    [HarmonyPatch(typeof(Il2CppTLD.Trader.ExchangeBox), nameof(Il2CppTLD.Trader.ExchangeBox.AddItem))]
    static class TraderAdd
    {
        static void Prefix(GearItem __1)
        {
            if (__1 != null) s_Allowed.Add(__1.GetInstanceID());
        }
    }
}
