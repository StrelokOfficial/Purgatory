using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gear;
using Il2CppTLD.Trader;
using UnityEngine;

namespace Purgatory;

/// <summary>Карточка чертежа фигурки: когда она попадает к игроку, открывается чертёж.
/// Сама карточка собирается в `FigurineItem.BuildCard`; здесь — только пути получения.</summary>
static partial class Figurine
{
    /// <summary>Карточка попала к игроку — открыть чертёж (как прочитанная записка). Три пути: обычное добавление
    /// в инвентарь, выдача из ящика торговца и InstantiateItemInPlayerInventory (так торговец отдаёт награду).
    /// Без второго и третьего сообщение появлялось только при загрузке: карточка приходила в рюкзак мимо AddGear,
    /// а AddGear срабатывал уже при восстановлении инвентаря из сохранения.</summary>
    [HarmonyPatch(typeof(Inventory), nameof(Inventory.AddGear))]
    static class CardPicked
    {
        static void Postfix(GearItem __0) => MaybeUnlock(__0, "AddGear");
    }

    /// <summary>Игрок забрал предмет из ящика торговца.</summary>
    [HarmonyPatch(typeof(ExchangeBox), nameof(ExchangeBox.RemoveItem))]
    static class CardFromBox
    {
        static void Postfix(GearItem __1) => MaybeUnlock(__1, "ящик торговца");
    }

    /// <summary>Игра выдала предмет прямо в рюкзак — этим торговец отдаёт награду.</summary>
    [HarmonyPatch]
    static class CardToInventory
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var m in AccessTools.GetDeclaredMethods(typeof(PlayerManager)))
                if (m.Name == "InstantiateItemInPlayerInventory" && m.ReturnType == typeof(GearItem))
                    yield return m;
        }

        static void Postfix(ref GearItem __result) => MaybeUnlock(__result, "в рюкзак");
    }

    /// <summary>Сторож: карточка создана — запоминаем её и ждём, пока она окажется в рюкзаке. Так ловятся все пути
    /// выдачи, включая тот, которым торговец кладёт награду мимо событий добавления (по логу — именно он).</summary>
    static readonly List<GearItem> s_Pending = new();
    /// <summary>Раньше этого времени открывать нельзя: панель уже закрылась, но HUD ещё дорисовывает закрытие
    /// и UnlockWithNotification молча глотает открытие (проверено 2026-11-12, 14:06:43).</summary>
    static float s_UnlockNotBefore;

    [HarmonyPatch(typeof(GearItem), "Awake")]
    static class CardCreated
    {
        static void Postfix(GearItem __instance)
        {
            if (__instance == null || !__instance.name.StartsWith(CardKey)) return;
            if (!s_Pending.Contains(__instance)) s_Pending.Add(__instance);
        }
    }

    /// <summary>Из OnUpdate раз в 2 с: карточка из списка уже в рюкзаке — открыть чертёж.</summary>
    internal static void WatchCard()
    {
        if (blueprint == null || s_Pending.Count == 0) return;
        try
        {
            if (Unlocked(BlueprintManager.Instance)) { s_Pending.Clear(); return; }
            for (int i = s_Pending.Count - 1; i >= 0; i--)
            {
                var gi = s_Pending[i];
                if (gi == null) { s_Pending.RemoveAt(i); continue; }
                if (!gi.m_InPlayerInventory) continue;
                // Снимаем с ожидания только когда открытие прошло: иначе при открытой панели карточка теряется.
                if (MaybeUnlock(gi, "в рюкзаке (сторож)")) s_Pending.RemoveAt(i);
            }
        }
        catch (Exception ex) { Log.Warning("PUR фигурка: сторож карточки — " + ex.Message); }
    }

    /// <summary>Открыта ли панель. Пока оверлей активен, UnlockWithNotification чертёж не открывает и сообщения
    /// не шлёт (проверено логом 2026-11-12: при панели торговца событие GearMessage не приходит, список пуст,
    /// при закрытой — открывает и печатает). Поэтому открытие откладываем до закрытия панели.</summary>
    static bool OverlayActive()
    {
        try
        {
            return InterfaceManager.IsOverlayActiveCached();
        }
        catch { return false; }
    }

    /// <summary>Открыть чертёж, если карточка наша и чертёж ещё заперт. Возвращает true, когда с ожиданием
    /// покончено (открыт или не наша карточка); false — открытие отложено (панель/нет менеджера), повторить позже.</summary>
    static bool MaybeUnlock(GearItem gi, string path)
    {
        if (gi == null) return true;
        if (blueprint == null) return false;
        if (!gi.name.StartsWith(CardKey)) return true;
        var mgr = BlueprintManager.Instance;
        if (mgr == null) return false;
        if (Unlocked(mgr)) return true;
        if (OverlayActive())
        {
            s_UnlockNotBefore = Time.unscaledTime + 2f;
            if (path != "в рюкзаке (сторож)") Log.Msg($"PUR фигурка: карточка получена при открытой панели ({path}) — открою после закрытия");
            return false;
        }
        if (Time.unscaledTime < s_UnlockNotBefore) return false;
        mgr.UnlockWithNotification(blueprint);
        // Список не правим сами: иначе неудача игры прячется, а после перезагрузки чертёж снова заперт.
        bool opened = Unlocked(mgr);
        if (opened) Log.Msg($"PUR фигурка: чертёж открыт карточкой ({path}); в списке {mgr.m_UnlockedBlueprints.Count}");
        else Log.Msg($"PUR фигурка: игра не открыла чертёж ({path}) — {LockState()}");
        return opened;
    }

    /// <summary>Состояние запертости чертежа — для лога, почему игра промолчала.</summary>
    static string LockState()
    {
        try { return $"m_Locked={blueprint.m_Locked} Locked={blueprint.Locked} IsLocked={blueprint.IsLocked(false)} dis={blueprint.ShouldDisableForCurrentMode()}"; }
        catch (Exception ex) { return "состояние ошибка " + ex.GetType().Name; }
    }
}
