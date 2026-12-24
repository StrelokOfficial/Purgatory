using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Il2Cpp;
using Il2CppTLD.Gear;
using Il2CppTLD.IntBackedUnit;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Il2CppArray = Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace Purgatory;

/// <summary>
/// Одежда из таблицы «Purgatory Clothing Stats»: общий сборщик по образцу кальсонов (Underwear.cs).
/// Сюда сведены все свои вещи одежды, включая портянки и кальсоны: предмет берётся из своего Unity-бандла
/// (префаб GEAR_&lt;Имя&gt; с моделями «Mesh» — на земле и «MeshInspectMode» — в осмотре), компоненты — копия
/// ванильного донора нужного слота, цифры — из таблицы. GUID картинок не зашиты: их пишет сборщик бандла
/// в guids.txt рядом с бандлом, мод читает оттуда.
/// </summary>
static class Clothes
{
    /// <summary>Ванильный чертёж-образец для всех наших чертежей одежды (требования копируются с него).</summary>
    internal const string SourceBlueprint = "BLUEPRINT_GEAR_ImprovisedMittens_A";

    sealed class Req { public string Gear; public int Count; public Req(string g, int c) { Gear = g; Count = c; } }

    sealed class Spec
    {
        public string Key;              // GEAR_…
        public string Base;             // общий префикс текстур модели
        public string Noun;             // хвост имён иконок (ico_GearItem__…, cf_…) и данных предмета
        public string DoneName;         // необязательное имя для прежней строки лога готовности («портянки», «кальсоны»)
        public string Donor;            // ванильный предмет того же слота
        public string DonorAlt;         // запасной донор того же слота, если основного нет в игре
        public string FpDonor;          // чей префаб рук от первого лица взять (иначе — от Donor)
        public string MatName;
        public string NameKey, DescKey;
        public string Doll, DollMask;   // pd_… без _F/_dmg и имя маски куклы; пусто — остаётся кукла донора (пока не нарисована)
        public float Warmth, Wind, Water, Toughness, Sprint, WeightKg, MaxHp;
        public float DailyDecay, FreezePerHour, DryPerHour, DryNoFirePerHour, DecayInside, DecayOutside;
        public int RepairMinutes, RepairPercent, HarvestMinutes;
        public int[] HarvestUnits;      // null — количество единиц остаётся донорским
        public Req[] RepairGear;        // свои материалы ремонта; null — донорские
        public Req[] HarvestGear;       // своя выдача с разборки; null — донорская (тогда работают HarvestUnits)
        public bool RatesFromDonor;     // влагозащиту, намокание, сушку и износ не задавать: брать у донора целиком
        public double CraftMinutes;     // колонка K таблицы, в минутах
        public Req[] CraftReq;
        public bool SetInspect;         // задавать ли углы/смещение осмотра (иначе — от донора)
        public bool BindInspectMeshes = true; // привязать свои узлы Mesh/MeshInspectMode осмотра (false — как скопировалось у донора)
        public Vector3? InspectAnglesFix; // свои углы осмотра вместо донорских (масштаб и смещение остаются донорскими)
        public float? InspectScaleFix;    // свой масштаб осмотра вместо донорского
        public Vector3 InspectAngles;   // стартовые углы модели в осмотре (поле Inspect.m_Angles)
        public Vector3 InspectOffset;   // смещение модели в осмотре (m_Offset), центр вращения
        public float InspectScale = 1f; // масштаб модели в осмотре (m_Scale)
    }

    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;

    static string V(Vector3 v) => $"({v.x:0.##},{v.y:0.##},{v.z:0.##})";

    /// <summary>Созданные чертежи: их надо возвращать в m_AllBlueprints после каждой чистки игры.</summary>
    static readonly List<BlueprintData> _bps = new List<BlueprintData>();
    static readonly Dictionary<string, BlueprintData> _bpsByKey = new Dictionary<string, BlueprintData>();
    static readonly Dictionary<string, GearItemData> _datas = new Dictionary<string, GearItemData>();
    static readonly Dictionary<string, GearItem> _live = new Dictionary<string, GearItem>();
    internal static bool IsOurs(BlueprintData bp) => bp != null && _bps.Contains(bp);
    internal static BlueprintData BlueprintOf(string key) => _bpsByKey.TryGetValue(key, out var bp) && bp != null ? bp : null;
    internal static GearItem ItemOf(string key) => _live.TryGetValue(key, out var gi) && gi != null ? gi : null;
    internal static void EnsureIn(BlueprintManager mgr)
    {
        var all = mgr?.m_AllBlueprints;
        if (all == null) return;
        foreach (var bp in _bps) if (bp != null && !all.Contains(bp)) all.Add(bp);
    }

    static Dictionary<string, string> guids;
    internal static string GuidOf(string address)
    {
        if (guids == null)
        {
            guids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var path = Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "Purgatory", "guids.txt");
                if (File.Exists(path))
                    foreach (var line in File.ReadAllLines(path))
                    {
                        int i = line.IndexOf('=');
                        if (i > 0) guids[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                else Log.Warning("PUR одежда: нет " + path);
            }
            catch (Exception ex) { Log.Warning("PUR одежда: guids.txt — " + ex.Message); }
        }
        return guids.TryGetValue(address, out var g) ? g : null;
    }

