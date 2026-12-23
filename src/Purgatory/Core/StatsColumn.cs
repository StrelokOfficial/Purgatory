using System;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace Purgatory;

/// <summary>Своя колонка «ЧИСТИЛИЩЕ» во вкладке статистики журнала. Шестой колонке нужно место, поэтому
/// весь блок сложностей сдвинут влево на один шаг: шаг остаётся ванильный 75 (иначе крупные числа налипают),
/// а колонки стоят так: Пиллигрим −125, Странник −50, Сталкер 25, Незваный 100, Мизери 175, наша 250 —
/// то есть наша занимает бывший слот «Мизери», и блок не выходит за правый край таблицы. Кнопки-фильтры
/// в шапке двигаются теми же числами; колонку «сейчас» (x=−200) и заголовки строк (−630) не трогаем.</summary>
static class StatsColumn
{
    const float X = 250f;      // наша колонка (бывший слот «Мизери»)
    const float Pitch = 75f;   // шаг колонок — как у ванили, чтобы крупные числа не налипали
    const float First = -125f; // Пиллигрим: весь блок сложностей сдвинут на 75 влево
    const float CurX = -215f;  // колонка «текущее выживание» (числа, подпись в шапке, значок) — ручная правка 30.11
    const float AllTimeX = 63f;// подпись «ВСЁ ВРЕМЯ» над блоком сложностей — ручная правка 30.11
    const int BandW = 105;     // белая полоса «сейчас» — ширина от STRELOK
    const string LabelName = "Label_AllTimeValueChistilishche";
    const string IconName = "Sprite_XpModeChistilishche";
    static readonly string[] Buttons =
    {
        "Button_FilterPilgrim", "Button_FilterVoyageur", "Button_FilterStalker",
        "Button_FilterInterloper", "Button_FilterMisery"
    };
    static float s_Next;
    static int s_LoggedFor = -1;
    static float s_CurX;            // мировая X колонки «сейчас» (для полосы-выделения)
    static bool s_BandLogged;

