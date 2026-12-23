using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

/// <summary>Стартовый набор на «ЧИСТИЛИЩЕ»: одежда портится до 0% и снимается в рюкзак, а в рюкзак обязательно
/// выдаётся увеличительное стекло (правило STRELOK 2026-11-30: спичек в мире нет, без лупы огонь — только от огнива).
/// Встраиваемся в сообщение о выданных вещах.</summary>
[HarmonyPatch(typeof(Il2CppTLD.Gear.StartGearData), nameof(Il2CppTLD.Gear.StartGearData.AddStartingGearToPlayer))]
static class RuinStartClothing
{
    static void Prefix(PlayerManager __0, ref Il2CppSystem.Action<Il2CppSystem.Collections.Generic.List<GearItem>> __1)
    {
        var mode = ExperienceModeManager.s_CurrentGameMode;
        if (mode == null || mode.name != Mode.ConfigName) return;
        var original = __1;
        var player = __0;
        __1 = (System.Action<Il2CppSystem.Collections.Generic.List<GearItem>>)(gear =>
        {
            int n = 0;
            if (gear != null)
                foreach (var gi in gear)
                {
                    if (gi == null) continue;
                    bool cloth = gi.GetComponent<ClothingItem>() != null;
                    PurgatoryMod.Log.Msg($"Стартовая вещь: {gi.name} x{gi.m_StackableItem?.m_Units ?? 1}{(cloth ? " — одежда, испорчена" : "")}");
                    if (!cloth) continue;
                    gi.ForceWornOut();
                    n++;
                }
            PurgatoryMod.Log.Msg($"Стартовая одежда испорчена: {n} из {(gear == null ? 0 : gear.Count)} вещей");
            original?.Invoke(gear);
            // Испорченную одежду — с тела в рюкзак (после штатной обработки: надевать может она).
            if (gear == null || player == null) return;
            int off = 0;
            foreach (var gi in gear)
            {
                var ci = gi == null ? null : gi.GetComponent<ClothingItem>();
                if (ci == null || !ci.IsWearing()) continue;
                player.TakeOffClothingItem(gi);
                off++;
                if (ci.IsWearing()) PurgatoryMod.Log.Warning($"{gi.name} не снялась");
            }
            PurgatoryMod.Log.Msg($"Стартовая одежда снята в рюкзак: {off}");

            // Правило STRELOK 2026-11-30: спичек в мире нет — забег начинается только с увеличительным стеклом.
            // Ассет ванильный (предмет GEAR_MagnifyingLens из бандла игры), свой бандл не нужен.
            const string Lens = "GEAR_MagnifyingLens";
            var inv = GameManager.GetInventoryComponent();
            if (inv == null) { PurgatoryMod.Log.Warning("PUR стартовый набор: инвентаря нет, лупа не выдана"); return; }
            if (inv.NumGearInInventory(Lens, false) > 0) { PurgatoryMod.Log.Msg("PUR стартовый набор: лупа уже есть"); return; }
            var lens = GearItem.InstantiateGearItem(Lens);
            if (lens == null) { PurgatoryMod.Log.Warning($"PUR стартовый набор: лупа не создалась ({Lens})"); return; }
            // Игра роллит состояние новой вещи (RollGearConditionAndWeight): без этой строки лупа приходила с рандомом
            // (в забегах 30.11 — 28,6 и 54,2). Переустанавливаем на «идеальное» (нашёл STRELOK 30.11).
            lens.RollGearCondition(GearStartCondition.Perfect);
            inv.AddGear(lens, false);
            PurgatoryMod.Log.Msg($"PUR стартовый набор: лупа выдана, прочность {lens.CurrentHP:0.#}, в рюкзаке {inv.NumGearInInventory(Lens, false)}");
        });
    }
}
