using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using System.Collections.Generic;
using UnityEngine;

namespace Purgatory;

/// <summary>
/// Свой значок сложности (`ico_xpModePurgatory`) вместо интерлоперовского.
///
/// В игре значок режима — NGUI-спрайт из атласа, а имя берётся из `GameModeConfig.m_SpriteName`
/// (`Mode.Config.m_SpriteName`); наших спрайтов в ванильном атласе нет. Поэтому рисуем значок сами:
/// внутрь узла-спрайта кладём `UITexture` того же размера, наклона и цвета, а спрайт гасим.
/// Так одна подмена работает сразу в трёх местах, где игра спрашивает картинку по имени:
/// меню выбора опыта (`Panel_SelectExperience`), меню паузы (`Panel_PauseMenu.SetExperienceModeIcon`)
/// и шапка статистики (`Core\StatsColumn.cs`).
/// </summary>
static class ModeIcon
{
    /// <summary>Имя спрайта и адрес текстуры в бандле мода — так её кладёт `ChiBuild.ModeIconKey`.</summary>
    internal const string Key = "ico_xpModePurgatory";

    internal const string Node = "ChiModeIcon";

    static Texture2D s_Tex;
    static bool s_Warned;
    static bool s_Logged;

    /// <summary>Узлы, куда мы уже поставили свою картинку. Сеттер `spriteName` — общий на весь UI, и зовут его
    /// на каждом спрайте игры; чтобы не обходить детей у чужих спрайтов, «свой» отвечаем одним поиском в
    /// множестве (аудит 13.12: глобальный хук трогал любой чужой спрайт).</summary>
    static readonly HashSet<int> s_Painted = new();

    internal static bool Painted(UISprite sprite) => sprite != null && s_Painted.Contains(sprite.GetInstanceID());

    static Texture2D Texture()
    {
        if (s_Tex == null) s_Tex = Load();
        return s_Tex;
    }

    static Texture2D Load()
    {
        try
        {
            var t = UnityEngine.AddressableAssets.Addressables
                .LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)Key).WaitForCompletion();
            if (t == null && !s_Warned)
            {
                s_Warned = true;
                PurgatoryMod.Log.Warning($"PUR значок: в бандле нет {Key} — остаётся ванильный спрайт");
            }
            return t;
        }
        catch (System.Exception ex)
        {
            if (!s_Warned) { s_Warned = true; PurgatoryMod.Log.Warning($"PUR значок: {Key} — {ex.Message}"); }
            return null;
        }
    }

    /// <summary>
    /// Все значки режима внутри узла: любой спрайт `ico_xpMode…` получает нашу картинку.
    /// Для нашей карточки это законно — весь узел наш; в чужих карточках не зовём.
    /// </summary>
    internal static void ApplyIn(GameObject root)
    {
        if (root == null) return;
        try
        {
            var sprites = root.GetComponentsInChildren<UISprite>(true);
            if (sprites != null)
                foreach (var s in sprites)
                {
                    if (s == null) continue;
                    var n = s.spriteName;
                    if (n != null && n.StartsWith("ico_xpMode")) Apply(s);
                }
        }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR значок: обход узла — " + ex.Message); }
    }

    /// <summary>Узел вернулся к ванильному значку: гасим свой UITexture и включаем спрайт назад.
    /// Без этого значок ЧИСТИЛИЩА оставался на узлах, которые игра переиспользует для других сложностей
    /// (меню паузы, шапка статистики), — STRELOK видел наш значок вместо нужного (06.12).</summary>
    internal static void Restore(UISprite sprite)
    {
        if (sprite == null) return;
        try
        {
            s_Painted.Remove(sprite.GetInstanceID());
            var t = sprite.transform;
            if (t.childCount > 0)
            {
                var node = t.Find(Node);
                if (node != null && node.gameObject.activeSelf) node.gameObject.SetActive(false);
            }
            if (!sprite.enabled) sprite.enabled = true;
        }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR значок: возврат спрайта — " + ex.Message); }
    }

    /// <summary>Своя картинка поверх спрайта-значка; звать сколько угодно раз.</summary>
    internal static void Apply(UISprite sprite)
    {
        if (sprite == null) return;
        var art = Texture();
        if (art == null) return;
        try
        {
            var parent = sprite.transform;
            var node = parent.Find(Node);
            UITexture tex;
            if (node == null)
            {
                var go = new GameObject(Node);
                go.layer = sprite.gameObject.layer;
                node = go.transform;
                node.parent = parent;
                tex = go.AddComponent<UITexture>();
                tex.mainTexture = art;
            }
            else tex = node.GetComponent<UITexture>();
            if (tex == null) return;
            // Узел мог быть погашен возвратом к ванильному значку — включаем обратно.
            if (!node.gameObject.activeSelf) node.gameObject.SetActive(true);

            // Тот же прямоугольник, что у спрайта: внутри узла и с тем же pivot.
            node.localPosition = Vector3.zero;
            node.localRotation = Quaternion.identity;
            node.localScale = Vector3.one;
            tex.pivot = sprite.pivot;
            if (tex.width != sprite.width) tex.width = sprite.width;
            if (tex.height != sprite.height) tex.height = sprite.height;
            tex.color = sprite.color;
            tex.depth = sprite.depth + 1;
            if (sprite.enabled) sprite.enabled = false;
            s_Painted.Add(sprite.GetInstanceID());

            if (!s_Logged)
            {
                s_Logged = true;
                PurgatoryMod.Log.Msg($"PUR значок: своя картинка {art.width}x{art.height} в «{sprite.name}» " +
                                         $"({sprite.width}x{sprite.height}) вместо спрайта «{sprite.spriteName}»");
            }
        }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR значок: не поставился — " + ex.Message); }
    }
}

/// <summary>Игра ставит имя значка режима — в этот момент и подменяем картинку.
/// Чужой спрайт не трогаем вовсе: возврат нужен только там, где наша картинка уже стоит.</summary>
[HarmonyPatch(typeof(UISprite), "set_spriteName")]
static class ModeIconOnName
{
    static void Postfix(UISprite __instance, string __0)
    {
        if (__0 == ModeIcon.Key) ModeIcon.Apply(__instance);
        else if (ModeIcon.Painted(__instance)) ModeIcon.Restore(__instance);
    }
}

/// <summary>Тот же сеттер NGUI отдаёт и как `mSpriteName` — ловим оба имени.</summary>
[HarmonyPatch(typeof(UISprite), "set_mSpriteName")]
static class ModeIconOnFieldName
{
    static void Postfix(UISprite __instance, string __0)
    {
        if (__0 == ModeIcon.Key) ModeIcon.Apply(__instance);
        else if (ModeIcon.Painted(__instance)) ModeIcon.Restore(__instance);
    }
}

/// <summary>Меню паузы: страховка, если игра поставила имя не свойством, а полем.</summary>
[HarmonyPatch(typeof(Panel_PauseMenu), nameof(Panel_PauseMenu.SetExperienceModeIcon))]
static class ModeIconPause
{
    static void Postfix(Panel_PauseMenu __instance)
    {
        try
        {
            var cur = ExperienceModeManager.s_CurrentGameMode;
            if (cur == null || cur.name != Mode.ConfigName) return;
            ModeIcon.Apply(__instance.m_GameModeIcon);
        }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR значок паузы: " + ex.Message); }
    }
}
