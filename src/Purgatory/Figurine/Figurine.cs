using System.Reflection;
using System.Text;
using Il2Cpp;
using Il2CppTLD.Gear;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Purgatory;

/// <summary>Разведка для «Деревянной фигурки X»: устройство ванильных образцов и выгрузка меша/текстур в проект Unity.</summary>
static class FigurineDiag
{
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;
    const string OutDir = @"E:\мои моды\Chistilishche\UnityBundle\Assets\Chi\Source";

    static T Load<T>(string key) where T : UnityEngine.Object
    {
        try { return Addressables.LoadAssetAsync<T>((Il2CppSystem.Object)(Il2CppSystem.String)key).WaitForCompletion(); }
        catch (Exception ex) { Log.Msg($"PUR FIG {key}: {ex.Message}"); return null; }
    }

    public static void Run()
    {
        Directory.CreateDirectory(OutDir);
        foreach (var k in new string[0])
        {
            var go = Load<GameObject>(k);
            if (go == null) { Log.Msg($"PUR FIG {k}: нет"); continue; }
            DumpTree(go.transform, k, "");
        }
        DumpFlare();
        DumpWood();
        DumpIcons();
        DumpCardBox();
        DumpTraderCategories();
        DumpWolf();
        DumpCardGear();
    }

    /// <summary>Меш фальшфейера в проект Unity.</summary>
    static void DumpFlare()
    {
        var flare = Load<GameObject>("GEAR_FlareA");
        foreach (var mf in flare?.GetComponentsInChildren<MeshFilter>(true) ?? new MeshFilter[0])
            if (mf.sharedMesh != null && mf.sharedMesh.isReadable) WriteObj(mf.sharedMesh, Path.Combine(OutDir, "flare_" + mf.sharedMesh.name + ".obj"));
    }

    /// <summary>Текстуры дерева с мягкой древесины.</summary>
    static void DumpWood()
    {
        var wood = Load<GameObject>("GEAR_Softwood");
        foreach (var r in wood?.GetComponentsInChildren<Renderer>(true) ?? new Renderer[0])
            foreach (var m in r.sharedMaterials) if (m?.mainTexture != null) WritePng(m.mainTexture, Path.Combine(OutDir, "wood_" + m.mainTexture.name + ".png"));
    }

    /// <summary>Иконки ванильных предметов того же вида.</summary>
    static void DumpIcons()
    {
        foreach (var k in new[] { "ico_GearItem__FlareA", "ico_CraftItem__DECO_StatueWolf", "ico_CraftItem__StatueWolf" })
        {
            var t = Load<Texture2D>(k);
            Log.Msg($"PUR FIG иконка {k}: {(t == null ? "нет" : t.width + "x" + t.height)}");
            if (t != null) WritePng(t, Path.Combine(OutDir, k + ".png"));
        }
    }

    /// <summary>Карточка чертежа: меш, коллайдер и осмотр.</summary>
    static void DumpCardBox()
    {
        var cardGo = Load<GameObject>("GEAR_BlueprintCard_WolfSkinHat");
        var noteMesh = cardGo?.GetComponentInChildren<MeshFilter>()?.sharedMesh;
        if (noteMesh != null) WriteObj(noteMesh, Path.Combine(OutDir, "card_" + noteMesh.name + ".obj"));
        var cbox = cardGo?.GetComponent<BoxCollider>();
        Log.Msg($"PUR FIG карточка box c={cbox?.center} s={cbox?.size}; rb mass={cardGo?.GetComponent<Rigidbody>()?.mass}");
        var cap = cardGo?.transform.Find("PickupHelper")?.GetComponent<CapsuleCollider>();
        Log.Msg($"PUR FIG карточка pickup c={cap?.center} r={cap?.radius} h={cap?.height} dir={cap?.direction}");
        Props(cardGo?.GetComponent<Inspect>(), "Inspect карточка");
    }

