using System;
using System.Linq;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gear;
using Il2CppTLD.Trader;
using UnityEngine;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace Purgatory;

/// <summary>Обычный спальный мешок у торговца на ЧИСТИЛИЩЕ (решение STRELOK 2026-11-11): цена — один самодельный
/// пуховый спальник (сдаваемое не хуже 50 % — общее правило торговца), награда — обычный спальный мешок.
/// Обмен показывается не каждый контакт, а с шансом 10 % — как редкий товар у торговца.
/// Шанс бросается заново на каждой связи (и после перезагрузки), поэтому спальник можно «перекрутить»
/// так же, как ванильную выборку обменов.
/// Награда и цена созданы в коде, поэтому их данные, имя и иконка отдаются патчами, как у обмена фигурки.</summary>
static class TraderBedroll
{
    const string GainKey = "GEAR_BedRoll"; // обыкновенный спальный мешок
    const string TradeName = "CHI_BedrollTrade";
    const float OfferChance = 0.10f; // «как редкий»: 10 % на контакт, один бросок на контакт

    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;
    static bool tried;        // обмен собран целиком
    static bool warnedGuid;   // про пустой GUID предупреждаем один раз, а не каждый заход
    static float nextTry;     // следующий заход после неудачи: OnUpdate зовёт каждые 2 с
    static GearItemData gainData, priceData;
    static Texture2D gainIcon, priceIcon;
    static string priceName;
    static ExchangeItem price;
    static TradeExchangeData trade;
    static string priceGuid, gainGuid;

    /// <summary>Обмен живёт только в нашем режиме. Во время проверок торговца режим подменён на «Сталкера»,
    /// поэтому смотрим ещё и на подмену — иначе торговец счёл бы сдаваемое негодным.</summary>
    static bool InMode => Mode.IsCurrent || TraderStalkerStock.Swapped;

    /// <summary>После сборки спальника: один раз собрать обмен. Флаг «собрано» взводится только удачной сборкой:
    /// раньше он взводился до работы, поэтому исключение или пустой GUID оставляли обмен несобранным до перезапуска.</summary>
    public static void Process()
    {
        if (tried || Bedroll.Blueprint == null || Time.unscaledTime < nextTry) return;
        try { tried = Build(); }
        catch (Exception ex) { Log.Error("PUR торговец-спальник: " + ex); }
        if (!tried) nextTry = Time.unscaledTime + 10f; // повтор не раньше, чем через 10 с
    }

    /// <summary>Собрать обмен; <c>false</c> — данные ещё не готовы, попробуем позже.</summary>
    static bool Build()
    {
        var gainGo = Figurine.LoadGo(GainKey);
        var priceGo = Figurine.LoadGo(Bedroll.Key);
        if (gainGo == null || priceGo == null) return false; // каталог или вещи ещё не готовы
        var gainGi = gainGo.GetComponent<GearItem>();
        var priceGi = priceGo.GetComponent<GearItem>();
        if (gainGi?.m_GearItemData == null || priceGi?.m_GearItemData == null) return false;

        gainData = gainGi.m_GearItemData;
        gainIcon = gainGi.GetInventoryIconTexture();
        gainGuid = gainData.m_PrefabReference?.AssetGUID;
        priceData = priceGi.m_GearItemData;
        priceIcon = priceGi.GetInventoryIconTexture();
        priceGuid = Clothes.GuidOf(Bedroll.Key);
        if (string.IsNullOrEmpty(priceGuid))
        {
            if (!warnedGuid) { warnedGuid = true; Log.Warning("PUR торговец-спальник: в guids.txt нет " + Bedroll.Key); }
            return false; // файл мог ещё не разложиться: попробуем позже, но не шумим каждый заход
        }
        gainGuid ??= priceGuid; // награда-предмет в Addressables не нужна: данные отдаём патчем
        priceName = priceData.DisplayName;
        if (string.IsNullOrEmpty(priceName)) priceName = Figurine.Texts["CHI_BR_NAME"];

        price = new ExchangeItem
        {
            m_ExchangeItemType = ExchangeItemType.GearAmount,
            m_Amount = 1,
            m_GearItemData = new AssetReferenceGearItemData(priceGuid),
        };

        trade = new TradeExchangeData
        {
            m_TradeExchangeName = TradeName,
            m_GainedItem = new AssetReferenceGearItemData(gainGuid),
            m_GainedItemAmount = 1,
            m_MaxExchangeInSingleTrade = 1,
            m_IsSpecialRequest = false,
            m_Description = Figurine.Loc("CHI_BR_NAME"),
        };
        trade.m_ExchangeItems = new Il2CppList.List<ExchangeItem>();
        trade.m_ExchangeItems.Add(price);
        trade.m_CheapExchangeItems = trade.m_ExchangeItems;
        trade.m_UnlockedExchanges = new Il2CppList.List<AssetReferenceTradeExchange>();
        trade.m_UnlockedConversations = new Il2CppList.List<AssetReferenceTraderConversation>();

        Log.Msg($"PUR торговец-спальник: обмен готов, цена «{priceName}» ({(priceGuid)}), " +
                $"награда «{gainData.DisplayName}» ({gainData.name}), шанс {OfferChance * 100:0}% на контакт");
        return true;
    }

