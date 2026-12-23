using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gameplay;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace Purgatory;

static class Diag
{
    /// <summary>Настоящее переключение режима (как при старте забега), чтобы проверки торговца видели тип сложности.</summary>
    internal static void SetMode(GameModeConfig c)
    {
        var mgr = ExperienceModeManager.Instance;
        if (mgr != null && c != null) mgr.SetGameModeConfig(c);
        ExperienceModeManager.s_CurrentGameMode = c;
    }

    internal static UnityEngine.Object LoadAny(Il2CppSystem.Object key) =>
        UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<UnityEngine.Object>(key).WaitForCompletion();

    static readonly HashSet<string> s_CatchLogged = new();

    /// <summary>Ошибка разведки — в лог один раз на ключ, чтобы не засорять его повторами.</summary>
    static void WarnOnce(string key, Exception ex)
    {
        if (s_CatchLogged.Add(key)) PurgatoryMod.Log.Warning($"PUR разведка: {key}: {ex.Message}");
    }

    /// <summary>Разведка: что прибой может вынести — таблицы мелочи и таблицы контейнеров крупных предметов.</summary>
    static void BeachLoot()
    {
        var log = PurgatoryMod.Log;
        // На время разведки — наш режим, чтобы спросить таблицу «отключено ли для режима».
        var prevMode = ExperienceModeManager.s_CurrentGameMode;
        ExperienceModeManager.s_CurrentGameMode = Mode.Ensure();
        try
        {
            foreach (var t in new[] { "LootTableTideLine", "LootTableTideLineBlizzard" })
                DumpTable(LoadAny((Il2CppSystem.String)$"Assets/ScriptableObjects/LootTables/{t}.asset")?.TryCast<LootTableData>(), "россыпью " + t);

            var big = LoadAny((Il2CppSystem.String)"Assets/ScriptableObjects/LootTables/BigItemTables/BeachcombingBigItemTableData1.asset")?.TryCast<BeachcombingBigItemTableData>();
            log.Msg($"PUR LOOT крупные: таблица {(big == null ? "не загружена" : big.name + ", записей " + big.m_BaseEntries?.Count)}");
            if (big?.m_BaseEntries == null) return;
            var seen = new HashSet<string>();
            foreach (var e in big.m_BaseEntries)
            {
                var go = e?.m_Item == null ? null : UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(e.m_Item.RuntimeKey).WaitForCompletion();
                if (go == null) { log.Msg("PUR LOOT крупный: не загружен"); continue; }
                var boxes = go.GetComponentsInChildren<Container>(true);
                log.Msg($"PUR LOOT крупный {go.name} вес={e.m_Weight} контейнеров={boxes.Length}");
                foreach (var c in boxes)
                {
                    log.Msg($"PUR LOOT   контейнер {c.name}: таблица={c.m_LootTableData?.name} закрытый={c.m_LockedLootTableData?.name} старая={c.m_LootTablePrefab?.name} шанс={c.m_SpawnChance} труп={c.m_IsCorpse}");
                    foreach (var tb in new[] { c.m_LootTableData, c.m_LockedLootTableData })
                        if (tb != null && seen.Add(tb.name)) DumpTable(tb, "контейнер " + tb.name);
                }
            }
        }
        finally { ExperienceModeManager.s_CurrentGameMode = prevMode; }
    }

