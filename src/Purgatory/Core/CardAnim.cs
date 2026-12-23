using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace Purgatory;

/// <summary>
/// Карточка ЧИСТИЛИЩА в меню выбора сложности.
///
/// Игра анимирует карточки по именам сложностей (`XPSelect_&lt;Имя&gt;` в `XPSelect_Controller`),
/// нашего состояния там нет — поэтому клон оставался в префабной позе. Позу и прозрачности
/// снимаем с живой карточки-донора (лог `PUR карточка: образец`), а доводим карточку каждый кадр:
/// одиночный твин игра сбивала обратно в префабные значения.
/// Подложку не подменяем: карточка — клон «Незваного гостя», у него своя подложка с трещинами.
/// </summary>
static class CardAnim
{
    /// <summary>Сложность-донор: с неё снята наша карточка, с неё же берём позу и прозрачности Idle.</summary>
    const string DonorName = "Interloper";

    // Поза и прозрачности выбранной карточки (по умолчанию — замер «Незваного гостя»).
    static Vector3 selImageScale = new Vector3(1f, 1f, 1f);
    static Vector3 selBgScale = new Vector3(1.1f, 1.1f, 1.1f);
    static Vector3 selPos = Vector3.zero;
    static float selImageAlpha = 1f;
    static float selBgAlpha = 0.4f;

    // Поза невыбранной.
    static readonly Vector3 offImageScale = new Vector3(0.8f, 0.8f, 1f);
    static readonly Vector3 offBgScale = new Vector3(1.001f, 1.001f, 1.001f);
    static readonly Vector3 offPos = Vector3.zero;

    const float InTime = 0.77f;
    const float OutTime = 0.45f;

    internal static Panel_SelectExperience.XPModeMenuItem FindByConfig(Panel_SelectExperience panel, string cfgName)
    {
        var items = panel?.m_MenuItems;
        if (items == null) return null;
        for (int i = 0; i < items.Count; i++)
        {
            var cfg = items[i]?.m_SandboxConfig;
            if (cfg != null && cfg.name == cfgName) return items[i];
        }
        return null;
    }

    /// <summary>Наш пункт в текущем наборе меню. На `Panel_SelectExperience.Update` висят два наших постфикса, и
    /// каждый кадр перебирать `m_MenuItems` незачем: набор пересобирается только в `ConfigureMenu` (аудит 13.12).</summary>
    static Panel_SelectExperience s_Panel;
    static Panel_SelectExperience.XPModeMenuItem s_Mine;
    static int s_MineIndex = -1;

    internal static Panel_SelectExperience.XPModeMenuItem Mine(Panel_SelectExperience panel)
    {
        if (panel == null) return null;
        if (s_Panel == panel && s_Mine != null) return s_Mine;
        s_Panel = panel;
        s_Mine = FindByConfig(panel, Mode.ConfigName);
        s_MineIndex = -1;
        return s_Mine;
    }

    /// <summary>Набор пунктов пересобран (`ConfigureMenu`) — кэш нашему пункту больше не верим.</summary>
    internal static void ForgetMine()
    {
        s_Panel = null;
        s_Mine = null;
        s_MineIndex = -1;
    }

    /// <summary>Наш пункт сейчас выбран. `GetSelectedIndex()` — вызов игры, поэтому зовётся только когда карточка
    /// видна; номер своего пункта в списке считаем один раз.</summary>
    internal static bool SelectedIsMine(Panel_SelectExperience panel)
    {
        var mine = Mine(panel);
        if (mine == null) return false;
        if (s_MineIndex < 0)
        {
            var items = panel.m_MenuItems;
            if (items == null) return false;
            for (int i = 0; i < items.Count; i++) if (items[i] == mine) { s_MineIndex = i; break; }
            if (s_MineIndex < 0) return false;
        }
        return Selected(panel) == s_MineIndex;
    }

