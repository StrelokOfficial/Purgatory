using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace Purgatory;

/// <summary>Тексты карточки в меню «Выберите опыт»: справа пункты и имя, слева вступление. Игра ставит свои ключи
/// из префаба и переписывает подписи, поэтому ключи доводим каждый кадр (см. `MenuTextsUpdate`).</summary>
static class MenuTexts
{
    const string BulletsPrefix = "Label_Bullets";
    const string NamePrefix = "Label_Name";
    const string LeftNode = "DescriptionLabel";

    static float s_Next;
    static float s_ActiveSince;
    static int s_Refixed;
    static bool s_Logged;

    /// <summary>Ключи локализации подписей нашей карточки — звать до первого показа карточки.</summary>
    internal static bool ApplyToCard(GameObject display)
    {
        if (display == null) return false;
        try
        {
            bool changed = false;
            changed |= Rekey(display.transform, BulletsPrefix, Mode.BulletsKey, Mode.BulletsText);
            changed |= Rekey(display.transform, NamePrefix, Mode.NameKey, LocTable.Get(Mode.NameKey) ?? "ЧИСТИЛИЩЕ");
            return changed;
        }
        catch (System.Exception ex)
        {
            PurgatoryMod.Log.Warning("PUR тексты карточки: " + ex.Message);
            return false;
        }
    }

    internal static void Apply(Panel_SelectExperience panel)
    {
        if (panel == null) return;
        if (Time.unscaledTime < s_Next) return;
        s_Next = Time.unscaledTime + 0.25f;
        try
        {
            var mine = CardAnim.Mine(panel);
            if (mine == null) return;
            bool isMine = CardAnim.SelectedIsMine(panel);

            var display = mine.m_Display;
            if (display != null)
            {
                if (!display.activeSelf)
                {
                    s_ActiveSince = 0f;
                    ApplyToCard(display);
                }
                else
                {
                    if (s_ActiveSince <= 0f) s_ActiveSince = Time.unscaledTime;
                    if (Time.unscaledTime - s_ActiveSince > 0.6f && ApplyToCard(display) && s_Refixed < 8)
                    {
                        s_Refixed++;
                        PurgatoryMod.Log.Msg($"PUR тексты карточки: игра вернула свои подписи, поправил ключи (раз {s_Refixed}){s_Why}");
                        s_Why = "";
                    }
                }
            }

            if (isMine && !s_Logged)
            {
                s_Logged = true;
                LogOnce(display, Find(panel.transform, LeftNode)?.GetComponent<UILabel>());
            }
        }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR тексты меню: " + ex.Message); }
    }

    /// <summary>
    /// Подписи карточки по имени узла: меняем ключ `UILocalize` — текст по нему игра ставит сама.
    /// Возвращает true, если что-то пришлось поправить.
    /// Слева под списком вступление ведёт сама игра (`BasicMenu.UpdateDescription` показывает описание
    /// наведённого пункта, модель нашего пункта строится из `Config.m_Description`) — свой текст туда не пишем.
    /// </summary>
    static bool Rekey(Transform root, string prefix, string key, string fallback)
    {
        bool changed = false;
        var labels = root.GetComponentsInChildren<UILabel>(true);
        if (labels == null) return false;
        foreach (var label in labels)
        {
            if (label == null || label.name == null || !label.name.StartsWith(prefix)) continue;
            var localize = label.GetComponent<UILocalize>();
            if (localize != null)
            {
                if (localize.key != key)
                {
                    s_Why += $"\n    {label.name}: ключ «{localize.key}» → «{key}»";
                    localize.key = key;
                    localize.OnLocalize();
                    changed = true;
                }
                else if (label.text != fallback)
                {
                    s_Why += $"\n    {label.name}: текст «{Cut(label.text)}» при нашем ключе";
                    localize.OnLocalize();
                    changed = true;
                }
            }
            else if (label.text != fallback)
            {
                s_Why += $"\n    {label.name}: текста нет ключа, «{Cut(label.text)}»";
                label.text = fallback;
                changed = true;
            }
        }
        return changed;
    }

    static string s_Why = "";

    static void LogOnce(GameObject display, UILabel left)
    {
        var sb = new System.Text.StringBuilder("PUR тексты меню:");
        if (left != null) sb.Append($"\n  слева «{Cut(left.text)}» {left.width}x{left.height} ключ={KeyOf(left)}");
        var labels = display == null ? null : display.GetComponentsInChildren<UILabel>(true);
        if (labels != null)
            foreach (var l in labels)
            {
                if (l == null || l.name == null) continue;
                if (!(l.name.StartsWith(BulletsPrefix) || l.name.StartsWith(NamePrefix))) continue;
                sb.Append($"\n  {l.name} «{Cut(l.text)}» {l.width}x{l.height} печатный {l.printedSize} ключ={KeyOf(l)}");
            }
        PurgatoryMod.Log.Msg(sb.ToString());
    }

    static string KeyOf(UILabel label)
    {
        var localize = label == null ? null : label.GetComponent<UILocalize>();
        return localize == null ? "нет" : "«" + localize.key + "»";
    }

    static string Cut(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\n", " | ");
        return s.Length > 90 ? s.Substring(0, 90) + "…" : s;
    }

    static Transform Find(Transform t, string name)
    {
        if (t == null) return null;
        if (t.name == name) return t;
        for (int i = 0; i < t.childCount; i++)
        {
            var r = Find(t.GetChild(i), name);
            if (r != null) return r;
        }
        return null;
    }
}

/// <summary>Меню выбора опыта перерисовывается каждый кадр — ключи и текст доводим там же.</summary>
[HarmonyPatch(typeof(Panel_SelectExperience), "Update")]
static class MenuTextsUpdate
{
    static void Postfix(Panel_SelectExperience __instance) => MenuTexts.Apply(__instance);
}