    /// <summary>Категории особых просьб торговца.</summary>
    static void DumpTraderCategories()
    {
        var tm = Resources.FindObjectsOfTypeAll<Il2CppTLD.Trader.TraderManager>().FirstOrDefault();
        if (tm != null && Resources.FindObjectsOfTypeAll<Il2CppTLD.Trader.TradeExchange>().Length == 0)
            Addressables.LoadAssetsAsync<Il2CppTLD.Trader.TradeExchange>((Il2CppSystem.Object)(Il2CppSystem.String)tm.m_TradeExchangeLabel.labelString, null).WaitForCompletion();
        var seenCat = new HashSet<string>();
        foreach (var ex in Resources.FindObjectsOfTypeAll<Il2CppTLD.Trader.TradeExchange>())
            foreach (var d in ex.m_PossibleExchanges)
                foreach (var it in d.m_ExchangeItems)
                {
                    var cat = it?.m_ItemCategory == null || !it.m_ItemCategory.RuntimeKeyIsValid() ? null : Addressables.LoadAssetAsync<UnityEngine.Object>(it.m_ItemCategory.RuntimeKey).WaitForCompletion();
                    if (cat == null || !seenCat.Add(cat.name)) continue;
                    Log.Msg($"PUR FIG категория {cat.name} guid={it.m_ItemCategory.AssetGUID} в {ex.name}/{d.m_TradeExchangeName}");
                    Props(it, "  ExchangeItem");
                }
    }

    /// <summary>Чертёж и предмет «Фигурка»: устройство украшения.</summary>
    static void DumpWolf()
    {
        var mgr = BlueprintManager.Instance;
        BlueprintData bp = null;
        var all = mgr?.GetAllBlueprints();
        Log.Msg($"PUR FIG чертежей {all?.Count}");
        if (all != null) foreach (var b in all) if (b != null && b.name.Contains("StatueWolf")) bp = b;
        var wolf = bp?.m_CraftedResultDecoration;
        var pl = wolf?.GetComponent<Il2CppTLD.Placement.Placeable>();
        Props(pl, "Placeable волк");
        Log.Msg($"PUR FIG Placeable волк guid={pl?.m_Addressable?.AssetGUID} box={wolf?.GetComponent<BoxCollider>()?.center}/{wolf?.GetComponent<BoxCollider>()?.size} mb={wolf?.GetComponent<MeshFilter>()?.sharedMesh?.bounds}");
        Props(wolf?.GetComponent<BreakDown>(), "BreakDown волк");
        Props(wolf, "DecorationItem волк");
        Log.Msg($"PUR FIG волк prefabGUID={wolf?.m_DecorationPrefab?.AssetGUID} key={wolf?.m_DecorationPrefab?.RuntimeKey?.ToString()} icon={wolf?.m_IconReference?.AssetGUID} rules={wolf?.m_PlacementRules} bd={wolf?.m_Breakdown?.GetIl2CppType()?.Name} refs={wolf?.m_ReferencePoints?.Length} tinted={wolf?.m_TintedRenderers?.Count} dn={wolf?.m_DisplayName?.m_LocalizationID}");
        if (wolf?.m_ReferencePoints != null) foreach (var r in wolf.m_ReferencePoints) Props(r, "  refpoint");
        var nc = Load<GameObject>("GEAR_BlueprintCard_WolfSkinHat")?.GetComponent<NarrativeCollectibleItem>();
        Props(nc, "NarrativeCollectibleItem карточка");
        Props(bp, "BlueprintData волк");
        if (bp != null)
        {
            foreach (var g in bp.m_RequiredGear) Props(g, "  нужно");
            Log.Msg($"PUR FIG чертёж волка: tool={bp.m_RequiredTool?.name} icon={bp.m_CraftingIcon?.AssetGUID} result={bp.m_CraftedResultDecoration?.name}");
            if (bp.m_OptionalTools != null) foreach (var t in bp.m_OptionalTools) Log.Msg($"PUR FIG   опц. инструмент {t?.name}");
        }
    }