    /// <summary>Текущий выбранный пункт: у игры это `GetSelectedIndex()`, а не `m_LastItemIndexSelected`
    /// (тот обновляется позже и при быстром переключении врёт).</summary>
    internal static int Selected(Panel_SelectExperience panel)
    {
        try { return panel.GetSelectedIndex(); }
        catch { return panel.m_LastItemIndexSelected; }
    }

    /// <summary>Узлы карточки: картинка (`…XPTexture`) и подложка (`…XPTexture_bg`).</summary>
    static void Nodes(GameObject display, out Transform image, out Transform bg)
    {
        image = bg = null;
        if (display == null) return;
        var root = display.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            var ch = root.GetChild(i);
            if (ch.name.EndsWith("_bg")) bg = ch;
            else if (ch.name.Contains("XPTexture")) image = ch;
        }
    }

    /// <summary>Адрес своей картинки режима в бандле мода: так её кладёт `ChiBuild.ModeArtKey`.</summary>
    const string ArtKey = "XP_Purgatory";

    static Texture2D art;
    static bool artWarned;

    /// <summary>
    /// Своя картинка карточки вместо интерлоперовской: подменяем текстуру узла `…XPTexture` у нашего клона.
    /// Подложку (`…_bg` с трещинами) не трогаем — решение STRELOK от 03.12.
    /// </summary>
    internal static void ApplyArt(GameObject display)
    {
        Nodes(display, out var image, out _);
        var tex = image == null ? null : image.GetComponent<UITexture>();
        if (tex == null) return;
        if (art == null) art = LoadArt();
        if (art == null) return;
        if (tex.mainTexture != art)
        {
            tex.mainTexture = art;
            PurgatoryMod.Log.Msg($"PUR карточка: своя картинка {art.name} {art.width}x{art.height}");
        }
    }

    static Texture2D LoadArt()
    {
        try
        {
            var t = UnityEngine.AddressableAssets.Addressables
                .LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)ArtKey).WaitForCompletion();
            if (t == null && !artWarned) { artWarned = true; PurgatoryMod.Log.Warning($"PUR карточка: своей картинки {ArtKey} нет в бандле — осталась интерлоперовская"); }
            return t;
        }
        catch (System.Exception ex)
        {
            if (!artWarned) { artWarned = true; PurgatoryMod.Log.Warning($"PUR карточка: картинка {ArtKey} — {ex.Message}"); }
            return null;
        }
    }

    /// <summary>Своя текстура карточки (загружается один раз) — для меню загрузки.</summary>
    internal static Texture2D ArtTexture()
    {
        if (art == null) art = LoadArt();
        return art;
    }

    /// <summary>Узел-картинка карточки: `…XPTexture` (не подложка).</summary>
    internal static UITexture Picture(GameObject display)
    {
        Nodes(display, out var image, out _);
        return image == null ? null : image.GetComponent<UITexture>();
    }

    /// <summary>Имя текстуры в узле картинки — для разведки списка сохранений.</summary>
    internal static string ArtName(GameObject display)
    {
        Nodes(display, out var image, out _);
        var tex = image == null ? null : image.GetComponent<UITexture>();
        return tex == null || tex.mainTexture == null ? "-" : tex.mainTexture.name;
    }

    /// <summary>
    /// Появление карточки по цифрам замера 06.12 (лог `anim-samples.txt`): картинка размер не меняет,
    /// альфа 0 → 1 за 0,55 с; подложка 0,90 → 1,10 и альфа 0 → 0,40 за 0,53 с.
    /// Правые подписи здесь не трогаем — в меню загрузки они не нужны (решение STRELOK).
    /// </summary>
    internal static void PoseIn(GameObject display, float t)
    {
        Nodes(display, out var image, out var bg);
        if (image != null)
        {
            image.localScale = Vector3.one;
            image.localPosition = Vector3.zero;
            SetAlpha(image, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.55f)));
        }
        if (bg != null)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.53f));
            float s = 0.9f + 0.2f * k;
            bg.localScale = new Vector3(s, s, 1f);
            bg.localPosition = Vector3.zero;
            SetAlpha(bg, 0.4f * k);
        }
    }

    /// <summary>Уход карточки (замер: ≈0,5 с, всё гаснет). Подложка размер НЕ меняет — у ванильных карточек
    /// она уходит только прозрачностью (указ STRELOK 06.12), поэтому здесь держим её на 1,1.</summary>
    internal static void PoseOut(GameObject display, float t)
    {
        Nodes(display, out var image, out var bg);
        float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.5f));
        if (image != null)
        {
            image.localScale = Vector3.one;
            image.localPosition = Vector3.zero;
            SetAlpha(image, 1f - k);
        }
        if (bg != null)
        {
            bg.localScale = new Vector3(1.1f, 1.1f, 1f);
            bg.localPosition = Vector3.zero;
            SetAlpha(bg, 0.4f * (1f - k));
        }
    }

    /// <summary>Узлы правого блока: значок, имя, пункты — они появляются поочерёдно (замер 06.12).</summary>
    static void Parts(GameObject display, out Transform image, out Transform bg,
                      out Transform icon, out Transform name, out Transform bullets)
    {
        Nodes(display, out image, out bg);
        Transform desc = null;
        if (display != null)
        {
            var root = display.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                var ch = root.GetChild(i);
                if (ch.name != null && ch.name.StartsWith("Desc_")) { desc = ch; break; }
            }
        }
        icon = Child(desc, "Sprite");
        name = Child(desc, "Label_Name");
        bullets = Child(desc, "Label_Bullets");
    }

    static Transform Child(Transform root, string prefix)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            var ch = root.GetChild(i);
            if (ch.name != null && ch.name.StartsWith(prefix)) return ch;
        }
        return null;
    }

    static float Rise(float t, float at, float dur)
        => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - at) / dur));

    /// <summary>
    /// Полное появление карточки по цифрам замера 06.12 (`anim-samples.txt`): картинка размер не меняет,
    /// альфа 0 → 1 за 0,55 с; подложка 0,90 → 1,10 и альфа 0 → 0,40 за 0,53 с; значок с 0,34 с (0,27),
    /// имя с 0,49 с (0,21), пункты с 0,58 с (0,20).
    /// </summary>
    internal static void PoseInFull(GameObject display, float t)
    {
        Parts(display, out var image, out var bg, out var icon, out var name, out var bullets);
        if (image != null)
        {
            image.localScale = Vector3.one;
            image.localPosition = Vector3.zero;
            SetAlpha(image, Rise(t, 0f, 0.55f));
        }
        if (bg != null)
        {
            float k = Rise(t, 0f, 0.53f);
            float s = 0.9f + 0.2f * k;
            bg.localScale = new Vector3(s, s, 1f);
            bg.localPosition = Vector3.zero;
            SetAlpha(bg, 0.4f * k);
        }
        SetAlpha(icon, Rise(t, 0.34f, 0.27f));
        SetAlpha(name, Rise(t, 0.49f, 0.21f));
        SetAlpha(bullets, Rise(t, 0.575f, 0.195f));
    }

    /// <summary>Полный уход карточки (замер: ≈0,5 с, всё гаснет). Подложка размер НЕ меняет — у ванильных
    /// карточек она уходит только прозрачностью (указ STRELOK 06.12), поэтому здесь держим её на 1,1.</summary>
    internal static void PoseOutFull(GameObject display, float t)
    {
        Parts(display, out var image, out var bg, out var icon, out var name, out var bullets);
        float k = Rise(t, 0f, 0.5f);
        if (image != null)
        {
            image.localScale = Vector3.one;
            image.localPosition = Vector3.zero;
            SetAlpha(image, 1f - k);
        }
        if (bg != null)
        {
            bg.localScale = new Vector3(1.1f, 1.1f, 1f);
            bg.localPosition = Vector3.zero;
            SetAlpha(bg, 0.4f * (1f - k));
        }
        SetAlpha(icon, 1f - k);
        SetAlpha(name, 1f - k);
        SetAlpha(bullets, 1f - Rise(t, 0f, 0.6f));
    }

    /// <summary>Прозрачность узла — цветом конкретного виджета (замер: игра анимирует `color.a`).
    /// Правый блок — `UISprite`/`UILabel`, картинка и подложка — `UITexture`; пишем в каждый свой тип.</summary>
    static void SetAlpha(Transform node, float a)
    {
        if (node == null) return;
        a = Mathf.Clamp01(a);
        var tex = node.GetComponent<UITexture>();
        if (tex != null)
        {
            var c = tex.color;
            if (Mathf.Abs(c.a - a) >= 0.001f)
            {
                c.a = a;
                tex.color = c;
            }
        }
        var spr = node.GetComponent<UISprite>();
        if (spr != null)
        {
            var c = spr.color;
            if (Mathf.Abs(c.a - a) >= 0.001f)
            {
                c.a = a;
                spr.color = c;
            }
        }
        var lab = node.GetComponent<UILabel>();
        if (lab != null)
        {
            var c = lab.color;
            if (Mathf.Abs(c.a - a) >= 0.001f)
            {
                c.a = a;
                lab.color = c;
            }
        }
        // Свой значок — UITexture поверх спрайта: гаснет и вспыхивает вместе с узлом.
        var overlay = node.Find(ModeIcon.Node);
        var otex = overlay == null ? null : overlay.GetComponent<UITexture>();
        if (otex != null && Mathf.Abs(otex.color.a - a) >= 0.001f)
        {
            var c = otex.color;
            c.a = a;
            otex.color = c;
        }
        SetScriptAlpha(node.gameObject, a);
    }

    /// <summary>
    /// У узлов карточки есть свой компонент с полем `alpha` (им игра и гасит подложку).
    /// Он каждый кадр перекрывает цвет UITexture, поэтому значение ставим и ему.
    /// </summary>
    static void SetScriptAlpha(GameObject go, float a)
    {
        var comps = go.GetComponents<Component>();
        if (comps == null) return;
        foreach (var c in comps)
        {
            if (c == null) continue;
            var t = c.GetIl2CppType();
            if (t == null) continue;
            var f = t.GetField("alpha");
            if (f == null) continue;
            try
            {
                if (!scriptAlphaLogged)
                {
                    scriptAlphaLogged = true;
                    PurgatoryMod.Log.Msg($"PUR карточка: альфа-скрипт {t.FullName}.alpha, было {f.GetValue(c)}");
                }
                f.SetValue(c, a);
            }
            catch (System.Exception ex)
            {
                if (!scriptAlphaLogged)
                {
                    scriptAlphaLogged = true;
                    PurgatoryMod.Log.Warning("PUR карточка: альфа-скрипт не пишется — " + ex.Message);
                }
            }
        }
    }

    static bool scriptAlphaLogged;

    /// <summary>Ставит карточке позу между невыбранной (k=0) и выбранной (k=1).</summary>
    internal static void Apply(GameObject display, float k)
    {
        Nodes(display, out var image, out var bg);
        if (image != null)
        {
            image.localScale = Vector3.LerpUnclamped(offImageScale, selImageScale, k);
            image.localPosition = Vector3.LerpUnclamped(offPos, selPos, k);
            SetAlpha(image, Mathf.Lerp(0f, selImageAlpha, k));
        }
        if (bg != null)
        {
            bg.localScale = Vector3.LerpUnclamped(offBgScale, selBgScale, k);
            bg.localPosition = Vector3.LerpUnclamped(offPos, selPos, k);
            SetAlpha(bg, Mathf.Lerp(0f, selBgAlpha, k));
        }
    }

    /// <summary>Снимает позу и прозрачности с выбранной ванильной карточки (у каждой сложности свои).
    /// Не зовётся: при быстрых переключениях замер попадал на полупрозрачный кадр, и наша карточка
    /// запоминала нулевую альфу (STRELOK, 06.12). Значения ниже — замер «Незваного гостя», наша карточка
    /// всегда его клон, так что замер не нужен.</summary>
    internal static void Sample(Panel_SelectExperience panel, int selectedIndex)
    {
        var items = panel?.m_MenuItems;
        if (items == null || selectedIndex < 0 || selectedIndex >= items.Count) return;
        var item = items[selectedIndex];
        var cfg = item?.m_SandboxConfig;
        var display = item?.m_Display;
        if (cfg == null || display == null || cfg.name != DonorName) return;
        if (!display.activeSelf) return;
        Nodes(display, out var image, out var bg);
        if (image == null || bg == null) return;
        selImageScale = image.localScale;
        selBgScale = bg.localScale;
        selPos = image.localPosition;
        var it = image.GetComponent<UITexture>();
        var bt = bg.GetComponent<UITexture>();
        if (it != null) selImageAlpha = it.color.a;
        if (bt != null) selBgAlpha = bt.color.a;
        PurgatoryMod.Log.Msg(
            $"PUR карточка: образец {cfg.name} — картинка {selImageScale} альфа {selImageAlpha:0.##}, " +
            $"подложка {selBgScale} альфа {selBgAlpha:0.##}, сдвиг {selPos}");
    }
}

