using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Il2Cpp;
using Il2CppTLD.Gear;
using Il2CppTLD.IntBackedUnit;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Il2CppArray = Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace Purgatory;

/// <summary>
/// Самодельный спальный мешок — лежанка (Bed), не одежда: две модели (свёрнутая — дроп и осмотр, разложенная —
/// на земле). Цифры — из таблицы «Purgatory Clothing Stats»; чего в таблице нет, берётся с донора
/// GEAR_BedRoll_Down (улучшенный пуховый спальник) по решению STRELOK, по одной.
/// </summary>
static partial class Bedroll
{
    internal const string Key = "GEAR_ImprovisedBedRoll";
    const string DonorKey = "GEAR_BedRoll_Down";
    const string VanillaKey = "GEAR_BedRoll";
    const string NameKey = "CHI_BR_NAME", DescKey = "CHI_BR_DESC";
    const string RolledTex = "GEAR_ImprovisedBedRoll_dif", PlacedTex = "GEAR_ImprovisedBedRollPlaced_dif";
    // Свои картинки износа и маски (2026-11-14); маска названа без «_dif», как у STRELOK в «Готовых файлах».
    const string RolledDmgTex = "GEAR_ImprovisedBedRoll_dif_dmg", RolledBlendTex = "GEAR_ImprovisedBedRoll_blend";
    const string PlacedDmgTex = "GEAR_ImprovisedBedRollPlaced_dif_dmg", PlacedBlendTex = "GEAR_ImprovisedBedRollPlaced_blend";

    // Таблица, лист ХАРАКТЕРИСТИКИ, строка «Самодельный спальный мешок»: тепло 8, вес 1,1 кг, прочность 250,
    // износ в день 0,75 (лист ПОРЧА), ремонт 90 мин (как у донора — решение STRELOK 2026-11-08) / 30 % /
    // 2 тряпки + 5 пуха, разборка 90 мин / 10 тряпок + 20 пуха.
    const float Warmth = 8f, WeightKg = 1.1f, MaxHP = 250f, DailyDecay = 0.75f;
    const int RepairMinutes = 90, HarvestMinutes = 90;
    const int RepairPercent = 30;

    // В таблице этих чисел нет — взяты с донора, каждое подтверждено STRELOK (2026-11-08).
    const float ConditionGainPerHour = 1f, RestGainPerHour = 1f, DegradeHpPerHour = 0.25f;
    const float WolfReduce = 0f, BearReduce = 0f;

    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;
    static bool built;
    static int tries;
    static BlueprintData blueprint;
    static GearItemData data; // данные и иконка — один раз; компоненты префаба достраиваются после выгрузки бандла
    static GearItem item;

    internal static BlueprintData Blueprint => blueprint;

    /// <summary>Из <see cref="PurgatoryMod.OnUpdate"/>: каталог DLC с донором подключается не сразу — пробуем снова.</summary>
    public static void Process()
    {
        if (built) return;
        if (tries++ > 60) return; // полминуты попыток — дальше не мешаем логу
        try { built = Build(); }
        catch (Exception ex) { Log.Error("PUR спальник: " + ex); built = true; }
    }