    /// <summary>Карточка как предмет: данные, иконка, разблокировка чертежа.</summary>
    static void DumpCardGear()
    {
        var card = Load<GameObject>("GEAR_BlueprintCard_WolfSkinHat");
        var cg = card?.GetComponent<GearItem>();
        Props(cg, "GearItem карточка");
        Props(cg?.m_GearItemData, "GearItemData карточка");
        Props(cg?.m_GearItemData?.m_IconData, "IconData карточка");
        Props(card?.GetComponent<BlueprintItemUnlock>(), "BlueprintItemUnlock");
        Props(Load<GameObject>("GEAR_FlareA")?.GetComponent<GearItem>()?.m_GearItemData?.m_IconData, "IconData фальшфейер");
        foreach (var k in new[] { "GEAR_Hacksaw", "GEAR_CarvingTools" })
            Log.Msg($"PUR FIG инструмент {k}: {(Load<GameObject>(k) == null ? "нет" : "есть")}");
    }

    /// <summary>Разведка для портянок: ключи носков/самодельной одежды, устройство спортивных носков, кукла, чертежи из тряпок.</summary>
    public static void FootWraps()
    {
        LocatorKeys();

        foreach (var k in new[] { "GEAR_CottonSocks", "GEAR_WoolSocks" })
        {
            var go = Load<GameObject>(k);
            if (go == null) continue;
            DumpSock(k, go);
        }
        DumpTextureKeys();
        DumpClothingBlueprints();
    }

