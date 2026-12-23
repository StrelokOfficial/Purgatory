using System.Collections.Generic;
using Il2Cpp;
using Il2CppTLD.Gear;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Purgatory;

/// <summary>
/// Самодельные кальсоны (GEAR_ImprovisedUnderwear) — вещь общего сборщика одежды (Clothes.Specs: цифры, донор,
/// две модели «Mesh»/«MeshInspectMode», куклы, ремонт, разборка, осмотр, чертёж). Здесь остались прежние точки
/// входа и разведка; своей сборки нет. Образец вещи — портянки (FootWraps.cs).
/// </summary>
static class Underwear
{
    public const string Key = "GEAR_ImprovisedUnderwear";

    public static bool Build() => Clothes.Ensure(Key) != null;

    /// <summary>Перед выдачей: префаб мог прийти без компонентов после выгрузки бандла — достраиваем.</summary>
    internal static GearItem Ensure() => Clothes.Ensure(Key);

    public static BlueprintData Blueprint => Clothes.BlueprintOf(Key);
    public static GearItem Item => Clothes.ItemOf(Key);
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;

    static Texture2D Tex(string key) => Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)key).WaitForCompletion();

    /// <summary>Для разведки до меню: всё ли достроено, ключи кукол находятся по именам.</summary>
    public static void DiagCheck()
    {
        var go = Figurine.LoadGo(Key);
        var gi = go?.GetComponent<GearItem>();
        var ci = go?.GetComponent<ClothingItem>();
        var ins = go?.GetComponent<Inspect>();
        var hv = go?.GetComponent<Harvest>();
        Log.Msg($"PUR UWCHECK {go?.name}: имя={gi?.DisplayName} иконка={gi?.GetInventoryIconTexture()?.name} вес={gi?.m_GearItemData?.m_BaseWeight.m_Units} hp={gi?.m_GearItemData?.m_MaxHP} тепло={ci?.m_Warmth} ветер={ci?.m_Windproof} вода={ci?.m_Waterproofness} физзащ={ci?.m_Toughness} бег={ci?.m_SprintBarReductionPercent} регион={ci?.m_Region} кукла={ci?.m_PaperDollTextureName}/{ci?.m_PaperDollBlendmapName} рем={go?.GetComponent<Repairable>()?.m_RequiredGear?.Length}шт/{go?.GetComponent<Repairable>()?.m_DurationMinutes}мин разб={hv?.m_YieldGear?[0]?.name}x{hv?.m_YieldGearUnits?[0]}/{hv?.m_DurationMinutes}мин осмотр={ins?.m_NormalMesh?.name}(act {ins?.m_NormalMesh?.activeSelf})/{ins?.m_InspectModeMesh?.name}(act {ins?.m_InspectModeMesh?.activeSelf}) рендеров={gi?.m_MeshRenderers?.Length} шейдер={go?.GetComponentInChildren<Renderer>()?.sharedMaterial?.shader?.name}");
        var req = new List<string>();
        if (Blueprint != null) foreach (var g in Blueprint.m_RequiredGear) req.Add($"{g?.m_Item?.name}x{g?.m_Count}");
        var mit = new List<string>();
        foreach (var b in BlueprintManager.Instance.m_AllBlueprints) if (b != null && b.name == Clothes.SourceBlueprint) foreach (var g in b.m_RequiredGear) mit.Add($"{g?.m_Item?.name}x{g?.m_Count}");
        Log.Msg($"PUR UWCHECK чертёж {Blueprint?.name}: [{string.Join(",", req)}] инстр={Blueprint?.m_RequiredTool?.name} мин={Blueprint?.m_DurationMinutes} в списке={BlueprintManager.Instance?.m_AllBlueprints?.Contains(Blueprint)}; рукавицы [{string.Join(",", mit)}]");
        foreach (var k in new[] { "pd_ImprovisedUnderwear", "pd_ImprovisedUnderwear_F", "pd_ImprovisedUnderwear_dmg", "pd_ImprovisedUnderwear_dmg_F", "pd_ImprovisedUnderwear_M_blend", "pd_ImprovisedUnderwear_F_blend", "pd_ImprovisedUnderwear_M_blend_F", "cf_ImprovisedUnderwear", "ico_CraftItem__ImprovisedUnderwear" })
            Log.Msg($"PUR UWCHECK ключ {k}: {Tex(k)?.name ?? "нет"}");
        if (ConsoleManager.m_SearchStringToGearNames == null || ConsoleManager.m_SearchStringToGearNames.Count == 0) ConsoleManager.StoreAutoCompleteGearNames();
        Log.Msg("PUR UWCHECK консоль: " + ConsoleGear.Sample());
    }
}
