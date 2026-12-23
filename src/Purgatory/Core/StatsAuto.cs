using System;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Stats;

namespace Purgatory;

/// <summary>Рекорды «ЧИСТИЛИЩА» снимаются с самой игры, а не с открытой вкладки: раз в минуту в забеге
/// и после каждого сохранения берём текущие значения показателей (`StatsManager.GetValue`) и держим максимум.
/// Так значения не теряются, даже если игрок ни разу не открыл «Журнал → Статистика», и не зависят от языка:
/// ключ — код локализации показателя.</summary>
static class StatsAuto
{
    static float s_Next;

    public static void Process()
    {
        if (UnityEngine.Time.unscaledTime < s_Next) return;
        s_Next = UnityEngine.Time.unscaledTime + 60f;
        Harvest();
    }

    public static void Harvest()
    {
        try
        {
            var cur = ExperienceModeManager.s_CurrentGameMode;
            if (cur == null || cur.name != Mode.ConfigName) return;
            int n = (int)StatID.NumStats;
            int taken = 0, fresh = 0;
            for (int i = 0; i < n; i++)   // строго до NumStats: сам NumStats отдаёт служебную запись «Error»
            {
                var id = (StatID)i;
                if (id == StatID.Invalid) continue;          // служебная запись «Error»
                StatInfo info = null;
                try { info = StatsManager.GetStatInfo(id); } catch { }
                if (info?.m_LocId == null) continue;
                if (info.m_Hidden) continue;                 // игра их в таблице не показывает
                if (info.m_LocId == "Error") continue;
                float v;
                try { v = StatsManager.GetValue(id); } catch { continue; }
                var text = StatsAccess.Value(info, v);
                if (string.IsNullOrEmpty(text)) continue;
                if (StatsBest.NoteKey(info.m_LocId, text)) fresh++;
                taken++;
            }
            StatsBest.Save();
            if (fresh > 0 || taken == 0)
                PurgatoryMod.Log.Msg($"PUR STATS рекорды: снято {taken} показателей, новых записей {fresh}");
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR STATS рекорды не сняты: " + ex.Message); }
    }
}

/// <summary>Сохранение забега — самый надёжный момент: значения уже посчитаны игрой.</summary>
[HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.SaveGame))]
static class StatsAutoSave
{
    static void Postfix() => StatsAuto.Harvest();
}

/// <summary>«Сбросить статистику» в журнале (подтверждение): игра обнуляет свои вечные рекорды, а наши лежат
/// в `best.txt` и без этого остаются. Prefix — до `Populate`, которым метод перерисовывает таблицу.</summary>
[HarmonyPatch(typeof(DetailedStatsView), nameof(DetailedStatsView.OnResetAllTimeStatsConfirmed))]
static class StatsReset
{
    static void Prefix() => StatsBest.Clear();
}
