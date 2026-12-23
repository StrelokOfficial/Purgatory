using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using UnityEngine.AddressableAssets;

namespace Purgatory;

/// <summary>
/// Свои вещи из Unity-бандла: компоненты живут на ассете, а игра выгружает бандл при переходе в забег.
/// Поэтому сборка префаба идемпотентна и вызывается в момент выдачи (крафт, консоль, загрузка), а не один
/// раз в меню. Иначе `GearItem.InstantiateGearItem` не находит `GearItem` на префабе и крафт отдаёт пустоту
/// (та же причина, что у ящика торговца: `FinishTryInstantiateAsset`).
/// </summary>
static class Bundle
{
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;

    /// <summary>GUID префаба → достройка. Заполняется при сборке вещи.</summary>
    static readonly Dictionary<string, Func<GearItem>> s_ByGuid = new(StringComparer.OrdinalIgnoreCase);

    internal static void Register(string guid, Func<GearItem> ensure)
    {
        if (string.IsNullOrEmpty(guid) || ensure == null) return;
        s_ByGuid[guid] = ensure;
    }

    /// <summary>Все свои вещи: перед панелью крафта ссылки на компоненты префабов должны быть живыми.</summary>
    internal static void EnsureAll()
    {
        Guard("портянки", FootWraps.Ensure);
        Guard("кальсоны", Underwear.Ensure);
        try { Clothes.EnsureAll(); } catch (Exception ex) { Log.Warning("PUR одежда: достройка — " + ex.Message); }
        Guard("спальник", Bedroll.Ensure);
        try { Figurine.Ensure(); } catch (Exception ex) { Log.Warning("PUR фигурка: достройка — " + ex.Message); }
    }

    static void Guard(string what, Func<GearItem> ensure)
    {
        try { ensure(); } catch (Exception ex) { Log.Warning($"PUR {what}: достройка — {ex.Message}"); }
    }

    internal static void EnsureForGuid(string guid)
    {
        try
        {
            if (guid != null && s_ByGuid.TryGetValue(guid, out var ensure)) ensure();
        }
        catch (Exception ex) { Log.Warning("PUR выдача: достройка — " + ex.Message); }
    }

    /// <summary>Открытие панели крафта: список и результат берут поля чертежей, ссылки должны быть живыми.</summary>
    [HarmonyPatch(typeof(Panel_Crafting), nameof(Panel_Crafting.Enable), new[] { typeof(bool) })]
    static class CraftPanel { static void Prefix() => EnsureAll(); }

    /// <summary>Нажали «создать»: достраиваем ещё раз перед завершением крафта.</summary>
    [HarmonyPatch(typeof(Panel_Crafting), nameof(Panel_Crafting.OnBeginCrafting))]
    static class CraftStart { static void Prefix() => EnsureAll(); }

    /// <summary>Любая выдача вещи по ссылке бандла: консоль, загрузка сохранения, награда торговца.</summary>
    [HarmonyPatch(typeof(GearItem), nameof(GearItem.InstantiateGearItem), new[] { typeof(AssetReference) })]
    static class Instantiate
    {
        static void Prefix(AssetReference __0) => EnsureForGuid(__0?.AssetGUID);
    }
}