    static bool Build()
    {
        var go = Figurine.LoadGo(Key);
        var donor = Figurine.LoadGo(DonorKey);
        if (go == null || donor == null) return false; // каталог DLC ещё не подключён
        var live = go.GetComponent<GearItem>();
        if (live != null)
        {
            item = live;
            if (blueprint == null) blueprint = BuildBlueprint(live);
            if (blueprint != null) blueprint.m_CraftedResultGear = live;
            return true;
        }

        var dGi = donor.GetComponent<GearItem>();
        var dBed = donor.GetComponent<Bed>();
        var dIns = donor.GetComponent<Inspect>();
        var dDeg = donor.GetComponent<DegradeOnUse>();
        var dRep = donor.GetComponent<Repairable>();
        var dHv = donor.GetComponent<Harvest>();
        if (dGi == null || dBed == null) { Log.Warning($"PUR спальник: у донора нет GearItem/Bed"); return true; }

        var rolled = go.transform.Find("BedRollMesh");
        var placed = go.transform.Find("BedRollPlacedMesh");
        var inspect = go.transform.Find("MeshInspectMode");
        if (rolled == null || placed == null) { Log.Warning("PUR спальник: в префабе нет моделей BedRollMesh/BedRollPlacedMesh"); return true; }

        ApplyMaterials(go, donor, rolled, placed);

        var rebuild = data != null;
        if (data == null) data = MakeData(go, dGi); // данные могли выгрузиться — создаём заново
        if (data == null) return false;
        var gi = MakeGear(go, dGi, data);
        item = gi;

        MakeBed(go, dBed, gi, rolled, placed);
        MakeDegrade(go, dDeg, gi);
        if (dIns != null) MakeInspect(go, dIns, gi, rolled, inspect);

        var cloth = Figurine.LoadGo("GEAR_Cloth")?.GetComponent<GearItem>();
        var down = Figurine.LoadGo("GEAR_PtarmiganFeathers")?.GetComponent<GearItem>();
        if (cloth == null || down == null) { Log.Warning("PUR спальник: нет тряпок или пуха"); return true; }

        if (dRep != null) MakeRepairable(go, dRep, gi, cloth, down);
        if (dHv != null) MakeHarvest(go, dHv, gi, cloth, down);

        ConsoleGear.Register(Key);
        Bundle.Register(Clothes.GuidOf(Key), Ensure);
        if (blueprint == null) blueprint = BuildBlueprint(gi);
        if (blueprint != null) blueprint.m_CraftedResultGear = gi;
        Log.Msg($"PUR {Key}: готов (тепло {Warmth}, вес {WeightKg}, прочность {MaxHP}, чертёж {blueprint?.name})" + (rebuild ? " — достроил после выгрузки бандла" : ""));
        return blueprint != null;
    }

    /// <summary>Перед выдачей: префаб мог прийти без компонентов после выгрузки бандла — достраиваем.</summary>
    internal static GearItem Ensure()
    {
        if (item == null || blueprint == null)
        {
            try { Build(); }
            catch (Exception ex) { Log.Error("PUR спальник: " + ex); }
        }
        if (item != null && blueprint != null) blueprint.m_CraftedResultGear = item;
        return item != null ? item : null;
    }

    /// <summary>Материалы свёрнутой и разложенной моделей: шейдер донора, свои цвет, износ и маска износа.</summary>
    static void ApplyMaterials(GameObject go, GameObject donor, Transform rolled, Transform placed)
    {
        // Шейдер — донора (износ, как у ванили), картинки — свои. До 2026-11-14 износа и маски не было: в слот износа
        // клали цвет, а маска оставалась донорская, то есть от чужого мешка.
        var dMat = donor.GetComponentInChildren<Renderer>(true)?.sharedMaterial;
        var mRolled = new Material(dMat) { name = "Chi_BedRoll_Mat" };
        var mPlaced = new Material(dMat) { name = "Chi_BedRoll_Placed_Mat" };
        SetMaps(mRolled, RolledTex, RolledDmgTex, RolledBlendTex);
        SetMaps(mPlaced, PlacedTex, PlacedDmgTex, PlacedBlendTex);
        foreach (var m in new[] { mRolled, mPlaced }) // видно, свои картинки легли или донорские
            Log.Msg($"PUR спальник: {m.name}: цвет «{m.GetTexture("_MainTex")?.name}», " +
                    $"износ «{m.GetTexture("_dmg_texture")?.name}», маска «{m.GetTexture("_blendmap")?.name}»");
        if (!mRolled.HasProperty("_dmg_texture") || !mRolled.HasProperty("_blendmap"))
            Log.Warning($"PUR спальник: у шейдера «{mRolled.shader?.name}» нет слота износа или маски");
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            r.sharedMaterial = r.transform.root == placed || r.transform == placed ? mPlaced : mRolled;
    }

    /// <summary>Цвет, износ и маска модели. Картинки нет в бандле — слот остаётся донорским.</summary>
    static void SetMaps(Material m, string color, string dmg, string blend)
    {
        var c = Clothes.Tex(color);
        if (c != null) m.SetTexture("_MainTex", c);
        var d = Clothes.Tex(dmg);
        if (d != null) m.SetTexture("_dmg_texture", d);
        var b = Clothes.Tex(blend);
        if (b != null) m.SetTexture("_blendmap", b);
    }

