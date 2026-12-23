using HarmonyLib;
using Il2CppTLD.Gear;
using Il2CppTLD.Trader;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace Purgatory;

/// <summary>Обмен фигурки у торговца: своя цена и своя награда (карточка). Часть класса `Figurine`.</summary>
static partial class Figurine
{
    /// <summary>Обмен: цена — ванильная позиция «сырое мясо или рыба, 2 кг», награда — наша карточка.</summary>
    static void BuildTrade()
    {
        // Обмен уже собран: повторная сборка (мод пробует `BuildAll` до 5 раз) не должна плодить копии —
        // список торговца держит тот же объект по имени, и вторая копия осталась бы в нём сиротой.
        if (trade != null) return;
        var tm = Resources.FindObjectsOfTypeAll<TraderManager>().FirstOrDefault();
        if (Resources.FindObjectsOfTypeAll<TradeExchange>().Length == 0 && tm?.m_TradeExchangeLabel != null)
            Addressables.LoadAssetsAsync<TradeExchange>((Il2CppSystem.Object)(Il2CppSystem.String)tm.m_TradeExchangeLabel.labelString, null).WaitForCompletion();
        TradeExchangeData src = null;
        ExchangeItem price = null;
        foreach (var ex in Resources.FindObjectsOfTypeAll<TradeExchange>())
            foreach (var d in ex.m_PossibleExchanges)
                foreach (var it in d.m_ExchangeItems)
                    if (price == null && !d.m_IsSpecialRequest && it?.m_ItemCategory?.AssetGUID == RawAnimalCategoryGuid) { src = d; price = it; }
        if (price == null) { Log.Warning("PUR фигурка: нет ванильной цены «сырое мясо/рыба» — обмена не будет"); return; }
        trade = new TradeExchangeData();
        Copy(src, trade);
        trade.m_TradeExchangeName = TradeName;
        trade.m_GainedItem = new AssetReferenceGearItemData(CardGuid);
        trade.m_GainedItemAmount = 1;
        trade.m_MaxExchangeInSingleTrade = 1;
        trade.m_IsSpecialRequest = false;
        trade.m_Description = Loc("CHI_FIGCARD_NAME");
        trade.m_UnlockedExchanges = new Il2CppList.List<AssetReferenceTradeExchange>();
        trade.m_ExchangeItems = new Il2CppList.List<ExchangeItem>();
        trade.m_ExchangeItems.Add(price);
        trade.m_CheapExchangeItems = trade.m_ExchangeItems;
        trade.m_CachedTradeExchangeHeader = null;
        trade.m_CachedBaseItemCount = 0;

        Log.Msg($"PUR фигурка: цена взята из обмена {src.m_TradeExchangeName}: {price.m_ExchangeItemType} {price.m_Amount}");
    }

    static bool IsOurTrade(TradeExchangeData d) => d != null && d.m_TradeExchangeName == TradeName;

    /// <summary>На ЧИСТИЛИЩЕ торговец всегда предлагает чертёж, пока тот не открыт.</summary>
    [HarmonyPatch(typeof(TraderManager), nameof(TraderManager.GetAvailableTradeExchanges))]
    static class Offer
    {
        static void Postfix(Il2CppList.List<TradeExchangeData> __result)
        {
            if (__result == null || trade == null || !OnOurMode) return;
            if (Unlocked(BlueprintManager.Instance)) return;
            foreach (var d in __result) if (IsOurTrade(d)) return;
            __result.Add(trade);
        }
    }

    /// <summary>Панель торговца берёт обмены из состояния (`m_AvailableExchangesThisAurora`), а не только из
    /// `GetAvailableTradeExchanges` (проверено на спальнике). Добавляем карточку туда же, иначе строка есть,
    /// а иконка и стоимость в панели читаются от соседнего обмена.</summary>
    [HarmonyPatch(typeof(TraderManager), nameof(TraderManager.RollExchanges))]
    static class CardAfterRoll
    {
        static void Postfix(TraderManager __instance) => OfferToState(__instance);
    }

    [HarmonyPatch(typeof(TraderManager), nameof(TraderManager.ContactTrader))]
    static class CardContact
    {
        static void Postfix(TraderManager __instance) => OfferToState(__instance);
    }

    static void OfferToState(TraderManager tm)
    {
        if (trade == null || !OnOurMode || Unlocked(BlueprintManager.Instance)) return;
        var list = tm?.m_CurrentState?.m_AvailableExchangesThisAurora;
        if (list == null) return;
        foreach (var d in list) if (IsOurTrade(d)) return;
        list.Add(trade);
        Log.Msg($"PUR фигурка: обмен добавлен в состояние торговца, всего {list.Count}");
    }

    // Награда — GearItemData, созданная в коде: Addressables её не знает, отдаём сами.
    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.GetGainedItemData))]
    static class Gained
    {
        static bool Prefix(TradeExchangeData __instance, ref GearItemData __result)
        {
            if (!IsOurTrade(__instance)) return true;
            if (MakeCardData() == null) return true; // данные могли выгрузиться — пересоздаём, иначе строка пустеет
            EnsureCardPrefab(); // бандл мог перезагрузиться: без GearItem на префабе игра награду не создаст
            __result = cardData;
            return false;
        }
    }

    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.GetGainedItemIcon))]
    static class GainedIcon
    {
        static bool Prefix(TradeExchangeData __instance, ref Texture2D __result)
        {
            if (!IsOurTrade(__instance)) return true;
            EnsureCardPrefab(); // текстура могла выгрузиться с бандлом
            if (cardIcon == null) return true;
            __result = cardIcon;
            return false;
        }
    }
}
