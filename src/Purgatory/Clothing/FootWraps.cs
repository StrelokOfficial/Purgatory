using System;
using System.Collections.Generic;
using Il2Cpp;
using Il2CppTLD.Gear;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Purgatory;

/// <summary>
/// Портянки (GEAR_ImprovisedFootWraps) — вещь общего сборщика одежды (Clothes.Specs: цифры, донор, текстуры,
/// куклы, ремонт, разборка, осмотр, чертёж). Здесь остались прежние точки входа и разведка; своей сборки нет.
/// </summary>
static class FootWraps
{
    public const string Key = "GEAR_ImprovisedFootWraps";

    public static BlueprintData Blueprint => Clothes.BlueprintOf(Key);
    public static GearItem Item => Clothes.ItemOf(Key);
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;

    static Texture2D Tex(string key) => Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)key).WaitForCompletion();

    public static bool Build() => Clothes.Ensure(Key) != null;

    /// <summary>Перед выдачей (крафт, консоль, загрузка сохранения): префаб мог прийти без компонентов
    /// после выгрузки бандла — достраиваем. Живой предмет возвращаем сразу.</summary>
    internal static GearItem Ensure() => Clothes.Ensure(Key);

    /// <summary>Для разведки до меню: всё ли достроено, и как устроены ванильные носки с двумя моделями.</summary>
    public static void DiagCheck()
    {
        var log = Log;
        var go = Figurine.LoadGo(Key);
        var gi = go?.GetComponent<GearItem>();
        var ci = go?.GetComponent<ClothingItem>();
        log.Msg($"PUR FTCHECK {go?.name}: имя={gi?.DisplayName} иконка={gi?.GetInventoryIconTexture()?.name} вес={gi?.m_GearItemData?.m_BaseWeight.m_Units} hp={gi?.m_GearItemData?.m_MaxHP} тепло={ci?.m_Warmth} ветер={ci?.m_Windproof} физзащ={ci?.m_Toughness} бег={ci?.m_SprintBarReductionPercent} кукла={ci?.m_PaperDollTextureName} рем={go?.GetComponent<Repairable>()?.m_RequiredGear?.Length} разб={go?.GetComponent<Harvest>()?.m_YieldGear?.Length} осмотр={go?.GetComponent<Inspect>()?.m_NormalMesh?.name}/{go?.GetComponent<Inspect>()?.m_InspectModeMesh?.name} шейдер={go?.GetComponentInChildren<Renderer>()?.sharedMaterial?.shader?.name}");
        var req = new List<string>();
        if (Blueprint != null) foreach (var g in Blueprint.m_RequiredGear) req.Add($"{g?.m_Item?.name}x{g?.m_Count}");
        log.Msg($"PUR FTCHECK чертёж {Blueprint?.name}: [{string.Join(",", req)}] инстр={Blueprint?.m_RequiredTool?.name} мин={Blueprint?.m_DurationMinutes} в списке={BlueprintManager.Instance?.m_AllBlueprints?.Contains(Blueprint)}");
        foreach (var k in new[] { "pd_ImprovisedFootWraps", "pd_ImprovisedFootWraps_F", "pd_ImprovisedFootWraps_dmg", "pd_ImprovisedFootWraps_dmg_F", "pd_ImprovisedFootWraps_M_blend", "pd_ImprovisedFootWraps_F_blend", "pd_ImprovisedFootWraps_M_blend_F" })
            log.Msg($"PUR FTCHECK ключ {k}: {Tex(k)?.name ?? "нет"}");
        var dots = Figurine.LoadGo("GEAR_SockDots");
        var di = dots?.GetComponent<Inspect>();
        log.Msg($"PUR FTCHECK SockDots: осмотр={di?.m_NormalMesh?.name}(act {di?.m_NormalMesh?.activeSelf})/{di?.m_InspectModeMesh?.name}(act {di?.m_InspectModeMesh?.activeSelf}) рендеров={dots?.GetComponent<GearItem>()?.m_MeshRenderers?.Length} кукла={dots?.GetComponent<ClothingItem>()?.m_PaperDollTextureName}/{dots?.GetComponent<ClothingItem>()?.m_PaperDollBlendmapName}");
        var cs = Tex("CLTH_SHO_CottonSocks");
        log.Msg($"PUR FTCHECK размер куклы носков {cs?.width}x{cs?.height}");
        if (ConsoleManager.m_SearchStringToGearNames == null || ConsoleManager.m_SearchStringToGearNames.Count == 0) ConsoleManager.StoreAutoCompleteGearNames();
        log.Msg("PUR FTCHECK консоль: " + ConsoleGear.Sample());
        // Маски куклы такими, какими их держит игра: наша и ванильная (носки).
        foreach (var k in new[] { "pd_ImprovisedFootWraps_M_blend", "CLTH_blend_M_034", "pd_ImprovisedFootWraps_dmg", "CLTH_SHO_CottonSocks_Dmg" })
        {
            var t = Tex(k);
            log.Msg($"PUR FTCHECK маска {k}: {t?.width}x{t?.height} формат={t?.format} mip={t?.mipmapCount} graphicsFormat={t?.graphicsFormat}");
            if (t != null) FigurineDiag.WritePng(t, System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chi_ft", "out"), "game_" + k + ".png"));
        }
        // Значки вкладки одежды (cover flow): что у ванильных носков в этих полях.
        foreach (var k in new[] { "GEAR_CottonSocks", Key })
        {
            var d = Figurine.LoadGo(k)?.GetComponent<GearItem>()?.m_GearItemData;
            foreach (var (n, r) in new[] { ("main", d?.m_CoverFlowMainTexture), ("dmg", d?.m_CoverFlowDamageTexture), ("blend", d?.m_CoverFlowBlendTexture), ("open", d?.m_CoverFlowOpenedTexture) })
            {
                Texture2D t = null;
                try { if (r != null && r.RuntimeKeyIsValid()) t = Addressables.LoadAssetAsync<Texture2D>(r.RuntimeKey).WaitForCompletion(); }
                catch (Exception ex) { log.Warning($"PUR FTCHECK coverflow {k} {n}: {ex.Message}"); }
                log.Msg($"PUR FTCHECK coverflow {k} {n}: {t?.name} {t?.width}x{t?.height}");
                if (t != null) FigurineDiag.WritePng(t, System.IO.Path.Combine(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "chi_ft", "out"), $"cf_{k}_{n}.png"));
            }
        }
    }
}