    /// <summary>Пометки «нет на режиме» на заготовке: по типу режима и по меткам режима. Не зависит от текущего режима.</summary>
    static string ModeMarks(GameObject go)
    {
        var parts = new List<string>();
        foreach (var d in go.GetComponentsInChildren<DisableObjectForXPMode>())
            if (d.m_XPModesToDisable != null) { var l = new List<string>(); foreach (var m in d.m_XPModesToDisable) l.Add(m.ToString()); parts.Add("НЕТ на " + string.Join(",", l)); }
        foreach (var d in go.GetComponentsInChildren<EnableObjectForXPMode>())
            if (d.m_XPModesToEnable != null) { var l = new List<string>(); foreach (var m in d.m_XPModesToEnable) l.Add(m.ToString()); parts.Add("ТОЛЬКО на " + string.Join(",", l)); }
        foreach (var d in go.GetComponentsInChildren<DisableObjectForGameMode>())
            if (d.m_DisableIfAnyActive != null) { var l = new List<string>(); foreach (var m in d.m_DisableIfAnyActive) l.Add(m?.ToString()); parts.Add("НЕТ при метках " + string.Join(",", l)); }
        foreach (var d in go.GetComponentsInChildren<EnableObjectForGameMode>())
            if (d.m_EnableIfAnyActive != null) { var l = new List<string>(); foreach (var m in d.m_EnableIfAnyActive) l.Add(m?.ToString()); parts.Add("ТОЛЬКО при метках " + string.Join(",", l)); }
        return parts.Count == 0 ? "" : "|" + string.Join("; ", parts);
    }

    /// <summary>Загруженные префабы таблиц: одна и та же вещь стоит в десятках таблиц, грузить её каждый раз незачем.</summary>
    static readonly Dictionary<string, GameObject> s_Prefabs = new(StringComparer.Ordinal);

    internal static void ClearPrefabCache() => s_Prefabs.Clear();

    /// <summary>Таблица лута целиком: тип, имя префаба, название, вес. Пометка «ЗАПРЕТ» — вещь из списка `NoSpawn`.</summary>
    internal static void DumpTable(LootTableData t, string what)
    {
        var log = PurgatoryMod.Log;
        if (t == null) { log.Msg($"PUR LOOT {what}: не загружена"); return; }
        var list = t.m_BaseEntries;
        log.Msg($"PUR LOOT таблица {what}: записей {list?.Count}");
        if (list == null) return;
        foreach (var e in list)
        {
            if (e?.m_Item == null) continue;
            GameObject go = null;
            var guid = e.m_Item.AssetGUID ?? "";
            if (guid.Length == 0 || !s_Prefabs.TryGetValue(guid, out go))
            {
                try { go = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(e.m_Item.RuntimeKey).WaitForCompletion(); }
                catch (Exception ex) { WarnOnce("таблица " + (e.m_Item.AssetGUID ?? "?"), ex); }
                if (guid.Length > 0) s_Prefabs[guid] = go;
            }
            if (go == null) { log.Msg($"PUR LOOT   ? вес={e.m_Weight}"); continue; }
            var gi = go.GetComponent<GearItem>();
            string kind = go.GetComponent<FoodItem>() != null ? "ЕДА" : go.GetComponent<FirstAidItem>() != null ? "ЛЕКАРСТВО" : "прочее";
            log.Msg($"PUR LOOT   {kind}|{go.name}|{gi?.GetDisplayNameWithoutConditionForInventoryInterfaces()}|вес={e.m_Weight}{(NoSpawn.IsBanned(go.name) ? "|ЗАПРЕТ" : "")}{ModeMarks(go)}");
        }
    }

    /// <summary>Разведка торговца (2026-11-05): настройки по сложностям (ExperienceMode.m_TraderTunables) и все обмены —
    /// что он выдаёт и что из этого доступно на каждой сложности (ExchangeItem.IsValidInCurrentGamemode).</summary>
    static void Trader()
    {
        var log = PurgatoryMod.Log;
        var modes = new[] { "Pilgrim", "Voyageur", "Stalker", "Interloper", "Misery", Mode.ConfigName };
        DumpTunables(modes);

        var tm = Resources.FindObjectsOfTypeAll<Il2CppTLD.Trader.TraderManager>().FirstOrDefault();
        log.Msg($"PUR TRADER менеджер: {(tm == null ? "нет в меню" : "есть, метка обменов " + tm.m_TradeExchangeLabel?.labelString)}");
        if (tm != null) DumpManager(tm);
        var all = Resources.FindObjectsOfTypeAll<Il2CppTLD.Trader.TradeExchange>();
        if (all.Length == 0 && tm?.m_TradeExchangeLabel != null)
        {
            UnityEngine.AddressableAssets.Addressables.LoadAssetsAsync<Il2CppTLD.Trader.TradeExchange>((Il2CppSystem.Object)(Il2CppSystem.String)tm.m_TradeExchangeLabel.labelString, null).WaitForCompletion();
            all = Resources.FindObjectsOfTypeAll<Il2CppTLD.Trader.TradeExchange>();
        }
        log.Msg($"PUR TRADER обменов (наборов): {all.Length}");
        var prev = ExperienceModeManager.s_CurrentGameMode;
        try
        {
            foreach (var ex in all)
            {
                if (ex?.m_PossibleExchanges == null) continue;
                DumpExchange(ex, modes);
            }
        }
        finally { SetMode(prev); }
        log.Msg($"PUR TRADER подмена на «Сталкер»: вызовов проверок {TraderStalkerStock.Calls}");
    }

