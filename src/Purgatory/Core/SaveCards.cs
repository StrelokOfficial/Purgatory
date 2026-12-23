using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace Purgatory;

/// <summary>
/// Своя карточка сложности в меню загрузки (`Panel_ChooseSandbox`).
///
/// Как игра обходится с карточками (разведка и объяснение STRELOK 06.12): карточка принадлежит
/// сложности; другое сохранение той же сложности карточку не меняет и анимации не даёт, а сохранение
/// другой сложности меняет карточку и играет появление. Карточек у игры фиксировано 6 (по ванильным
/// сложностям и Custom), поэтому забег на ЧИСТИЛИЩЕ садился на карточку «Незваного гостя» и считался
/// им же — ни свой картинки, ни появления.
///
/// Правка: в список пунктов меню добавляется своя карточка — клон «Незваного гостя» (наша сложность
/// сделана на его основе) с нашим конфигом и своей картинкой. Дальше всё штатное: игра видит отдельную
/// сложность, ставит её на своё место и играет её появление.
/// </summary>
static class SaveCards
{
    /// <summary>Индекс пункта-донора в списке: «Незваный гость».</summary>
    const int DonorIndex = 3;

    internal static void AddCard(Panel_ChooseSandbox panel)
    {
        var list = panel == null ? null : panel.m_AnimMenuItems;
        if (list == null || list.Count <= DonorIndex) return;

        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i] == null ? null : list[i].m_SandboxConfig;
            if (c != null && c.name == Mode.ConfigName) return; // уже добавлена
        }

        var donor = list[DonorIndex];
        var donorDisplay = donor == null ? null : donor.m_Display;
        if (donorDisplay == null) return;

        var cfg = Mode.Config;
        if (cfg == null)
        {
            var ensured = Mode.Ensure();
            cfg = ensured == null ? null : ensured.TryCast<Il2CppTLD.Gameplay.SandboxConfig>();
        }
        if (cfg == null) { PurgatoryMod.Log.Warning("PUR сохранения: конфиг режима не готов"); return; }

        var clone = UnityEngine.Object.Instantiate(donorDisplay, donorDisplay.transform.parent);
        clone.name = Mode.ConfigName;
        clone.SetActive(false);

        var item = new Panel_ChooseSandbox.AnimMenuItems();
        item.m_SandboxConfig = cfg;
        item.m_Display = clone;
        item.m_PlayOnSelect = donor.m_PlayOnSelect;
        item.m_PlayOnDeselect = donor.m_PlayOnDeselect;
        list.Add(item);

        CardAnim.ApplyArt(clone);
        PurgatoryMod.Log.Msg($"PUR сохранения: своя карточка «{Mode.ConfigName}» добавлена, пунктов {list.Count}");
    }

    static float s_Start = -1f;
    static float s_OutStart = -1f;
    static bool s_WasActive;

    /// <summary>Появление и уход нашей карточки: игра играет клип по пути `Interloper/…`, а у клона другое
    /// имя, поэтому его она не видит — ведём позу сами по цифрам замера (`CardAnim.PoseIn` / `PoseOut`).</summary>
    internal static void Tick(Panel_ChooseSandbox panel)
    {
        var display = FindOurs(panel);
        if (display == null) return;

        var list = panel.m_AnimMenuItems;
        int myIdx = -1;
        if (list != null)
            for (int i = 0; i < list.Count; i++)
                if (list[i]?.m_Display == display) { myIdx = i; break; }

        // Уход начинаем в момент клика по другому пункту: игра гасит карточку позже,
        // и если ждать её, затухание налезает на появление новой (STRELOK, 06.12).
        int target = -1;
        try { target = panel.m_TargetAnimIndex; } catch { }
        bool leaving = target >= 0 && myIdx >= 0 && target != myIdx;

        if (s_OutStart > 0f)
        {
            float ot = Time.unscaledTime - s_OutStart;
            if (ot < 0.5f)
            {
                if (!display.activeSelf) display.SetActive(true);
                CardAnim.PoseOut(display, ot);
            }
            else
            {
                display.SetActive(false);
                s_OutStart = -1f;
                s_Start = -1f;
                s_WasActive = false;   // иначе уход запускался заново каждый кадр
            }
            return;
        }

        if (display.activeSelf && !leaving)
        {
            if (!s_WasActive || s_Start < 0f) s_Start = Time.unscaledTime;
            s_WasActive = true;
            float dt = Time.unscaledTime - s_Start;
            CardAnim.PoseIn(display, dt < 0.77f ? dt : 0.77f);
            return;
        }

        if (display.activeSelf && leaving && s_WasActive) s_OutStart = Time.unscaledTime;
        else if (!display.activeSelf && s_WasActive) { s_WasActive = false; s_Start = -1f; }
        else if (s_WasActive)
        {
            s_WasActive = false;
            s_OutStart = Time.unscaledTime;
        }
    }

    static GameObject FindOurs(Panel_ChooseSandbox panel)
    {
        var list = panel == null ? null : panel.m_AnimMenuItems;
        if (list == null) return null;
        for (int i = 0; i < list.Count; i++)
        {
            var it = list[i];
            var cfg = it == null ? null : it.m_SandboxConfig;
            var d = it == null ? null : it.m_Display;
            if (d == null || cfg == null || cfg.name != Mode.ConfigName) continue;
            return d;
        }
        return null;
    }
}

/// <summary>Список карточек меню загрузки собирается в `ConfigureMenu` — добавляем свою до настройки.</summary>
[HarmonyPatch(typeof(Panel_ChooseSandbox), nameof(Panel_ChooseSandbox.ConfigureMenu))]
static class SaveCardsConfigure
{
    static void Prefix(Panel_ChooseSandbox __instance)
    {
        try { SaveCards.AddCard(__instance); }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR сохранения: карточка не добавлена — " + ex.Message); }
    }
}

/// <summary>Позу нашей карточки в меню загрузки держим каждый кадр: игра свой клип к клону не привязывает.</summary>
[HarmonyPatch(typeof(Panel_ChooseSandbox), "Update")]
static class SaveCardsUpdate
{
    static void Postfix(Panel_ChooseSandbox __instance)
    {
        try { SaveCards.Tick(__instance); }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR сохранения: поза — " + ex.Message); }
    }
}
