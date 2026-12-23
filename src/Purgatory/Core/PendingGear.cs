using System;
using System.Collections.Generic;
using Il2Cpp;
using UnityEngine;

namespace Purgatory;

/// <summary>Вещи, появившиеся в мире: правила смотрят их на следующем кадре — к этому времени игра уже положила
/// в инвентарь то, что выдала игроку (крафт, консоль, торговец, стартовый набор), и видно, чья это вещь.
/// Очередь своя у каждого правила: иначе первый же `Each` съедает вещи другого правила и проверяет их чужими
/// условиями (нашёл ревьюер 2026-11-14 — еду гасил код спальников).</summary>
static class PendingGear
{
    static readonly List<(GearItem gi, int frame, string rule)> s_Items = new();

    internal static void Add(GearItem gi, string rule) => s_Items.Add((gi, Time.frameCount, rule));

    /// <summary>Раз в кадр: отдаёт проверке вещи своего правила, созданные в прошлых кадрах.</summary>
    internal static void Each(string rule, Action<GearItem> check)
    {
        if (s_Items.Count == 0) return;
        int now = Time.frameCount;
        for (int i = s_Items.Count - 1; i >= 0; i--)
        {
            var (gi, frame, owner) = s_Items[i];
            if (owner != rule || frame >= now) continue;
            s_Items.RemoveAt(i);
            check(gi);
        }
    }
}