    /// <summary>Ключи носков и самодельной одежды из локаторов Addressables.</summary>
    static void LocatorKeys()
    {
        var keys = new List<string>();
        try
        {
            foreach (var li in Addressables.Instance.m_ResourceLocators)
            {
                var map = li.Locator.TryCast<UnityEngine.AddressableAssets.ResourceLocators.ResourceLocationMap>();
                Log.Msg($"PUR FT локатор {li.Locator.LocatorId} map={(map != null)}");
                if (map == null) continue;
                foreach (var kv in map.Locations)
                {
                    var k = kv.Key?.ToString();
                    if (k != null && System.Text.RegularExpressions.Regex.IsMatch(k, "WoolSocks|CottonSocks|Sock|_HMF_|_HMM_|blend_[MF]_04|FootWrap", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) keys.Add(k);
                }
            }
        }
        catch (Exception ex) { Log.Msg("PUR FT ключи: " + ex.Message); }
        Log.Msg("PUR FT ключи: " + string.Join(" ", keys.Distinct().OrderBy(k => k).Where(k => !k.StartsWith("Assets/"))));
    }

    /// <summary>Устройство ванильных носков: дерево, компоненты, кукла, материалы.</summary>
    static void DumpSock(string k, GameObject go)
    {
        DumpTree(go.transform, k, "");
        Props(go.GetComponent<GearItem>(), k + " GearItem"); Props(go.GetComponent<ClothingItem>(), k + " ClothingItem"); Props(go.GetComponent<Repairable>(), k + " Repairable"); Props(go.GetComponent<Harvest>(), k + " Harvest"); Props(go.GetComponent<Inspect>(), k + " Inspect"); Props(go.GetComponent<Rigidbody>(), k + " RB"); var bx = go.GetComponent<BoxCollider>(); Log.Msg($"PUR FT {k} box {bx?.center} {bx?.size} lod={go.GetComponent<LODGroup>()?.lodCount}"); var rp = go.GetComponent<Repairable>(); if (rp?.m_RequiredGear != null) foreach (var x in rp.m_RequiredGear) Log.Msg($"PUR FT {k} ремонт {x?.name}"); var hv = go.GetComponent<Harvest>(); if (hv?.m_YieldGear != null) for (int i = 0; i < hv.m_YieldGear.Length; i++) Log.Msg($"PUR FT {k} разборка {hv.m_YieldGear[i]?.name} x{hv.m_YieldGearUnits[i]}");
        var gi = go.GetComponent<GearItem>();
        Props(gi?.m_GearItemData, k + " GearItemData");
        Props(gi?.m_GearItemData?.m_IconData, k + " IconData");
        var ci = go.GetComponent<ClothingItem>();
        if (ci != null)
        {
            foreach (var pk in new[] { ci.m_PaperDollTextureName, ci.m_PaperDollBlendmapName })
            {
                if (string.IsNullOrEmpty(pk)) continue;
                var o = Load<UnityEngine.Object>(pk);
                Log.Msg($"PUR FT кукла {pk}: {o?.GetIl2CppType()?.FullName} {o?.name}");
                var pd = o?.TryCast<PaperDollTextureData>();
                foreach (var (pn, pc) in new[] { ("M", pd?.m_Male), ("F", pd?.m_Female) })
                    Log.Msg($"PUR FT   {pn}: normal={pc?.m_Normal?.AssetGUID}/{Name(pc?.m_Normal)} dmg={pc?.m_Damaged?.AssetGUID}/{Name(pc?.m_Damaged)} blend={pc?.m_Blend?.AssetGUID}/{Name(pc?.m_Blend)}");
            }
        }
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) continue;
                var sb = new StringBuilder();
                foreach (var tn in m.GetTexturePropertyNames()) sb.Append($" {tn}={m.GetTexture(tn)?.name}");
                Log.Msg($"PUR FT материал {r.name}: {m.name}/{m.shader.name} kw=[{string.Join(",", m.shaderKeywords)}]{sb}");
            }
    }

    /// <summary>Есть ли ключи текстур носков в игре.</summary>
    static void DumpTextureKeys()
    {
        foreach (var pk in new[] { "CLTH_SHO_WoolSocks_dmg", "CLTH_SHO_WoolSocks_F", "CLTH_SHO_WoolSocks_Dmg", "CLTH_blend_F_044", "CLTH_GLV_PD_HMF_improvised_gloves_dmg", "CLTH_SHO_CottonSocks", "CLTH_SHO_CottonSocks_dmg" })
            Log.Msg($"PUR FT ключ {pk}: {(Load<Texture2D>(pk) == null ? "нет" : "есть")}");
    }

    /// <summary>Чертежи одежды: состав, место, инструмент.</summary>
    static void DumpClothingBlueprints()
    {
        var all = BlueprintManager.Instance?.GetAllBlueprints();
        if (all != null)
            foreach (var b in all)
            {
                var res = b?.m_CraftedResultGear;
                if (res == null || res.GetComponent<ClothingItem>() == null) continue;
                var req = new List<string>();
                foreach (var g in b.m_RequiredGear) req.Add($"{g?.m_Item?.name}x{g?.m_Count}");
                Log.Msg($"PUR FT чертёж {b.name} → {res.name}: [{string.Join(",", req)}] мин={b.m_DurationMinutes} место={b.m_RequiredCraftingLocation} инстр={b.m_RequiredTool?.name} locked={b.m_Locked}");
                if (res.name.Contains("Improvised")) { Props(b, "  BP " + b.name); foreach (var c in res.GetComponents<Component>()) Props(c, $"  {res.name} {c.GetIl2CppType().Name}"); }
            }
    }

    static string Name(AssetReferenceTexture2D r)
    {
        try { return r == null || !r.RuntimeKeyIsValid() ? "-" : Addressables.LoadAssetAsync<Texture2D>(r.RuntimeKey).WaitForCompletion()?.name; } catch (Exception ex) { return "ошибка " + ex.Message; }
    }

    static void DumpTree(Transform t, string root, string pad)
    {
        var comps = new List<string>();
        foreach (var c in t.GetComponents<Component>()) comps.Add(c.GetIl2CppType().Name);
        var mf = t.GetComponent<MeshFilter>();
        var mr = t.GetComponent<Renderer>();
        var extra = "";
        if (mf?.sharedMesh != null) extra += $" mesh={mf.sharedMesh.name} read={mf.sharedMesh.isReadable} v={mf.sharedMesh.vertexCount} b={mf.sharedMesh.bounds.size}";
        if (mr != null) foreach (var m in mr.sharedMaterials) extra += $" mat={m?.name}/{m?.shader?.name}/{m?.mainTexture?.name}";
        Log.Msg($"PUR FIG {root} {pad}{t.name} layer={t.gameObject.layer} act={t.gameObject.activeSelf} pos={t.localPosition} rot={t.localEulerAngles} sc={t.localScale} [{string.Join(",", comps)}]{extra}");
        for (int i = 0; i < t.childCount; i++) DumpTree(t.GetChild(i), root, pad + "  ");
    }

    static void Props(Il2CppSystem.Object o, string what)
    {
        if (o == null) { Log.Msg($"PUR FIG {what}: null"); return; }
        var sb = new StringBuilder();
        for (var type = o.GetType(); type != null && type.Namespace?.StartsWith("Il2Cpp") == true; type = type.BaseType)
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (!p.Name.StartsWith("m_") || p.GetIndexParameters().Length > 0) continue;
                object v;
                try { v = p.GetValue(o); } catch { v = "?"; }
                string s = v switch
                {
                    null => "null",
                    UnityEngine.Object uo => uo == null ? "null" : uo.name,
                    _ => v.ToString()
                };
                if (s is "null" or "False" or "0") continue;
                sb.Append($" {p.Name}={s}");
            }
        Log.Msg($"PUR FIG {what}:{sb}");
    }

    static void WriteObj(Mesh m, string path)
    {
        var sb = new StringBuilder();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // Unity левосторонняя: при экспорте в OBJ отражаем X, импорт Unity отразит обратно.
        foreach (var v in m.vertices) sb.AppendLine(string.Format(inv, "v {0} {1} {2}", -v.x, v.y, v.z));
        foreach (var n in m.normals) sb.AppendLine(string.Format(inv, "vn {0} {1} {2}", -n.x, n.y, n.z));
        foreach (var uv in m.uv) sb.AppendLine(string.Format(inv, "vt {0} {1}", uv.x, uv.y));
        for (int s = 0; s < m.subMeshCount; s++)
        {
            sb.AppendLine("g sub" + s);
            var tr = m.GetTriangles(s);
            for (int i = 0; i < tr.Length; i += 3)
            {
                int a = tr[i] + 1, b = tr[i + 2] + 1, c = tr[i + 1] + 1;
                sb.AppendLine($"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}");
            }
        }
        File.WriteAllText(path, sb.ToString());
        Log.Msg($"PUR FIG меш записан {path} v={m.vertexCount}");
    }

    internal static void WritePng(Texture src, string path)
    {
        var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;
        var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
        t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
        t.Apply();
        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(path, ImageConversion.EncodeToPNG(t).ToArray());
        UnityEngine.Object.Destroy(t);
        Log.Msg($"PUR FIG текстура записана {path} {src.width}x{src.height}");
    }
}