    public static void Refresh(DetailedStatsView v)
    {
        if (v == null) return;
        try
        {
            var cur = ExperienceModeManager.s_CurrentGameMode;
            // Рекорды наши, поэтому колонка «ЧИСТИЛИЩЕ» показывается при любой сложности
            // (раньше выходила только в своём забеге, и на чужом её не было — STRELOK, 06.12).
            _ = cur;
            if (Time.unscaledTime < s_Next) return;
            s_Next = Time.unscaledTime + 0.25f;
            var root = v.m_GameObject;
            if (root == null) return;

            // Шапка «текущий забег» в префабе — заглушка; так отличаем живые данные от заготовки.
            string who = null;
            try { who = v.m_CurrentSandboxName == null ? null : v.m_CurrentSandboxName.text; } catch { }
            bool live = who != null && who != "CURRENT SANDBOX NAME";

            var header = root.transform.Find("Header");
            if (header != null) Header(header);
            int rows = 0, filled = 0;
            s_CurX = 0f;
            var scroll = v.m_ScrollList;
            var list = scroll == null ? null : scroll.transform;
            if (list != null) Walk(list, live, ref rows, ref filled);
            Band(root.transform, ref rows);
            int id = root.GetInstanceID();
            if (rows > 0 && s_LoggedFor != id)
            {
                s_LoggedFor = id;
                PurgatoryMod.Log.Msg($"PUR STATS колонка: строк {rows}, наших значений {filled}, живые данные={live}, " +
                                         $"шаг колонок {Pitch:0}, наша x={X:0}");
            }
            StatsBest.Save();
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR STATS колонка упала: " + ex.Message); }
    }

    /// <summary>Шапка: кнопки-фильтры по новому шагу и своя иконка в крайнем слоте.</summary>
    static void Header(Transform hdr)
    {
        for (int i = 0; i < Buttons.Length; i++) Move(hdr, Buttons[i], First + Pitch * i);
        Move(hdr, "Label_CurrentSandbox", CurX);      // подпись «ТЕКУЩЕЕ ВЫЖИВАНИЕ» — вместе с числами
        Move(hdr, "Sprite_CurrentExperienceMode", CurX); // значок текущего режима — тоже
        Move(hdr, "Label_AllTime", AllTimeX);          // подпись «ВСЁ ВРЕМЯ» над блоком сложностей
        var tpl = hdr.Find("Sprite_CurrentExperienceMode");
        var mine = hdr.Find(IconName);
        if (mine == null)
        {
            if (tpl == null) return;
            var clone = UnityEngine.Object.Instantiate(tpl.gameObject, hdr);
            clone.name = IconName;
            mine = clone.transform;
            // Цвет не трогаем: у ванильных значков он серый, и этот же цвет копируется в наш UITexture.
            var s = clone.GetComponent<UISprite>();
            if (s != null) ModeIcon.Apply(s); // своя картинка значка, а не интерлоперовский спрайт
        }
        var p = mine.localPosition;
        if (Math.Abs(p.x - X) > 0.01f) mine.localPosition = new Vector3(X, p.y, p.z);

        // Приглушение: остальные значки шапки тусклее нашего. Берём прозрачность с шаблона
        // и переносим на свой UITexture. Всё в защите: прошлая попытка роняла отрисовку колонки (STRELOK, 06.12).
        try
        {
            if (tpl == null) return;
            var tplSprite = tpl.GetComponent<UISprite>();
            var ov = mine.Find(ModeIcon.Node);
            var otex = ov == null ? null : ov.GetComponent<UITexture>();
            if (tplSprite == null || otex == null) return;
            float ca = tplSprite.color.a;
            float wa = tplSprite.alpha;
            if (!s_AlphaLogged)
            {
                s_AlphaLogged = true;
                PurgatoryMod.Log.Msg($"PUR STATS значок: у шаблона цвет.альфа={ca:0.###}, виджет.альфа={wa:0.###}");
            }
            var c = otex.color;
            if (Math.Abs(c.a - ca) > 0.001f)
            {
                c.a = ca;
                otex.color = c;
            }
            if (Math.Abs(otex.alpha - wa) > 0.001f) otex.alpha = wa;
        }
        catch (System.Exception ex) { WarnAlpha(ex); }
    }

    static bool s_AlphaLogged;
    static bool s_AlphaWarned;

    static void WarnAlpha(System.Exception ex)
    {
        if (s_AlphaWarned) return;
        s_AlphaWarned = true;
        PurgatoryMod.Log.Warning("PUR STATS значок: приглушение не вышло — " + ex.Message);
    }

    static void Move(Transform parent, string name, float x)
    {
        var t = parent.Find(name);
        if (t == null) return;
        var p = t.localPosition;
        if (Math.Abs(p.x - x) < 0.01f) return;
        t.localPosition = new Vector3(x, p.y, p.z);
    }

    static void Walk(Transform t, bool live, ref int rows, ref int filled)
    {
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            if (c == null) continue;
            Panel_Stats_DetailedEntry e = null;
            try { e = c.GetComponent<Panel_Stats_DetailedEntry>(); } catch { }
            if (e != null) { rows++; Row(e, live, ref filled); continue; }
            Walk(c, live, ref rows, ref filled);
        }
    }