    /// <summary>Настройки торговца по сложностям.</summary>
    static void DumpTunables(string[] modes)
    {
        var log = PurgatoryMod.Log;
        foreach (var n in modes)
        {
            var xp = ExperienceModeManager.GetGameModeFromName(n)?.m_XPMode;
            if (xp == null) { log.Msg($"PUR TRADER {n}: режима нет"); continue; }
            var t = xp.m_TraderTunables;
            // 09.12: после перегенерации Il2CppAssemblies (запуск игры 00:16) у TraderTunables больше нет
            // m_MinExchangeItemCondition — поле живёт в TradeExchangeData; из строки разведки убрано, остальное как было.
            log.Msg($"PUR TRADER {n}: дней до появления={t.m_DaysBeforeAvailable}, часов недоступен после сделки={t.m_HoursUnavailableAfterCompletedTrade}, " +
                    $"обменов обычных/редких/очень редких={t.m_CommonExchangesDrawn}/{t.m_RareExchangesDrawn}/{t.m_ExtraRareExchangesDrawn}, " +
                    $"состояние награды={t.m_RewardStartCondition}, " +
                    $"доверие за сделку/частичную/отмену/повтор={t.m_TradeTrustGained}/{t.m_PartialTradeTrustGained}/{t.m_CancelTradeTrustLost}/{t.m_RepeatedContactPenaltyTrustLost}");
        }
    }

    /// <summary>Менеджер торговца: доверие и пороги обменов, разговоров, улучшений.</summary>
    static void DumpManager(Il2CppTLD.Trader.TraderManager tm)
    {
        var log = PurgatoryMod.Log;
        log.Msg($"PUR TRADER доверие: от {tm.m_MinTrustLevel} до {tm.m_MaxTrustLevel}, обменов в одной сделке {tm.m_MaxExchangesInTrade}");
        string Name(UnityEngine.AddressableAssets.AssetReference r)
        {
            if (r == null) return "—";
            try { return LoadAny(r.RuntimeKey)?.name ?? r.AssetGUID; } catch { return r.AssetGUID; }
        }
        try { foreach (var u in tm.m_TradeExchangeUnlocks) log.Msg($"PUR TRADER порог {u.TrustThreshold}: обмен {Name(u.Unlock)}"); } catch (Exception ex) { log.Msg("PUR TRADER пороги обменов: " + ex.Message); }
        try { foreach (var u in tm.m_ConversationUnlocks) log.Msg($"PUR TRADER порог {u.TrustThreshold}: разговор {Name(u.Unlock)}"); } catch (Exception ex) { log.Msg("PUR TRADER пороги разговоров: " + ex.Message); }
        try { foreach (var u in tm.m_TraderImprovementUnlocks) log.Msg($"PUR TRADER порог {u.TrustThreshold}: улучшение {u.Unlock}"); } catch (Exception ex) { log.Msg("PUR TRADER пороги улучшений: " + ex.Message); }
    }