    static bool IsOurTrade(TradeExchangeData d) => d != null && trade != null && d.m_TradeExchangeName == TradeName;

    static bool IsOurPrice(ExchangeItem it) =>
        it != null && priceGuid != null && it.m_GearItemData != null && it.m_GearItemData.AssetGUID == priceGuid;

    /// <summary>Бросок один раз за кадр: прокрутка обменов и контакт идут в одном кадре — второй вызов берёт
    /// готовое решение, поэтому шанс за контакт равен OfferChance, а не сумме бросков. После загрузки контакт
    /// наступает в новом кадре — бросок заново, так спальник перекручивается перезагрузкой, как ванильная выборка.</summary>
    static int s_RollFrame = -1;
    static bool s_Chosen;

    static bool Decided(TraderManager tm)
    {
        if (s_RollFrame == Time.frameCount) return s_Chosen;
        try
        {
            var st = tm?.m_CurrentState;
            int aurora = st?.m_LastAuroraNum ?? 0;
            int contacts = st?.m_ContactsThisAurora ?? 0;
            s_Chosen = UnityEngine.Random.value < OfferChance;
            s_RollFrame = Time.frameCount;
            Log.Msg($"PUR торговец-спальник: бросок на контакт (аврора {aurora}, контактов {contacts}) — {(s_Chosen ? "есть" : "нет")}");
        }
        catch (Exception ex)
        {
            Log.Warning("PUR торговец-спальник: состояние торговца — " + ex.Message);
            s_Chosen = UnityEngine.Random.value < OfferChance;
            s_RollFrame = Time.frameCount;
        }
        return s_Chosen;
    }

    /// <summary>Список обменов, который видит игрок: добавляем свой редкий, если он выпал в этом контакте.</summary>
    [HarmonyPatch(typeof(TraderManager), nameof(TraderManager.GetAvailableTradeExchanges))]
    static class Offer
    {
        static void Postfix(TraderManager __instance, Il2CppList.List<TradeExchangeData> __result)
        {
            if (__result == null || trade == null || !InMode) return;
            foreach (var d in __result) if (IsOurTrade(d)) return;
            if (!s_Chosen) return; // решение принято броском у прокрутки/контакта, здесь не перебрасываем
            __result.Add(trade);
            Log.Msg("PUR торговец-спальник: предложен обычный спальный мешок (GetAvailableTradeExchanges)");
        }
    }

    /// <summary>Прокрутка торговца и контакт: игра держит предложенные обмены в состоянии торговца,
    /// и панель берёт их оттуда — добавляем свой прямо в этот список.</summary>
    [HarmonyPatch(typeof(TraderManager), nameof(TraderManager.RollExchanges))]
    static class AfterRoll
    {
        static void Postfix(TraderManager __instance)
        {
            OfferToState(__instance);
        }
    }

    [HarmonyPatch(typeof(TraderManager), nameof(TraderManager.ContactTrader))]
    static class Contact
    {
        static void Postfix(TraderManager __instance)
        {
            OfferToState(__instance);
        }
    }

    static void OfferToState(TraderManager tm)
    {
        if (!InMode || trade == null) return;
        var list = tm?.m_CurrentState?.m_AvailableExchangesThisAurora;
        if (list == null) return;
        foreach (var d in list) if (IsOurTrade(d)) return;
        if (!Decided(tm)) return;
        list.Add(trade);
        PurgatoryMod.Log.Msg($"PUR торговец-спальник: добавлен в предложенные, всего {list.Count}");
    }