    /// <summary>Данные предмета: имя, ссылка, вес, прочность, износ, иконка инвентаря.</summary>
    static GearItemData MakeData(GameObject go, GearItem dGi)
    {
        var donor = dGi.m_GearItemData;
        if (donor == null) { Log.Warning("PUR спальник: у донора нет данных"); return null; }
        var data = UnityEngine.Object.Instantiate(donor);
        data.name = "GearItemData_ImprovisedBedRoll";
        data.m_PrefabReference = new AssetReferenceGearItem(Clothes.GuidOf(Key));
        data.m_LocalizedName = Figurine.Loc(NameKey);
        data.m_LocalizedDescription = Figurine.Loc(DescKey);
        data.m_BaseWeight = ItemWeight.FromKilograms(WeightKg);
        data.m_MaxHP = MaxHP;
        data.m_DailyHPDecay = DailyDecay; // лист ПОРЧА, «хранение»
        var iconTex = Clothes.Tex("ico_GearItem__ImprovisedBedRoll");
        if (iconTex != null)
        {
            var icon = ScriptableObject.CreateInstance<GearItemInventoryIconSimpleData>();
            icon.m_Icon = iconTex;
            UnityEngine.Object.DontDestroyOnLoad(icon);
            data.m_IconData = icon;
        }
        UnityEngine.Object.DontDestroyOnLoad(data);
        return data;
    }

    /// <summary>Предмет: компонент GearItem с рендерами обеих моделей.</summary>
    static GearItem MakeGear(GameObject go, GearItem dGi, GearItemData data)
    {
        var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
        var gi = go.AddComponent<GearItem>();
        Figurine.Copy(dGi, gi);
        gi.m_GearItemData = data;
        gi.m_MeshRenderers = new Il2CppArray.Il2CppReferenceArray<MeshRenderer>(renderers);
        gi.m_SkinnedMeshRenderers = new Il2CppArray.Il2CppReferenceArray<SkinnedMeshRenderer>(0);
        return gi;
    }

    /// <summary>Лежанка: тепло и прочие числа из таблицы, модели свёрнутая и разложенная.</summary>
    static void MakeBed(GameObject go, Bed dBed, GearItem gi, Transform rolled, Transform placed)
    {
        var bed = go.AddComponent<Bed>();
        Figurine.Copy(dBed, bed);
        bed.m_Bedroll = gi;
        bed.m_BedRollMesh = rolled.gameObject;
        bed.m_BedRollPlacedMesh = placed.gameObject;
        bed.m_BodyPlacementTransform = go.transform.Find("BodyPlacement");
        bed.m_WarmthBonusCelsius = Warmth;
        bed.m_ConditionPercentGainPerHour = ConditionGainPerHour;
        bed.m_UinterruptedRestPercentGainPerHour = RestGainPerHour;
        bed.m_PercentChanceReduceWolfAttackWhenSleeping = WolfReduce;
        bed.m_PercentChanceReduceBearAttackWhenSleeping = BearReduce;
        gi.m_Bed = bed;
    }

    /// <summary>Износ за час сна.</summary>
    static void MakeDegrade(GameObject go, DegradeOnUse dDeg, GearItem gi)
    {
        var deg = go.AddComponent<DegradeOnUse>();
        Figurine.Copy(dDeg, deg);
        deg.m_DegradeHP = DegradeHpPerHour;
        gi.m_DegradeOnUse = deg;
    }

    /// <summary>Осмотр: обе модели префаба.</summary>
    static void MakeInspect(GameObject go, Inspect dIns, GearItem gi, Transform rolled, Transform inspect)
    {
        var ins = go.AddComponent<Inspect>();
        Figurine.Copy(dIns, ins);
        ins.m_NormalMesh = rolled.gameObject;
        ins.m_InspectModeMesh = (inspect != null ? inspect : rolled).gameObject;
        gi.m_Inspect = ins;
        // Видно, что задаёт осмотр: углы, положение и масштаб модели от камеры.
        Log.Msg($"PUR спальник: осмотр донора — углы {ins.m_Angles}, смещение {ins.m_Offset}, масштаб {ins.m_Scale}");
    }