    /// <summary>Один набор обменов: награда, выключатель по режимам, цена, доступность, категории, цепочка.</summary>
    static void DumpExchange(Il2CppTLD.Trader.TradeExchange ex, string[] modes)
    {
        var log = PurgatoryMod.Log;
        var prev = ExperienceModeManager.s_CurrentGameMode;
        foreach (var d in ex.m_PossibleExchanges)
        {
            if (d == null) continue;
            string gained = "?";
            try
            {
                var gid = d.m_GainedItem == null ? null : LoadAny(d.m_GainedItem.RuntimeKey)?.TryCast<Il2CppTLD.Gear.GearItemData>();
                GameObject prefab = null;
                if (gid?.m_PrefabReference != null)
                    prefab = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(gid.m_PrefabReference.RuntimeKey).WaitForCompletion();
                var gi = prefab?.GetComponent<GearItem>();
                gained = prefab == null ? (gid?.name ?? "—") : prefab.name + (gi == null ? "" : " «" + gi.DisplayName + "»");
            }
            catch (Exception err) { WarnOnce("награда " + (d.m_GainedItem?.AssetGUID ?? "?"), err); }
            // Выключатель префаба награды по сложностям (DisableObjectForXPMode) — им игра режет ассортимент?
            try
            {
                var gid = d.m_GainedItem == null ? null : LoadAny(d.m_GainedItem.RuntimeKey)?.TryCast<Il2CppTLD.Gear.GearItemData>();
                if (gid?.m_PrefabReference != null)
                {
                    var go = UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(gid.m_PrefabReference.RuntimeKey).WaitForCompletion();
                    var dis = go == null ? null : go.GetComponent<DisableObjectForXPMode>();
                    var ms = new List<string>();
                    if (dis?.m_XPModesToDisable != null) foreach (var m in dis.m_XPModesToDisable) ms.Add(m.ToString());
                    log.Msg($"PUR TRADER выключатель {gained}: префаб {(go == null ? "нет" : go.name)}, выкл. на [{string.Join(",", ms)}]");
                }
            }
            catch (Exception e4) { log.Msg($"PUR TRADER выключатель {gained}: ошибка {e4.Message}"); }
            var cost = new List<string>();
            if (d.m_ExchangeItems != null)
                foreach (var it in d.m_ExchangeItems)
                {
                    if (it == null) continue;
                    string nm; try { nm = it.GetExchangeItemName(); } catch { nm = it.m_ExchangeItemType.ToString(); }
                    cost.Add($"{nm} {it.m_ExchangeItemType} {it.m_Amount}");
                }
            var valid = new List<string>();
            foreach (var n in modes)
            {
                var c = ExperienceModeManager.GetGameModeFromName(n);
                if (c == null) continue;
                SetMode(c);
                bool ok = true;
                try { if (d.m_ExchangeItems != null) foreach (var it in d.m_ExchangeItems) if (it != null && !it.IsValidInCurrentGamemode()) ok = false; } catch { ok = false; }
                string g; try { g = d.IsGainedItemValidInCurrentGamemode() ? "" : "-награда"; } catch { g = "-награда?"; }
                string w; try { w = d.IsValidInCurrentGamemode() ? "" : "-обмен"; } catch { w = "-обмен?"; }
                if (ok || g != "" || w != "") valid.Add(n + (ok ? "" : "-цена") + g + w);
            }
            SetMode(prev);
            log.Msg($"PUR TRADER обмен {ex.name} [{ex.m_Flags}] {d.m_TradeExchangeName}: даёт {gained} ×{d.m_GainedItemAmount}, особый={d.m_IsSpecialRequest}, " +
                    $"за {string.Join("; ", cost)} | доступен: {string.Join(",", valid)}");
            DumpCategories(ex, d);
            DumpChain(ex, d, gained);
        }
    }