    /// <summary>Обмен и его награда годятся только на ЧИСТИЛИЩЕ.</summary>
    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.IsValidInCurrentGamemode))]
    static class TradeValid
    {
        static bool Prefix(TradeExchangeData __instance, ref bool __result)
        {
            if (!IsOurTrade(__instance)) return true;
            __result = InMode;
            return false;
        }
    }

    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.IsGainedItemValidInCurrentGamemode))]
    static class GainedValid
    {
        static bool Prefix(TradeExchangeData __instance, ref bool __result)
        {
            if (!IsOurTrade(__instance)) return true;
            __result = InMode;
            return false;
        }
    }

    [HarmonyPatch(typeof(ExchangeItem), nameof(ExchangeItem.IsValidInCurrentGamemode))]
    static class PriceValid
    {
        static bool Prefix(ExchangeItem __instance, ref bool __result)
        {
            if (!IsOurPrice(__instance)) return true;
            __result = InMode;
            return false;
        }
    }

    /// <summary>Данные цены: игры в Addressables их не знают — отдаём свой GearItemData.</summary>
    [HarmonyPatch(typeof(ExchangeItem), "GetGearItemDataIfValid")]
    static class PriceDataPatch
    {
        static bool Prefix(ExchangeItem __instance, ref GearItemData __result)
        {
            if (!IsOurPrice(__instance)) return true;
            SyncPrice();
            if (priceData == null) return true;
            __result = priceData;
            return false;
        }
    }

    /// <summary>Имя и иконка цены: игра грузит их из Addressables мимо данных, поэтому отдаём сами.</summary>
    [HarmonyPatch(typeof(ExchangeItem), nameof(ExchangeItem.GetExchangeItemName))]
    static class PriceName
    {
        static bool Prefix(ExchangeItem __instance, ref string __result)
        {
            if (!IsOurPrice(__instance)) return true;
            SyncPrice();
            if (string.IsNullOrEmpty(priceName)) return true;
            __result = priceName;
            return false;
        }
    }

    [HarmonyPatch(typeof(ExchangeItem), nameof(ExchangeItem.GetExchangeItemIcon))]
    static class PriceIcon
    {
        static bool Prefix(ExchangeItem __instance, ref Texture2D __result)
        {
            if (!IsOurPrice(__instance)) return true;
            SyncPrice(); // бандл мог выгрузиться: данные и иконка берутся с достроенного префаба
            if (priceIcon == null) return true;
            __result = priceIcon;
            return false;
        }
    }

    /// <summary>Сдача: подходит только самодельный спальник и только не хуже 50 %. Порог игры сюда приходит
    /// не всегда (0 — «бери настройки торговца»), поэтому свой порог держим сами.</summary>
    [HarmonyPatch(typeof(ExchangeItem), nameof(ExchangeItem.IsMatchingType))]
    static class PriceMatch
    {
        static bool Prefix(ExchangeItem __instance, GearItem __0, float __1, ref bool __result)
        {
            if (!IsOurPrice(__instance)) return true;
            SyncPrice();
            if (priceData == null) return true;
            float condition = __0 == null ? -1f : __0.GetNormalizedCondition();
            LogMatch(condition, __1);
            float min = __1 > MinDepositCondition ? __1 : MinDepositCondition;
            __result = __0 != null && __0.m_GearItemData == priceData && condition >= min;
            return false;
        }
    }

    const float MinDepositCondition = 0.5f;
    static int s_LoggedMatches;

    /// <summary>Данные и иконка спальника живут на ассете бандла: после выгрузки берём с достроенного префаба,
    /// иначе сравнение данных в сделке не найдёт нашу вещь.</summary>
    static void SyncPrice()
    {
        if (priceData != null && priceIcon != null) return;
        var gi = Bedroll.Ensure();
        var d = gi?.m_GearItemData;
        if (d == null) return;
        priceData = d;
        priceIcon = gi.GetInventoryIconTexture();
        priceName = d.DisplayName;
        if (string.IsNullOrEmpty(priceName)) priceName = Figurine.Texts["CHI_BR_NAME"];
    }

    /// <summary>Награда — ванильный спальник: его данные тоже могут исчезнуть с выгрузкой ассетов.</summary>
    static void SyncGain()
    {
        if (gainData != null) return;
        var gi = Figurine.LoadGo(GainKey)?.GetComponent<GearItem>();
        var d = gi?.m_GearItemData;
        if (d == null) return;
        gainData = d;
        gainIcon = gi.GetInventoryIconTexture();
        gainGuid = d.m_PrefabReference?.AssetGUID ?? gainGuid;
        if (trade != null && !string.IsNullOrEmpty(gainGuid)) trade.m_GainedItem = new AssetReferenceGearItemData(gainGuid);
    }

    static void LogMatch(float condition, float threshold)
    {
        if (s_LoggedMatches++ >= 12) return;
        Log.Msg($"PUR BRTRADE сдача: состояние {condition:0.00}, порог от игры {threshold:0.00}, наш порог {MinDepositCondition:0.00}");
    }

    /// <summary>Поиск подходящего предмета в сделке — второй путь, которым ящик решает, что можно положить.</summary>
    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.FindExchangeItemMatch))]
    static class FindMatch
    {
        static bool Prefix(TradeExchangeData __instance, GearItem __0, float __1, ref ExchangeItem __result)
        {
            if (!IsOurTrade(__instance)) return true;
            SyncPrice();
            if (price == null || priceData == null) return true;
            float condition = __0 == null ? -1f : __0.GetNormalizedCondition();
            LogMatch(condition, __1);
            float min = __1 > MinDepositCondition ? __1 : MinDepositCondition;
            __result = __0 != null && __0.m_GearItemData == priceData && condition >= min ? price : null;
            return false;
        }
    }

    /// <summary>Награда — обычный спальник: его GearItemData тоже отдаём сами.</summary>
    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.GetGainedItemData))]
    static class GainedData
    {
        static bool Prefix(TradeExchangeData __instance, ref GearItemData __result)
        {
            if (!IsOurTrade(__instance)) return true;
            SyncGain();
            if (gainData == null) return true;
            __result = gainData;
            return false;
        }
    }

    [HarmonyPatch(typeof(TradeExchangeData), nameof(TradeExchangeData.GetGainedItemIcon))]
    static class GainedIcon
    {
        static bool Prefix(TradeExchangeData __instance, ref Texture2D __result)
        {
            if (!IsOurTrade(__instance)) return true;
            SyncGain();
            if (gainIcon == null) return true;
            __result = gainIcon;
            return false;
        }
    }

    /// <summary>Разведка: что видит игра в нашем обмене и как он выглядит в списке.</summary>
    public static void DiagDump()
    {
        if (trade == null || price == null) { Log.Msg("PUR BRTRADE: обмена нет"); return; }
        var prev = ExperienceModeManager.s_CurrentGameMode;
        try
        {
            Diag.SetMode(Mode.Ensure());
            try
            {
                Log.Msg($"PUR BRTRADE цена: «{price.GetExchangeItemName()}» {price.m_ExchangeItemType} {price.m_Amount}, " +
                        $"иконка={price.GetExchangeItemIcon()?.name}, строка «{price.GetFormattedString(1)}», годится={price.IsValidInCurrentGamemode()}");
            }
            catch (Exception ex) { Log.Msg("PUR BRTRADE цена не читается: " + ex.Message); }
            try
            {
                Log.Msg($"PUR BRTRADE награда: «{trade.GetGainedItemData()?.DisplayName}» ({trade.GetGainedItemData()?.name}), " +
                        $"иконка={trade.GetGainedItemIcon()?.name}, заголовок «{trade.BuildTradeExchangeHeader()}», " +
                        $"обмен={trade.IsValidInCurrentGamemode()}, награда={trade.IsGainedItemValidInCurrentGamemode()}");
            }
            catch (Exception ex) { Log.Msg("PUR BRTRADE награда не читается: " + ex.Message); }
            var tm = Resources.FindObjectsOfTypeAll<TraderManager>().FirstOrDefault();
            Log.Msg($"PUR BRTRADE шанс: {OfferChance * 100:0}% на контакт (бросается заново на каждой связи); " +
                    $"состояние торговца={(tm?.m_CurrentState == null ? "нет" : "есть")}");
            Diag.SetMode(Mode.Stalker);
            Log.Msg($"PUR BRTRADE Сталкер: цена годится={price.IsValidInCurrentGamemode()}, обмен годится={trade.IsValidInCurrentGamemode()}, " +
                    $"награда годится={trade.IsGainedItemValidInCurrentGamemode()}");
        }
        finally { Diag.SetMode(prev); }
    }
}