/// <summary>«Деревянная фигурка X»: свой предмет из Unity-бандла, его чертёж и обмен у торговца (только ЧИСТИЛИЩЕ).</summary>
static partial class Figurine
{
    // Тексты вещей — в `Core\Loc.cs` (русский + английский вшиты, другие языки файлами).
    // Свойство оставлено, чтобы обращения вида `Figurine.Texts[key]` работали без правок.
    public static Dictionary<string, string> Texts => LocTable.Table;

    /// <summary>Простая иконка вещи из текстуры — как у ванильных предметов.</summary>
    internal static void SetIcon(GearItemData data, Texture2D tex)
    {
        if (data == null || tex == null) return;
        var icon = ScriptableObject.CreateInstance<GearItemInventoryIconSimpleData>();
        icon.m_Icon = tex;
        UnityEngine.Object.DontDestroyOnLoad(icon);
        data.m_IconData = icon;
    }

    /// <summary>Общий хвост своего чертежа: режимы, вечность и возврат в список игры.</summary>
    internal static void FinishBlueprint(BlueprintData bp)
    {
        bp.m_XPModesToDisable = new Il2CppSystem.Collections.Generic.List<ExperienceModeType>();
        UnityEngine.Object.DontDestroyOnLoad(bp);
        EnsureIn(BlueprintManager.Instance);
    }
}