    static void Row(Panel_Stats_DetailedEntry e, bool live, ref int filled)
    {
        // Колонка «сейчас» — по ручной правке: числа, подпись и значок в шапке на одной величине.
        Put(e.m_Label_CurrentValue, CurX);
        if (s_CurX == 0f)
        {
            try { if (e.m_Label_CurrentValue != null) s_CurX = e.m_Label_CurrentValue.transform.position.x; } catch { }
        }
        // Пять ванильных колонок — по новому шагу (иначе шестой нет места).
        Put(e.m_Label_AllTimeValuePilgrim, First);
        Put(e.m_Label_AllTimeValueVoyageur, First + Pitch);
        Put(e.m_Label_AllTimeValueStalker, First + Pitch * 2);
        Put(e.m_Label_AllTimeValueInterloper, First + Pitch * 3);
        Put(e.m_Label_AllTimeValueMisery, First + Pitch * 4);

        var tpl = e.m_Label_AllTimeValueInterloper;
        if (tpl == null) return;
        var tt = tpl.transform;
        var parent = tt == null ? null : tt.parent;
        if (parent == null) return;

        var mine = parent.Find(LabelName);
        UILabel lab = mine == null ? null : mine.GetComponent<UILabel>();
        if (lab == null)
        {
            var clone = UnityEngine.Object.Instantiate(tt.gameObject, parent);
            clone.name = LabelName;
            lab = clone.GetComponent<UILabel>();
        }
        if (lab == null) return;

        var p = tt.localPosition;
        lab.transform.localPosition = new Vector3(X, p.y, p.z);

        string title = null, current = null;
        try { title = e.m_Label_Title == null ? null : e.m_Label_Title.text; } catch { }
        try { current = e.m_Label_CurrentValue == null ? null : e.m_Label_CurrentValue.text; } catch { }
        if (live) StatsBest.Note(title, current);

        var best = StatsBest.Value(title);
        lab.text = string.IsNullOrEmpty(best) ? "—" : best;
        if (!string.IsNullOrEmpty(best)) filled++;
        try { lab.color = new Color(1f, 1f, 1f, tpl.color.a); } catch { }
        try { lab.gameObject.SetActive(true); } catch { }
    }

    /// <summary>Светлая полоса-выделение колонки «сейчас». Правило STRELOK 30.11 (вторая редакция): ширина
    /// **105** единиц, центр — на **1 единицу правее** центра колонки «сейчас» (сдвиг +1). Числа пришли с ручной
    /// страницы `work\stats-band` (редакция 23:29; лог 23:31:03: `BandW=105`, центр полосы `colX+1`),
    /// поэтому они не «на глаз», а пересчитаны из его кадра.</summary>
    static void Band(Transform root, ref int rows)
    {
        if (rows <= 0 || s_CurX == 0f) return;
        var t = Find(root, "CurrentHighlightBG");
        if (t == null) return;
        var sp = t.GetComponent<UISprite>();
        if (sp == null) return;
        float colX;
        var pos = t.position;
        if (t.parent == null) colX = s_CurX;
        else colX = t.parent.InverseTransformPoint(new Vector3(s_CurX, pos.y, pos.z)).x;
        int wasW = sp.width;
        if (sp.width != BandW) sp.width = BandW;
        var lc = sp.localCenter;
        var p = t.localPosition;
        float want = colX + 1f - lc.x;
        if (Math.Abs(p.x - want) > 0.01f) t.localPosition = new Vector3(want, p.y, p.z);
        if (!s_BandLogged)
        {
            s_BandLogged = true;
            PurgatoryMod.Log.Msg($"PUR STATS полоса: «{t.name}» ширина {wasW} → {sp.width}, колонка «сейчас» x={colX:0.0}, " +
                                     $"центр полосы {p.x + lc.x:0.0}, края {p.x + lc.x - sp.width / 2f:0.0}…{p.x + lc.x + sp.width / 2f:0.0}");
        }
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

    static void Put(UILabel l, float x)
    {
        if (l == null) return;
        var p = l.transform.localPosition;
        if (Math.Abs(p.x - x) < 0.01f) return;
        l.transform.localPosition = new Vector3(x, p.y, p.z);
    }
}

/// <summary>Таблица пересобрана — переставляем колонки и досыпаем свою.</summary>
[HarmonyPatch(typeof(DetailedStatsView), nameof(DetailedStatsView.Populate))]
static class StatsColumnPopulate
{
    static void Postfix(DetailedStatsView __instance) => StatsColumn.Refresh(__instance);
}

/// <summary>Строки создаются по одной и пересобираются при прокрутке — досыпаем по кадру.</summary>
[HarmonyPatch(typeof(DetailedStatsView), nameof(DetailedStatsView.Update))]
static class StatsColumnUpdate
{
    static void Postfix(DetailedStatsView __instance) => StatsColumn.Refresh(__instance);
}
