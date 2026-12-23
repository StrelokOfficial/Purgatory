using System;
using System.Reflection;
using Il2Cpp;
using Il2CppTLD.Gear;

namespace Purgatory
{
    /// <summary>
    /// Время крафта. В таблице «Purgatory Clothing Stats», лист ХАРАКТЕРИСТИКИ, колонка K
    /// «ВРЕМЯ КРАФТА ИТОГОВОЕ» — минуты, которые должны стоять на экране крафта.
    /// Игра показывает m_DurationMinutes со своим множителем (в забеге ЧИСТИЛИЩЕ — вдвое меньше),
    /// поэтому в чертёж кладём табличное время, делённое на множитель, который сообщает сама игра.
    /// </summary>
    public static class CraftTime
    {
        static bool dumped;

        // От длинного к короткому: первый найденный метод и даст множитель.
        static readonly string[] Probe =
        {
            "GetFinalCraftingTimeWithAllModifiers",
            "GetAdjustedCraftingTime",
            "GetFinalCraftingTime",
            "GetCraftingTime",
        };

        public static int Minutes(BlueprintData bp, double tableMinutes)
        {
            double f = Factor(bp);
            int m = (int)Math.Round(tableMinutes / f);
            if (m < 1) m = 1;
            PurgatoryMod.Log.Msg($"PUR время крафта: таблица {tableMinutes} мин, множитель {f:0.###}, в чертёж {m} мин");
            return m;
        }

        static double Factor(BlueprintData bp)
        {
            try
            {
                if (!dumped)
                {
                    dumped = true;
                    foreach (var m in typeof(BlueprintData).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                        if (m.Name.IndexOf("Time", StringComparison.OrdinalIgnoreCase) >= 0 || m.Name.IndexOf("Craft", StringComparison.OrdinalIgnoreCase) >= 0)
                            PurgatoryMod.Log.Msg($"PUR API {m.ReturnType.Name} {m.Name}({Params(m)})");
                }

                foreach (var name in Probe)
                {
                    var mi = typeof(BlueprintData).GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (mi == null || bp == null || mi.GetParameters().Length != 0) continue;
                    int saved = bp.m_DurationMinutes;
                    bp.m_DurationMinutes = 60;
                    object r = null;
                    try { r = mi.Invoke(bp, null); }
                    catch (Exception ex) { PurgatoryMod.Log.Warning($"PUR API {name}: вызов упал ({ex.GetType().Name})"); }
                    bp.m_DurationMinutes = saved;
                    if (r == null) continue;
                    double v = Convert.ToDouble(r);
                    if (v <= 0) { PurgatoryMod.Log.Warning($"PUR API {name}: пустой ответ {v}"); continue; }
                    double f = v / 60.0;
                    PurgatoryMod.Log.Msg($"PUR API {name}: 60 мин → {v:0.##}, множитель {f:0.###}");
                    return f;
                }
                PurgatoryMod.Log.Warning("PUR время крафта: множитель не найден, беру 0,5 (как показала проверка в забеге)");
                return 0.5;
            }
            catch (Exception ex)
            {
                PurgatoryMod.Log.Error("PUR время крафта: " + ex.Message);
                return 0.5;
            }
        }

        static string Params(MethodInfo m)
        {
            var ps = m.GetParameters();
            var s = new string[ps.Length];
            for (int i = 0; i < ps.Length; i++) s[i] = ps[i].ParameterType.Name;
            return string.Join(",", s);
        }
    }
}