    /// <summary>Ремонт: две тряпки и пять пуха, 30 %, 90 минут.</summary>
    static void MakeRepairable(GameObject go, Repairable dRep, GearItem gi, GearItem cloth, GearItem down)
    {
        var rp = go.AddComponent<Repairable>();
        Figurine.Copy(dRep, rp);
        rp.m_GearItem = gi;
        rp.m_RequiredGear = new Il2CppArray.Il2CppReferenceArray<GearItem>(new[] { cloth, down });
        rp.m_RequiredGearUnits = new Il2CppArray.Il2CppStructArray<int>(new[] { 2, 5 });
        rp.m_ConditionIncrease = RepairPercent;
        rp.m_DurationMinutes = RepairMinutes;
        gi.m_Repairable = rp;
    }

    /// <summary>Разборка: десять тряпок и двадцать пуха, 90 минут.</summary>
    static void MakeHarvest(GameObject go, Harvest dHv, GearItem gi, GearItem cloth, GearItem down)
    {
        var hv = go.AddComponent<Harvest>();
        Figurine.Copy(dHv, hv);
        hv.m_YieldGear = new Il2CppArray.Il2CppReferenceArray<GearItem>(new[] { cloth, down });
        hv.m_YieldGearUnits = new Il2CppArray.Il2CppStructArray<int>(new[] { 10, 20 });
        hv.m_DurationMinutes = HarvestMinutes;
        gi.m_Harvest = hv;
    }

    /// <summary>Чертёж — копия ванильного чертежа спальника: у него уже станок, инструмент и вид результата.
    /// Состав — по таблице: 20 тряпок, 50 пуха, 1 кусок кожи.</summary>
    static BlueprintData BuildBlueprint(GearItem gi)
    {
        var mgr = BlueprintManager.Instance;
        if (mgr?.m_AllBlueprints == null) return null;
        // Образец — ванильный чертёж медвежьего спальника (решение STRELOK 2026-11-09): он всегда в меню крафта.
        // Пуховый (TFTFT) пробовали — в панель крафта не попадает.
        var src = FindSource(mgr);
        if (src == null)
        {
            Log.Warning("PUR спальник: ванильный чертёж спальника не найден — попробую позже");
            return null;
        }

        var bp = UnityEngine.Object.Instantiate(src);
        bp.name = "BLUEPRINT_" + Key;
        bp.m_CraftedResultGear = gi;
        bp.m_CraftedResultCount = 1;
        bp.m_CraftingIcon = new AssetReferenceTexture2D(Clothes.GuidOf("ico_CraftItem__ImprovisedBedRoll"));
        // Медвежий чертёж заперт, полагаясь на «в выживании замок игнорируется» — нашему режиму это не подходит:
        // снимаем замок совсем, как у чертежей одежды.
        bp.m_Locked = false;
        Log.Msg($"PUR спальник: образец {src.name}: locked={src.m_Locked} ignoreLock={src.m_IgnoreLockInSurvival} " +
                $"story={src.m_AppearsInStoryOnly} survival={src.m_AppearsInSurvivalOnly} " +
                $"режимы={(src.m_XPModesToDisable == null ? "null" : src.m_XPModesToDisable.Count.ToString())} " +
                $"место={src.m_RequiredCraftingLocation} свет={src.m_RequiresLight} огонь={src.m_RequiresLitFire}");

        ApplyCraftTemplate(bp, mgr);
        LogLeather();

        var list = MakeRequirements();
        if (list.Count < 3) { Log.Warning("PUR спальник: не все ингредиенты крафта нашлись"); return null; }
        bp.m_RequiredGear = new Il2CppArray.Il2CppReferenceArray<BlueprintData.RequiredGearItem>(list.ToArray());
        Log.Msg($"PUR спальник: чертёж по образцу {src.name}");

        FinishBlueprint(bp, mgr);
        return bp;
    }

    /// <summary>Ванильный чертёж спальника: медвежий, если есть, иначе любой другой того же вида.</summary>
    static BlueprintData FindSource(BlueprintManager mgr)
    {
        BlueprintData src = null;
        foreach (var b in mgr.m_AllBlueprints)
        {
            if (b == null || b.m_CraftedResultGear == null) continue;
            var n = b.name ?? "";
            if (!n.Contains("BedRoll", StringComparison.OrdinalIgnoreCase) || n.Contains("ImprovisedBedRoll")) continue;
            if (n.Contains("BearSkin")) { src = b; break; }
            src ??= b;
        }
        return src;
    }