/// <summary>Перед открытием меню ставим карточке невыбранную позу, иначе она вспыхнет крупной.</summary>
[HarmonyPatch(typeof(Panel_SelectExperience), "ConfigureMenu")]
static class CardAnimConfigure
{
    static void Postfix(Panel_SelectExperience __instance)
    {
        try
        {
            CardAnim.ForgetMine();
            var mine = CardAnim.Mine(__instance);
            if (mine?.m_Display != null) CardAnim.ApplyArt(mine.m_Display);
            if (mine?.m_Display != null) CardAnim.Apply(mine.m_Display, 0f);
        }
        catch (System.Exception ex) { PurgatoryMod.Log.Warning("PUR карточка: настройка не удалась — " + ex.Message); }
    }
}

/// <summary>Держит позу нашей карточки: плавно вводит при выборе и выводит при уходе.</summary>
[HarmonyPatch(typeof(Panel_SelectExperience), "Update")]
static class CardAnimUpdate
{
    static bool s_Active;
    static bool s_In = true;
    static float s_Start;

    static void Postfix(Panel_SelectExperience __instance)
    {
        // Одни и те же дешёвые проверки, что раньше стояли в начале, но карточка ищется из кэша: в этом методе
        // висит второй наш постфикс (`MenuTexts`), и оба каждый кадр перебирали `m_MenuItems` (аудит 13.12).
        var mine = CardAnim.Mine(__instance);
        var display = mine?.m_Display;
        if (display == null) return;

        bool active = display.activeSelf;
        if (!active)
        {
            // Карточка скрыта — анимировать нечего, выходим до вызова `GetSelectedIndex()`.
            s_Active = false;
            return;
        }

        // Появление начинаем, когда карточка включилась: игра запускает своё состояние в тот же момент,
        // а старт «по выбранному пункту» срабатывал раньше и первые 0,3–0,4 с уходили вхолостую (STRELOK, 06.12).
        if (!s_Active)
        {
            s_Active = true;
            s_In = true;
            s_Start = Time.unscaledTime;
        }
        // Ушли с нашей карточки, а она ещё видна — доигрываем уход.
        if (s_In && !CardAnim.SelectedIsMine(__instance))
        {
            s_In = false;
            s_Start = Time.unscaledTime;
        }

        float dt = Time.unscaledTime - s_Start;
        if (s_In) CardAnim.PoseInFull(display, dt < 0.77f ? dt : 0.77f);
        else CardAnim.PoseOutFull(display, dt < 0.5f ? dt : 0.5f);
    }
}