    internal static Texture2D Tex(string key) => Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)key).WaitForCompletion();

    public static bool BuildAll()
    {
        bool ok = true;
        foreach (var s in Specs()) if (Ensure(s.Key) == null) ok = false;
        return ok;
    }

    /// <summary>Перед выдачей: префаб мог прийти без компонентов после выгрузки бандла — достраиваем.</summary>
    internal static void EnsureAll()
    {
        foreach (var s in Specs()) Ensure(s.Key);
    }

    internal static GearItem Ensure(string key)
    {
        var spec = Find(key);
        if (spec == null) return null;
        if (_live.TryGetValue(key, out var gi) && gi != null)
        {
            if (!_bpsByKey.TryGetValue(key, out var bpAlive) || bpAlive == null)
            {
                bpAlive = BuildBlueprint(spec, gi);
                if (bpAlive != null) _bpsByKey[key] = bpAlive;
            }
            Repoint(key);
            return gi;
        }
        Build(spec);
        return _live.TryGetValue(key, out gi) && gi != null ? gi : null;
    }

    static Spec Find(string key)
    {
        foreach (var s in Specs()) if (s.Key == key) return s;
        return null;
    }

    /// <summary>Чертёж держит ссылку на компонент префаба: после пересборки направляем на живой.</summary>
    static void Repoint(string key)
    {
        if (_bpsByKey.TryGetValue(key, out var bp) && bp != null && _live.TryGetValue(key, out var gi) && gi != null)
            bp.m_CraftedResultGear = gi;
    }

    static Spec[] Specs() => new[]
    {
        // Вкладыши: слот носков, цифры из таблицы (донор — шерстяные носки). Штраф к бегу 1 % — правка
        // STRELOK 2026-12-10 (в таблице стояло 0): вкладыши давят на стопу, за это и минус.
        new Spec {
            Key = "GEAR_ImprovisedInsulatedBootLiners",
            Base = "CLTH_SHO_ImprovisedInsulatedBootLiners", Noun = "ImprovisedInsulatedBootLiners",
            Donor = "GEAR_WoolSocks", MatName = "Chi_BootLiners_Mat",
            NameKey = "CHI_IBL_NAME", DescKey = "CHI_IBL_DESC",
            Doll = "pd_ImprovisedInsulatedBootLiners", DollMask = "pd_ImprovisedInsulatedBootLiners_M_blend",
            SetInspect = true, InspectAngles = new Vector3(180f, 270f, -180f), InspectOffset = Vector3.zero, InspectScale = 0.6f,
            Warmth = 1.5f, Wind = 0.5f, Water = 0.10f, Toughness = 1f, Sprint = 1f, WeightKg = 0.5f, MaxHp = 75f,
            DailyDecay = 0.1f, FreezePerHour = 40f, DryPerHour = 33f, DryNoFirePerHour = 15f, DecayInside = 0.25f, DecayOutside = 1f,
            RepairMinutes = 90, RepairPercent = 55, HarvestMinutes = 40,
            RepairGear = new[] { new Req("GEAR_Cloth", 1), new Req("GEAR_PtarmiganFeathers", 2) },
            HarvestGear = new[] { new Req("GEAR_Cloth", 2), new Req("GEAR_PtarmiganFeathers", 2) },
            CraftMinutes = 480, CraftReq = new[] { new Req("GEAR_Cloth", 8), new Req("GEAR_PtarmiganFeathers", 10) },
        },
        // Ватники: слот кальсон, донор — термобельё.
        new Spec {
            Key = "GEAR_ImprovisedInsulatedUnderwear",
            Base = "CLTH_LEG_ImprovisedInsulatedUnderwear", Noun = "ImprovisedInsulatedUnderwear",
            Donor = "GEAR_LongUnderwear", MatName = "Chi_InsulatedUnderwear_Mat",
            NameKey = "CHI_VI_NAME", DescKey = "CHI_VI_DESC",
            Doll = "pd_ImprovisedInsulatedUnderwear", DollMask = "pd_ImprovisedInsulatedUnderwear_M_blend",
            SetInspect = true, InspectAngles = new Vector3(0f, -90f, 0f), InspectOffset = Vector3.zero, InspectScale = 0.156f,
            Warmth = 1.5f, Wind = 0.5f, Water = 0.20f, Toughness = 1f, Sprint = 1f, WeightKg = 0.75f, MaxHp = 100f,
            DailyDecay = 0.1f, FreezePerHour = 40f, DryPerHour = 50f, DryNoFirePerHour = 25f, DecayInside = 0.25f, DecayOutside = 1f,
            RepairMinutes = 120, RepairPercent = 30, HarvestMinutes = 60,
            RepairGear = new[] { new Req("GEAR_Cloth", 1), new Req("GEAR_PtarmiganFeathers", 2) },
            HarvestGear = new[] { new Req("GEAR_Cloth", 3), new Req("GEAR_PtarmiganFeathers", 7) },
            CraftMinutes = 720, CraftReq = new[] { new Req("GEAR_Cloth", 16), new Req("GEAR_PtarmiganFeathers", 20) },
        },
        // Самодельная рубаха: слот кофт и футболок, донор чисел прочности и намокания — сорочка (Cotton Shirt),
        // по таблице лист ХАРАКТЕРИСТИКИ строка 5. Физическая защита 0,5 % — правка STRELOK 2026-12-10
        // (в таблице стояло 1 %; 0,5 — как у ванильных самодельных рукавиц и шапки). Модель осмотра —
        // «ImprovisedShirt2 (2).blend», дроп — своя модель из «ImprovisedShirtDrop.blend» (28.11),
        // куклы pd_ — свои (28.11); иконки и значка пока нет.
        new Spec {
            Key = "GEAR_ImprovisedShirt",
            Base = "CLTH_TOR_ImprovisedShirt", Noun = "ImprovisedShirt",
            Donor = "GEAR_CottonShirt", MatName = "Chi_ImprovisedShirt_Mat",
            NameKey = "CHI_SH_NAME", DescKey = "CHI_SH_DESC",
            Doll = "pd_ImprovisedShirt", DollMask = "pd_ImprovisedShirt_M_blend",
            RatesFromDonor = true,
            Warmth = 0.5f, Wind = 0.5f, Water = 0f, Toughness = 0.5f, Sprint = 0f, WeightKg = 0.25f, MaxHp = 75f,
            RepairMinutes = 60, RepairPercent = 40, HarvestMinutes = 10,
            RepairGear = new[] { new Req("GEAR_Cloth", 1) },
            HarvestGear = new[] { new Req("GEAR_Cloth", 4) },
            CraftMinutes = 360, CraftReq = new[] { new Req("GEAR_Cloth", 12) },
        },
        // Пуховик: слот кофт и футболок, донор — шерстяной свитер.
        new Spec {
            Key = "GEAR_ImprovisedInsulatedJacket",
            Base = "CLTH_TOR_ImprovisedInsulatedJacket", Noun = "ImprovisedInsulatedJacket",
            Donor = "GEAR_WoolSweater", MatName = "Chi_InsulatedJacket_Mat",
            NameKey = "CHI_PJ_NAME", DescKey = "CHI_PJ_DESC",
            Doll = "pd_ImprovisedInsulatedJacket", DollMask = "pd_ImprovisedInsulatedJacket_M_blend",
            // Осмотр: донор (шерстяной свитер) стоит с углами (0, 165, 0); по фиксации окна модели (06.12)
            // нужно повернуть на −77° вокруг Y — 165 − 77 = 88, затем ещё на +180° (STRELOK) — итого 268.
            InspectAnglesFix = new Vector3(0f, 268f, 0f),
            Warmth = 1.5f, Wind = 2f, Water = 0.10f, Toughness = 1f, Sprint = 2f, WeightKg = 1f, MaxHp = 150f,
            DailyDecay = 0.1f, FreezePerHour = 40f, DryPerHour = 50f, DryNoFirePerHour = 25f, DecayInside = 0.25f, DecayOutside = 1f,
            RepairMinutes = 180, RepairPercent = 30, HarvestMinutes = 90,
            RepairGear = new[] { new Req("GEAR_Cloth", 2), new Req("GEAR_PtarmiganFeathers", 3) },
            HarvestGear = new[] { new Req("GEAR_Cloth", 4), new Req("GEAR_PtarmiganFeathers", 10) },
            CraftMinutes = 960, CraftReq = new[] { new Req("GEAR_Cloth", 24), new Req("GEAR_PtarmiganFeathers", 30) },
        },
        // Пуховые рукавицы: слот рук, донор — шерстяные варежки (по таблице).
        new Spec {
            Key = "GEAR_ImprovisedInsulatedMittens",
            Base = "CLTH_GLV_ImprovisedInsulatedMittens", Noun = "ImprovisedInsulatedMittens",
            Donor = "GEAR_Mittens", FpDonor = "GEAR_ImprovisedMittens", MatName = "Chi_InsulatedMittens_Mat",
            NameKey = "CHI_IM_NAME", DescKey = "CHI_IM_DESC",
            Doll = "pd_ImprovisedInsulatedMittens", DollMask = "pd_ImprovisedInsulatedMittens_M_blend",
            Warmth = 1.5f, Wind = 0.5f, Water = 0.10f, Toughness = 1f, Sprint = 2f, WeightKg = 0.25f, MaxHp = 100f,
            DailyDecay = 0.1f, FreezePerHour = 40f, DryPerHour = 33f, DryNoFirePerHour = 15f, DecayInside = 0.25f, DecayOutside = 1f,
            RepairMinutes = 90, RepairPercent = 50, HarvestMinutes = 20,
            RepairGear = new[] { new Req("GEAR_Cloth", 1), new Req("GEAR_PtarmiganFeathers", 2) },
            HarvestGear = new[] { new Req("GEAR_Cloth", 2), new Req("GEAR_PtarmiganFeathers", 4) },
            CraftMinutes = 240, CraftReq = new[] { new Req("GEAR_Cloth", 4), new Req("GEAR_PtarmiganFeathers", 8) },
        },
        // Пуховый подшлемник: слот головы, донор — шерстяная шапка (Wool Toque): носить можно и в нижний,
        // и в верхний слой головы, поэтому подшлемник тоже встаёт в оба и два сразу (решение STRELOK 2026-11-19).
        // Намокание, сушка и износ — тоже её (по той же просьбе; цифры попадают в лог при сборке).
        new Spec {
            Key = "GEAR_ImprovisedInsulatedHat",
            Base = "CLTH_HED_ImprovisedInsulatedHat", Noun = "ImprovisedInsulatedHat",
            Donor = "GEAR_BasicWoolHat", DonorAlt = "GEAR_Toque", MatName = "Chi_InsulatedHat_Mat",
            NameKey = "CHI_IH_NAME", DescKey = "CHI_IH_DESC",
            Doll = "pd_ImprovisedInsulatedHat", DollMask = "pd_ImprovisedInsulatedHat_M_blend",
            RatesFromDonor = true, InspectAnglesFix = new Vector3(0f, 180f, 0f), InspectScaleFix = 0.54f,
            Warmth = 1.5f, Wind = 1f, Water = 0.10f, Toughness = 1f, Sprint = 0f, WeightKg = 0.25f, MaxHp = 80f,
            RepairMinutes = 60, RepairPercent = 50, HarvestMinutes = 20,
            RepairGear = new[] { new Req("GEAR_Cloth", 1), new Req("GEAR_PtarmiganFeathers", 1) },
            HarvestGear = new[] { new Req("GEAR_Cloth", 2), new Req("GEAR_PtarmiganFeathers", 3) },
            CraftMinutes = 180, CraftReq = new[] { new Req("GEAR_Cloth", 4), new Req("GEAR_PtarmiganFeathers", 6) },
        },
        // Портянки: слот носков, донор — спортивные носки (GEAR_CottonSocks). Одна модель «Mesh»; привязку
        // узлов осмотра не задаём — как было в FootWraps.cs (у донора их не копируем). Чертёж — копия
        // самодельных рукавиц: 4 тряпки + швейный набор, 15 мин. Физическая защита 0,5 % — с самого начала.
        new Spec {
            Key = "GEAR_ImprovisedFootWraps", DoneName = "портянки",
            Base = "CLTH_SHO_ImprovisedFootWraps", Noun = "ImprovisedFootWraps",
            Donor = "GEAR_CottonSocks", MatName = "Chi_FootWraps_Mat",
            NameKey = "CHI_FT_NAME", DescKey = "CHI_FT_DESC",
            Doll = "pd_ImprovisedFootWraps", DollMask = "pd_ImprovisedFootWraps_M_blend",
            BindInspectMeshes = false,
            Warmth = 0.5f, Wind = 0.3f, Water = 0f, Toughness = 0.5f, Sprint = 0f, WeightKg = 0.2f, MaxHp = 40f,
            DailyDecay = 0.25f, FreezePerHour = 40f, DryPerHour = 40f, DryNoFirePerHour = 15f, DecayInside = 0.75f, DecayOutside = 1f,
            // В объекте 60 мин: швейный набор (поправка инструмента ×0,5) даёт 30 мин на экране; у другого
            // инструмента своя поправка, поэтому общий расчёт игры не перебиваем (STRELOK 23.12).
            RepairMinutes = 60, RepairPercent = 75, HarvestMinutes = 10,
            CraftMinutes = 15, CraftReq = new[] { new Req("GEAR_Cloth", 4) },
        },
        // Самодельные кальсоны: слой ног, донор — термобельё (GEAR_LongUnderwear). Две модели: «Mesh» — сложенная
        // на земле, «MeshInspectMode» — развёрнутая в осмотре. Чертёж — 8 тряпок, 4 ч. Физическая защита 0,5 % —
        // правка STRELOK 2026-12-10 (было 0, в таблице тоже 0).
        new Spec {
            Key = "GEAR_ImprovisedUnderwear", DoneName = "кальсоны",
            Base = "CLTH_LEG_ImprovisedUnderwear", Noun = "ImprovisedUnderwear",
            Donor = "GEAR_LongUnderwear", MatName = "Chi_Underwear_Mat",
            NameKey = "CHI_UW_NAME", DescKey = "CHI_UW_DESC",
            Doll = "pd_ImprovisedUnderwear", DollMask = "pd_ImprovisedUnderwear_M_blend",
            Warmth = 0.7f, Wind = 0.3f, Water = 0.05f, Toughness = 0.5f, Sprint = 0f, WeightKg = 0.25f, MaxHp = 50f,
            DailyDecay = 0.1f, FreezePerHour = 40f, DryPerHour = 33f, DryNoFirePerHour = 15f, DecayInside = 0.25f, DecayOutside = 1f,
            // Тоже 60 мин в объекте: та же поправка инструмента ×0,5 даёт 30 мин на экране.
            RepairMinutes = 60, RepairPercent = 40, HarvestMinutes = 20, HarvestUnits = new[] { 4 },
            CraftMinutes = 240, CraftReq = new[] { new Req("GEAR_Cloth", 8) },
        },
    };

    static void Build(Spec s)
    {
        try
        {
            var go = Figurine.LoadGo(s.Key);
            var donor = Figurine.LoadGo(s.Donor);
            if (donor == null && !string.IsNullOrEmpty(s.DonorAlt))
            {
                donor = Figurine.LoadGo(s.DonorAlt);
                if (donor != null) Log.Warning($"PUR {s.Key}: донора {s.Donor} нет — взял запасного {s.DonorAlt}");
            }
            if (go == null || donor == null) { Log.Warning($"PUR {s.Key}: нет префаба ({go?.name} / {donor?.name})"); return; }
            var gi = go.GetComponent<GearItem>();
            if (gi != null)
            {
                _live[s.Key] = gi;
                if (!_bpsByKey.TryGetValue(s.Key, out var bpAlive) || bpAlive == null)
                {
                    bpAlive = BuildBlueprint(s, gi);
                    if (bpAlive != null) _bpsByKey[s.Key] = bpAlive;
                }
                Repoint(s.Key);
                return;
            }
            var dGi = donor.GetComponent<GearItem>();
            if (dGi == null) { Log.Warning($"PUR {s.Key}: у донора {s.Donor} нет GearItem"); return; }
            var dCi = donor.GetComponent<ClothingItem>();
            var dIns = donor.GetComponent<Inspect>();
            if (dIns != null) Log.Msg($"PUR донор {s.Donor}: осмотр angles={V(dIns.m_Angles)} offset={V(dIns.m_Offset)} scale={V(dIns.m_Scale)} dist={dIns.m_DistanceFromCamera:0.##}");
            var dRp = donor.GetComponent<Repairable>();
            var dHv = donor.GetComponent<Harvest>();

            // Данные и иконка — один раз: при пересборке после выгрузки бандла берём те же, иначе в сохранении чужая вещь.
            var rebuild = _datas.TryGetValue(s.Key, out _);
            if (!_datas.TryGetValue(s.Key, out var data) || data == null)
            {
                data = MakeData(s, dGi); // данные могли выгрузиться — создаём заново
                _datas[s.Key] = data;
            }
            if (data == null) return;

            var renderers = ApplyMaterial(s, donor, go);

            gi = go.AddComponent<GearItem>();
            Figurine.Copy(dGi, gi);
            gi.m_GearItemData = data;
            gi.m_MeshRenderers = new Il2CppArray.Il2CppReferenceArray<MeshRenderer>(renderers);
            gi.m_SkinnedMeshRenderers = new Il2CppArray.Il2CppReferenceArray<SkinnedMeshRenderer>(0);

            MakeClothing(s, go, dCi, gi);
            if (dRp != null) MakeRepairable(s, go, dRp, gi);
            if (dHv != null) MakeHarvest(s, go, dHv, gi);
            if (dIns != null) MakeInspect(s, go, dIns, gi);
            AttachHover(donor, go);

            _live[s.Key] = gi;
            ConsoleGear.Register(s.Key);
            Bundle.Register(GuidOf(s.Key), () => Ensure(s.Key));
            var bp = _bpsByKey.TryGetValue(s.Key, out var old) && old != null ? old : BuildBlueprint(s, gi);
            if (bp != null) _bpsByKey[s.Key] = bp;
            Repoint(s.Key);
            var done = string.IsNullOrEmpty(s.DoneName)
                ? $"PUR {s.Key}: готов (чертёж {bp?.name})"
                : $"PUR {s.DoneName}: готовы ({gi.name}, чертёж {bp?.name})";
            Log.Msg(done + (rebuild ? " — достроил после выгрузки бандла" : ""));
        }
        catch (Exception ex) { Log.Error($"PUR {s.Key}: " + ex); }
    }

    /// <summary>Материал: шейдер повреждений донора и наши текстуры; возвращает рендеры обеих моделей.</summary>
    static MeshRenderer[] ApplyMaterial(Spec s, GameObject donor, GameObject go)
    {
        // Материал: шейдер повреждений донора + наши текстуры (обычная, порванная, маска перехода).
        var mat = new Material(donor.GetComponentInChildren<Renderer>(true).sharedMaterial) { name = s.MatName };
        mat.SetTexture("_MainTex", Tex(s.Base));
        mat.SetTexture("_dmg_texture", Tex(s.Base + "_dmg"));
        mat.SetTexture("_blendmap", Tex(s.Base + "_blend"));
        CleanDonorNoise(mat);
        DumpMaterial(s.MatName, mat);
        var renderers = go.GetComponentsInChildren<MeshRenderer>(true); // обе модели: на земле и осмотр
        foreach (var r in renderers) r.sharedMaterial = mat;
        ParkaSleeves.UseMaterial(s.Key, mat); // тот же материал — на руки от первого лица
        return renderers;
    }

    /// <summary>Донорский материал тащит свою «грязь»: шумовую карту `_DetailOverlay` с отрицательной
    /// силой и отрицательным тайлингом (у пуховика −0.11 / −3.37, у рукавиц −0.18 / −2.33) и чёрный
    /// `_Color`. Поверх своей фактуры это и даёт чёрные пятна, хотя сама текстура светлая
    /// (2026-11-18, STRELOK: «выглядят прям чёрными»). Накладку гасим силой 0, карты не обнуляем —
    /// без текстуры шейдер подставит неопределённое значение.</summary>
    internal static void CleanDonorNoise(Material mat)
    {
        try
        {
            void F(string n, float v) { if (mat.HasProperty(n)) mat.SetFloat(n, v); }
            F("_DetailStrength", 0f);
            F("_DetailTiling", 1f);
            F("_blend_amt", 0f);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            var one = new Vector2(1f, 1f);
            var zero = new Vector2(0f, 0f);
            foreach (var map in new[] { "_MainTex", "_dmg_texture", "_blendmap" })
            {
                if (!mat.HasProperty(map)) continue;
                mat.SetTextureScale(map, one);
                mat.SetTextureOffset(map, zero);
            }
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR материал, чистка донорских карт: " + ex.Message); }
    }

    /// <summary>Разбор «почему в игре грязно»: материал клонирован с донора, поэтому кроме наших трёх
    /// карт в нём остаются чужие (`_DetailOverlay`, `_BumpMap` и их сила). Печатаем ВСЁ, что видит
    /// шейдер: каждую карту с именем текстуры, каждый цвет и число — один раз на вещь.</summary>
    static readonly HashSet<string> dumpedMaterials = new HashSet<string>();
    internal static void DumpMaterial(string label, Material mat)
    {
        if (!dumpedMaterials.Add(label)) return;
        try
        {
            var sb = new StringBuilder();
            sb.Append($"PUR материал {label}: шейдер '{mat.shader?.name}'");
            var sh = mat.shader;
            if (sh != null)
            {
                int count = 0;
                try { count = sh.GetPropertyCount(); } catch { count = 0; }
                for (var i = 0; i < count; i++)
                {
                    string name = null;
                    var type = "?";
                    try { name = sh.GetPropertyName(i); type = sh.GetPropertyType(i).ToString(); } catch { continue; }
                    if (string.IsNullOrEmpty(name)) continue;
                    try
                    {
                        if (type == "Texture")
                        {
                            var tex = mat.GetTexture(name);
                            sb.Append($" | {name}='{(tex != null ? tex.name : "-")}'");
                        }
                        else if (type == "Color")
                        {
                            var c = mat.GetColor(name);
                            sb.Append($" | {name}=rgba({c.r:0.###},{c.g:0.###},{c.b:0.###},{c.a:0.###})");
                        }
                        else if (type == "Vector")
                        {
                            var v = mat.GetVector(name);
                            sb.Append($" | {name}=vec({v.x:0.###},{v.y:0.###},{v.z:0.###},{v.w:0.###})");
                        }
                        else
                        {
                            sb.Append($" | {name}={mat.GetFloat(name):0.###}");
                        }
                    }
                    catch { sb.Append($" | {name}=?({type})"); }
                }
            }
            sb.Append(" | renderQueue=").Append(mat.renderQueue);
            PurgatoryMod.Log.Msg(sb.ToString());
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR материал, разбор: " + ex.Message); }
    }

    /// <summary>Данные предмета: имя, ссылка, вес, прочность, износ, значки вкладки, иконка.</summary>
    static GearItemData MakeData(Spec s, GearItem dGi)
    {
        var donor = dGi.m_GearItemData;
        if (donor == null) { Log.Warning($"PUR {s.Key}: у донора нет данных"); return null; }
        var data = UnityEngine.Object.Instantiate(donor);
        data.name = "GearItemData_" + s.Noun;
        data.m_PrefabReference = new AssetReferenceGearItem(GuidOf(s.Key));
        data.m_LocalizedName = Figurine.Loc(s.NameKey);
        data.m_LocalizedDescription = Figurine.Loc(s.DescKey);
        // Название по состоянию («новое» → «изодранное») игра берёт по типу таблицы состояний.
        // У клона донора тип обычно уже Clothing; проверяем, что слово действительно подставляется.
        var oldCond = data.m_ConditionType;
        data.m_ConditionType = ConditionTableType.Clothing;
        string n95, n50, n5;
        try { n95 = data.GetDisplayNameWithCondition(0.95f, null); } catch (Exception ex) { n95 = "ошибка " + ex.GetType().Name; }
        try { n50 = data.GetDisplayNameWithCondition(0.50f, null); } catch (Exception ex) { n50 = "ошибка " + ex.GetType().Name; }
        try { n5 = data.GetDisplayNameWithCondition(0.05f, null); } catch (Exception ex) { n5 = "ошибка " + ex.GetType().Name; }
        Log.Msg($"PUR NAME {s.Key}: тип {oldCond}→{data.m_ConditionType}; 95%='{n95}'; 50%='{n50}'; 5%='{n5}'");
        data.m_BaseWeight = ItemWeight.FromKilograms(s.WeightKg);
        data.m_MaxHP = s.MaxHp;
        if (!s.RatesFromDonor) data.m_DailyHPDecay = s.DailyDecay; // иначе износ хранения остаётся донорским
        // Значок вкладки одежды: целый, рваный и маска (cf_…). Нет картинки — оставляем донорский, чтобы вкладка не пустовала.
        var cfMain = GuidOf("cf_" + s.Noun);
        if (cfMain != null)
        {
            data.m_CoverFlowMainTexture = new AssetReferenceTexture2D(cfMain);
            data.m_CoverFlowDamageTexture = new AssetReferenceTexture2D(GuidOf("cf_" + s.Noun + "_dmg"));
            data.m_CoverFlowBlendTexture = new AssetReferenceTexture2D(GuidOf("cf_" + s.Noun + "_blend"));
        }
        else Log.Msg($"PUR {s.Key}: значка вкладки cf_{s.Noun} пока нет — остался донорский");
        var iconTex = Tex("ico_GearItem__" + s.Noun);
        if (iconTex != null) Figurine.SetIcon(data, iconTex);
        else Log.Msg($"PUR {s.Key}: иконки ico_GearItem__{s.Noun} пока нет — осталась донорская");
        UnityEngine.Object.DontDestroyOnLoad(data);
        return data;
    }

    /// <summary>Одежда: слот и слои от донора, цифры из таблицы, кукла.</summary>
    static void MakeClothing(Spec s, GameObject go, ClothingItem dCi, GearItem gi)
    {
        var ci = go.AddComponent<ClothingItem>();
        Figurine.Copy(dCi, ci); // слот и слои — от донора
        ApplyFpPrefab(s, ci);   // модель рук: у шерстяных варежек скин на 22 кости, нам нужен полный
        ci.m_Warmth = s.Warmth;
        ci.m_Windproof = s.Wind;
        ci.m_Toughness = s.Toughness;
        ci.m_SprintBarReductionPercent = s.Sprint;
        ci.m_WarmthWhenWet = 0f;
        if (s.RatesFromDonor)
        {
            // Намокание, сушка и износ — как у донора (STRELOK 2026-11-19): поля уже скопированы вместе с компонентом.
            Log.Msg($"PUR {s.Key}: донор {s.Donor} — слои {ci.m_MinLayer}..{ci.m_MaxLayer}, влагозащита {ci.m_Waterproofness:0.##} %, " +
                    $"намокание {ci.m_FreezePercentPerHour:0.##} %/ч, сушка {ci.m_DryPercentPerHour:0.##}/{ci.m_DryPercentPerHourNoFire:0.##} %/ч, " +
                    $"износ хранение {gi.m_GearItemData?.m_DailyHPDecay:0.###}, внутри {ci.m_DailyHPDecayWhenWornInside:0.###}, снаружи {ci.m_DailyHPDecayWhenWornOutside:0.###}");
        }
        else
        {
            ci.m_Waterproofness = s.Water;
            ci.m_FreezePercentPerHour = s.FreezePerHour;
            ci.m_DryPercentPerHour = s.DryPerHour;
            ci.m_DryPercentPerHourNoFire = s.DryNoFirePerHour;
            ci.m_DailyHPDecayWhenWornInside = s.DecayInside;
            ci.m_DailyHPDecayWhenWornOutside = s.DecayOutside;
        }
        ci.m_PaperDollTextureName = string.IsNullOrEmpty(s.Doll) ? dCi.m_PaperDollTextureName : s.Doll; // игра добавляет _F, _dmg, _dmg_F
        ci.m_PaperDollBlendmapName = string.IsNullOrEmpty(s.DollMask) ? dCi.m_PaperDollBlendmapName : s.DollMask;
        if (string.IsNullOrEmpty(s.Doll)) Log.Msg($"PUR {s.Key}: кукла пока донорская ({ci.m_PaperDollTextureName})");
        // Цифры, которые видит игрок в карточке, — строкой в лог: правки вида «физзащита 0,5», «штраф бега 1»
        // проверяются этой строкой, а не на глаз (2026-12-10).
        Log.Msg($"PUR {s.Key}: физзащита {ci.m_Toughness:0.##} %, штраф бега {ci.m_SprintBarReductionPercent:0.##} %, тепло {ci.m_Warmth:0.##}, ветер {ci.m_Windproof:0.##}");
        gi.m_ClothingItem = ci;
    }

    /// <summary>Модель рук от первого лица. Варежки берём с 22-костной модели рук
    /// (`FPH_ImprovisedMittens_M` через `GEAR_ImprovisedMittens`) — ровно её меш и поджимается
    /// правильно; наш `mittens.bin` собран и взвешен на те же 22 кости (2026-11-17, STRELOK).
    /// Рукава пуховика остаются на полном скелете рук — 87 костей.</summary>
    static void ApplyFpPrefab(Spec s, ClothingItem ci)
    {
        if (string.IsNullOrEmpty(s.FpDonor) || ci == null) return;
        var go = Figurine.LoadGo(s.FpDonor);
        var dci = go != null ? go.GetComponent<ClothingItem>() : null;
        if (dci == null) { Log.Warning($"PUR {s.Key}: у {s.FpDonor} нет ClothingItem — руки останутся от донора"); return; }
        var male = dci.m_FirstPersonPrefabMale;
        if (male != null && !string.IsNullOrEmpty(male.AssetGUID)) ci.m_FirstPersonPrefabMale = male;
        var female = dci.m_FirstPersonPrefabFemale;
        if (female != null && !string.IsNullOrEmpty(female.AssetGUID)) ci.m_FirstPersonPrefabFemale = female;
        Log.Msg($"PUR {s.Key}: модель рук у {s.FpDonor} (male {male?.AssetGUID}, female {female?.AssetGUID})");
    }

    /// <summary>Ремонт: как у донора, время и процент из таблицы. Свой набор материалов (RepairGear) — если таблица
    /// даёт не донорский (пуховым вещам нужен ещё пух).</summary>
    static void MakeRepairable(Spec s, GameObject go, Repairable dRp, GearItem gi)
    {
        var rp = go.AddComponent<Repairable>();
        Figurine.Copy(dRp, rp);
        rp.m_GearItem = gi;
        rp.m_DurationMinutes = s.RepairMinutes;
        rp.m_ConditionIncrease = s.RepairPercent;
        if (TryGearList(s.Key, "ремонта", s.RepairGear, out var gear, out var units))
        {
            rp.m_RequiredGear = gear;
            rp.m_RequiredGearUnits = units;
        }
        var req = new List<string>();
        for (int i = 0; i < rp.m_RequiredGear.Length && i < rp.m_RequiredGearUnits.Length; i++)
            req.Add($"{rp.m_RequiredGear[i]?.name} x{rp.m_RequiredGearUnits[i]}");
        Log.Msg($"PUR {s.Key}: ремонт — {string.Join(", ", req)}");
    }

    /// <summary>Разборка: сколько единиц и сколько минут. Свой набор (HarvestGear) — как в таблице.</summary>
    static void MakeHarvest(Spec s, GameObject go, Harvest dHv, GearItem gi)
    {
        var hv = go.AddComponent<Harvest>();
        Figurine.Copy(dHv, hv);
        if (TryGearList(s.Key, "разборки", s.HarvestGear, out var gear, out var units))
        {
            hv.m_YieldGear = gear;
            hv.m_YieldGearUnits = units;
        }
        else if (s.HarvestUnits != null) hv.m_YieldGearUnits = new Il2CppArray.Il2CppStructArray<int>(s.HarvestUnits);
        hv.m_DurationMinutes = s.HarvestMinutes;
        gi.m_Harvest = hv;
        var res = new List<string>();
        for (int i = 0; i < hv.m_YieldGear.Length && i < hv.m_YieldGearUnits.Length; i++)
            res.Add($"{hv.m_YieldGear[i]?.name} x{hv.m_YieldGearUnits[i]}");
        Log.Msg($"PUR {s.Key}: разборка — {string.Join(", ", res)}");
    }

    /// <summary>Свой список материалов: вещи по ключам GEAR_… и их количества. false — списка нет (брать донорский)
    /// или какая-то вещь не нашлась; в этом случае вызывающий оставляет донорское.</summary>
    static bool TryGearList(string key, string what, Req[] req, out Il2CppArray.Il2CppReferenceArray<GearItem> gear, out Il2CppArray.Il2CppStructArray<int> units)
    {
        gear = null;
        units = null;
        if (req == null || req.Length == 0) return false;
        gear = new Il2CppArray.Il2CppReferenceArray<GearItem>(req.Length);
        units = new Il2CppArray.Il2CppStructArray<int>(req.Length);
        for (int i = 0; i < req.Length; i++)
        {
            var g = Figurine.LoadGo(req[i].Gear);
            var item = g != null ? g.GetComponent<GearItem>() : null;
            if (item == null) { Log.Warning($"PUR {key}: нет {req[i].Gear} для {what} — остаётся донорский набор"); return false; }
            gear[i] = item;
            units[i] = req[i].Count;
        }
        return true;
    }

    /// <summary>Осмотр: свои модели и, если задано в таблице, углы, смещение, масштаб.</summary>
    static void MakeInspect(Spec s, GameObject go, Inspect dIns, GearItem gi)
    {
        var ins = go.AddComponent<Inspect>();
        Figurine.Copy(dIns, ins);
        if (s.BindInspectMeshes)
        {
            ins.m_NormalMesh = go.transform.Find("Mesh")?.gameObject;              // копия указывала бы на модели донора
            ins.m_InspectModeMesh = go.transform.Find("MeshInspectMode")?.gameObject;
        }
        if (s.InspectAnglesFix.HasValue)
        {
            // STRELOK в окне model-viewer меряет, как вещь стоит в игре, и каким поворотом это лечится.
            // Масштаб и смещение — донорские, меняем только стартовые углы.
            Log.Msg($"PUR {s.Key}: осмотр — углы донора {V(dIns.m_Angles)}, ставим {V(s.InspectAnglesFix.Value)} (масштаб {V(dIns.m_Scale)}, смещение {V(dIns.m_Offset)})");
            ins.m_Angles = s.InspectAnglesFix.Value;
        }
        if (s.InspectScaleFix.HasValue)
        {
            // Масштаб осмотра: у подшлемника длинные завязки, в донорском масштабе вещь занимала весь экран (STRELOK 2026-11-19).
            Log.Msg($"PUR {s.Key}: осмотр — масштаб донора {V(dIns.m_Scale)}, ставим {s.InspectScaleFix.Value:0.##}");
            ins.m_Scale = Vector3.one * s.InspectScaleFix.Value;
        }
        if (s.SetInspect)
        {
            ins.m_Angles = s.InspectAngles;   // стартовый разворот модели в осмотре
            ins.m_Offset = s.InspectOffset;   // центр вращения: смещение модели от камеры
            ins.m_Scale = Vector3.one * s.InspectScale;
            Log.Msg($"PUR {s.Key}: осмотр angles={V(ins.m_Angles)} offset={V(ins.m_Offset)} scale={V(ins.m_Scale)}");
        }
        gi.m_Inspect = ins;
    }

    /// <summary>Значки наведения — копией с донора.</summary>
    static void AttachHover(GameObject donor, GameObject go)
    {
        var hover = donor.GetComponent<HoverIconsToShow>();
        if (hover != null) Figurine.Copy(hover, go.AddComponent<HoverIconsToShow>());
    }

    static BlueprintData BuildBlueprint(Spec s, GearItem gi)
    {
        BlueprintData src = null;
        foreach (var b in BlueprintManager.Instance.m_AllBlueprints) if (b != null && b.name == SourceBlueprint) src = b;
        if (src == null) { Log.Warning($"PUR {s.Key}: нет чертежа самодельных рукавиц"); return null; }
        var bp = UnityEngine.Object.Instantiate(src); // швейный набор, где угодно
        bp.name = "BLUEPRINT_" + s.Key;
        bp.m_CraftedResultGear = gi;
        bp.m_CraftedResultCount = 1;
        var req = new Il2CppArray.Il2CppReferenceArray<BlueprintData.RequiredGearItem>(s.CraftReq.Length);
        for (int i = 0; i < req.Length; i++)
        {
            var g = Figurine.LoadGo(s.CraftReq[i].Gear);
            if (g == null) { Log.Warning($"PUR {s.Key}: нет ингредиента {s.CraftReq[i].Gear}"); return null; }
            req[i] = new BlueprintData.RequiredGearItem { m_Item = g.GetComponent<GearItem>(), m_Count = s.CraftReq[i].Count };
        }
        bp.m_RequiredGear = req;
        var craftIcon = GuidOf("ico_CraftItem__" + s.Noun);
        if (craftIcon != null) bp.m_CraftingIcon = new AssetReferenceTexture2D(craftIcon);
        else Log.Msg($"PUR {s.Key}: значка крафта ico_CraftItem__{s.Noun} пока нет — остался донорский");
        // Время — колонка K таблицы; игра показывает m_DurationMinutes со своим множителем (CraftTime).
        bp.m_DurationMinutes = CraftTime.Minutes(bp, s.CraftMinutes);
        _bps.Add(bp);
        Figurine.FinishBlueprint(bp);
        return bp;
    }
}