    /// <summary>Условия крафта — как у самодельных рукавиц: где угодно, швейный набор или удочка.</summary>
    static void ApplyCraftTemplate(BlueprintData bp, BlueprintManager mgr)
    {
        // Где и с чем крафтить — как у одежды (самодельные рукавицы): где угодно, швейный набор или удочка.
        BlueprintData craft = null;
        foreach (var b in mgr.m_AllBlueprints)
            if (b != null && b.name != null && b.name.Contains("ImprovisedMittens")) { craft = b; break; }
        if (craft != null)
        {
            bp.m_RequiredCraftingLocation = craft.m_RequiredCraftingLocation;
            bp.m_RequiredTool = craft.m_RequiredTool;
            bp.m_OptionalTools = craft.m_OptionalTools;
            bp.m_RequiresLight = craft.m_RequiresLight;
            bp.m_RequiresLitFire = craft.m_RequiresLitFire;
            bp.m_AppliedSkill = craft.m_AppliedSkill;
            bp.m_ImprovedSkill = craft.m_ImprovedSkill;
            var tools = new List<string>();
            if (bp.m_OptionalTools != null) foreach (var t in bp.m_OptionalTools) tools.Add(t?.name ?? "—");
            Log.Msg($"PUR спальник: крафт как у {craft.name}: место={bp.m_RequiredCraftingLocation} " +
                    $"инструмент={bp.m_RequiredTool?.name} доп=[{string.Join(", ", tools)}] огонь={bp.m_RequiresLitFire}");
        }
        else Log.Warning("PUR спальник: нет образца крафта рукавиц — останутся условия медвежьего чертежа");
    }

    /// <summary>Как называются четыре кожаных предмета — видно в логе, какой выбран.</summary>
    static void LogLeather()
    {
        // Кожа: смотрим, как называются все четыре кожаных предмета — видно в логе, какой выбран.
        foreach (var n in new[] { "GEAR_Leather", "GEAR_LeatherDried", "GEAR_LeatherHide", "GEAR_LeatherHideDried" })
        {
            var g = Figurine.LoadGo(n)?.GetComponent<GearItem>();
            if (g != null) Log.Msg($"PUR спальник: кожа? {n} «{g.DisplayName}»");
        }
    }

    /// <summary>Состав по таблице: 20 тряпок, 50 пуха, 1 высушенная кожа.</summary>
    static List<BlueprintData.RequiredGearItem> MakeRequirements()
    {
        var list = new List<BlueprintData.RequiredGearItem>();
        Add(list, "GEAR_Cloth", 20);
        Add(list, "GEAR_PtarmiganFeathers", 50);
        Add(list, "GEAR_LeatherDried", 1); // «Высушенная кожа» — решение STRELOK 2026-11-08
        return list;
    }

    /// <summary>Время крафта, вечность и возврат в список игры.</summary>
    static void FinishBlueprint(BlueprintData bp, BlueprintManager mgr)
    {
        // Время — колонка K таблицы: 30 ч. Игра показывает m_DurationMinutes со своим множителем.
        bp.m_DurationMinutes = CraftTime.Minutes(bp, 30 * 60);
        UnityEngine.Object.DontDestroyOnLoad(bp);
        blueprint = bp; // до EnsureIn: он смотрит на это поле (иначе чертёж не попадал в список игры)
        EnsureIn(mgr);
        Figurine.EnsureIn(mgr);
        var allNow = BlueprintManager.Instance?.m_AllBlueprints;
        if (allNow != null && !allNow.Contains(bp)) allNow.Add(bp);
        Log.Msg($"PUR спальник: чертёж готов, в списке={allNow != null && allNow.Contains(bp)}, заперт={bp.m_Locked}, режимы={bp.m_XPModesToDisable?.Count}, результат={bp.m_CraftedResultGear?.name}");
    }

    static void Add(List<BlueprintData.RequiredGearItem> list, string gear, int count)
    {
        var gi = Figurine.LoadGo(gear)?.GetComponent<GearItem>();
        if (gi == null) { Log.Warning($"PUR спальник: нет ингредиента {gear}"); return; }
        list.Add(new BlueprintData.RequiredGearItem { m_Item = gi, m_Count = count });
        Log.Msg($"PUR спальник: крафт — {gear} «{gi.DisplayName}» × {count}");
    }

    internal static void EnsureIn(BlueprintManager mgr)
    {
        var all = mgr?.m_AllBlueprints;
        if (all == null || blueprint == null) return;
        if (!all.Contains(blueprint)) all.Add(blueprint);
    }

}