    /// <summary>Категории особых просьб («Найденные предметы») — какие вещи в них входят.</summary>
    static void DumpCategories(Il2CppTLD.Trader.TradeExchange ex, Il2CppTLD.Trader.TradeExchangeData d)
    {
        var log = PurgatoryMod.Log;
        // Категории особых просьб («Найденные предметы») — какие вещи в них входят (предметы заданий торговца).
        if (d.m_IsSpecialRequest || ex.name.StartsWith("SpecialRequest"))
            foreach (var it in d.m_ExchangeItems)
            {
                if (it == null || it.m_ItemCategory == null) continue;
                try
                {
                    var cat = LoadAny(it.m_ItemCategory.RuntimeKey)?.TryCast<Il2CppTLD.Trader.ExchangeItemCategory>();
                    var names = new List<string>();
                    if (cat?.m_AllowedItems != null) foreach (var r in cat.m_AllowedItems) names.Add(r == null ? "—" : LoadAny(r.RuntimeKey)?.name ?? r.AssetGUID);
                    log.Msg($"PUR TRADER категория {ex.name}: {cat?.name} = {string.Join(", ", names)}");
                }
                catch (Exception e3) { log.Msg($"PUR TRADER категория {ex.name}: ошибка {e3.Message}"); }
            }
    }

    /// <summary>Что открывает выполнение обмена (обмены и разговоры).</summary>
    static void DumpChain(Il2CppTLD.Trader.TradeExchange ex, Il2CppTLD.Trader.TradeExchangeData d, string gained)
    {
        var log = PurgatoryMod.Log;
        // Цепочка: что открывает выполнение этого обмена (обмены и разговоры).
        var opens = new List<string>();
        try { if (d.m_UnlockedExchanges != null) foreach (var r in d.m_UnlockedExchanges) opens.Add("обмен " + (r == null ? "—" : LoadAny(r.RuntimeKey)?.name ?? r.AssetGUID)); } catch (Exception e2) { opens.Add("ошибка " + e2.Message); }
        try { if (d.m_UnlockedConversations != null) foreach (var r in d.m_UnlockedConversations) opens.Add("разговор " + (r == null ? "—" : LoadAny(r.RuntimeKey)?.name ?? r.AssetGUID)); } catch (Exception e2) { opens.Add("ошибка " + e2.Message); }
        if (opens.Count > 0) log.Msg($"PUR TRADER цепочка {ex.name}/{d.m_TradeExchangeName} ({gained}) открывает: {string.Join("; ", opens)}");
    }

    public static void Run()
    {
        var log = PurgatoryMod.Log;
        foreach (var n in new[] { "Stalker", "Interloper", "Misery", Mode.ConfigName })
        {
            var c = ExperienceModeManager.GetGameModeFromName(n);
            var l = new List<string>();
            if (c?.m_ActiveTags != null) foreach (var t in c.m_ActiveTags) l.Add(t is null ? "null" : t.m_Tag.ToString());
            log.Msg($"PUR метки {n}: {(c == null ? "конфиг не найден" : string.Join(", ", l))}");
        }
        try { Figurine.DiagCheck(); } catch (Exception ex) { log.Warning("PUR FIGCHECK: " + ex); }
        try { WorldClothing.DiagCheck(); } catch (Exception ex) { log.Warning("PUR KEEP: " + ex); }
        try { Underwear.DiagCheck(); } catch (Exception ex) { log.Warning("PUR UWCHECK: " + ex); }
        try { Bedroll.DiagIcons(); } catch (Exception ex) { log.Warning("PUR ICON: " + ex); }
        try { Trader(); } catch (Exception ex) { log.Warning("PUR TRADER: " + ex); }
        try { TraderBedroll.DiagDump(); } catch (Exception ex) { log.Warning("PUR BRTRADE: " + ex); }
        try { DiagCollision.Dump("GEAR_Mittens", "GEAR_FleeceMittens", "GEAR_ImprovisedInsulatedMittens"); } catch (Exception ex) { log.Warning("PUR DROP: " + ex); }
        try { DiagLoot.Run(); } catch (Exception ex) { log.Warning("PUR LOOT: " + ex); }
        try { DiagStats.Run(); } catch (Exception ex) { log.Warning("PUR STATS: " + ex); }
    }
}
