using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.Gear;
using Il2CppTLD.Placement;
using Il2CppTLD.Trader;
using UnityEngine;
using UnityEngine.AddressableAssets;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace Purgatory;

/// <summary>
/// «Деревянная фигурка X» — свой предмет из Unity-бандла (UnityBundle → Mods/Purgatory): украшение, карточка чертежа,
/// чертёж и обмен у торговца. В бандле — меши, материалы, иконка; игровые компоненты достраиваются здесь копией ванили.
/// Торговец предлагает чертёж только на ЧИСТИЛИЩЕ.
/// </summary>
static partial class Figurine
{
    // Ключи и GUID из бандла (UnityBundle/ServerData/Chi/guids.txt; GUID живут в .meta и не меняются при пересборке).
    const string FigKey = "OBJ_ChiFigurineX_Prefab", FigGuid = "95e4041314b73f442b146ddae4fa2596";
    const string CardKey = "GEAR_ChiBlueprintCard_FigurineX", CardGuid = "bbec4159c6f4eb445866c843052569f6";
    const string IconGuid = "83e7eedf4b6c35b4ba7c1cf767871a6c";     // ico_GearItem__ChiFigurineX — цветная, украшение
    const string ListIconGuid = "a6edebc6aa10ce54c9da8068af95030c"; // ico_CraftItem__ChiFigurineX — белая, чертёж (список крафта)
    const string BpName = "BLUEPRINT_DECO_ChiFigurineX", TradeName = "CHI_FigurineX";
    const string RawAnimalCategoryGuid = "473132e5ce883ab4eb72fb53594b7190"; // «любое сырое мясо или рыба», по весу

    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;
    static bool tried;      // сборка удалась целиком — больше не пробуем
    static bool building;   // защита от повторного входа из сборки
    static int attempts;    // неудачных попыток: 5 — хватит, дальше в лог и не крутим
    static float nextTry;   // следующий заход после неудачи: каталог грузится не мгновенно, а OnUpdate зовёт каждые 2 с
    static BlueprintData blueprint;
    static GearItemData cardData;
    static Texture2D cardIcon;
    static TradeExchangeData trade;
    static DecorationItem figDeco; // живые компоненты префабов; после выгрузки бандла сбрасываются в null
    static GearItem cardGi;
    static bool cardMade; // данные карточки уже создавались — повторная сборка после выгрузки

    internal static bool OnOurMode => Mode.IsCurrent;
    internal static LocalizedString Loc(string key) => new LocalizedString { m_LocalizationID = key };
    internal static GameObject LoadGo(string key) => Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.Object)(Il2CppSystem.String)key).WaitForCompletion();

    /// <summary>Один раз в меню: каталог бандла, достройка предметов, чертёж, обмен. Флаг «собрано» взводится только
    /// удачной сборкой: раньше он взводился до работы, и один неудачный проход (каталог не успел, исключение)
    /// оставлял мод без фигурки, карточки, чертежа и обмена до перезапуска.</summary>
    public static void EnsureLoaded()
    {
        if (tried || building || Time.unscaledTime < nextTry) return;
        building = true;
        try { tried = BuildAll(); }
        catch (Exception ex) { Log.Error("PUR фигурка: " + ex); }
        finally
        {
            building = false;
            if (!tried)
            {
                attempts++;
                if (attempts >= 5)
                {
                    tried = true;
                    Log.Error($"PUR фигурка: не собрана за {attempts} попыток — больше не пробую");
                }
                else nextTry = Time.unscaledTime + 10f; // повтор не раньше, чем через 10 с
            }
        }
    }

    /// <summary>Сборка целиком; <c>false</c> — игра ещё не готова, попробуем позже.</summary>
    static bool BuildAll()
    {
        var wolfBp = FindBlueprint("StatueWolf");
        if (wolfBp == null) return false; // список чертежей ещё не готов — попробуем позже
        if (!LoadCatalog()) return false;
        var deco = EnsureFigurine(wolfBp.m_CraftedResultDecoration);
        BuildCard();
        if (blueprint == null) BuildBlueprint(wolfBp, deco);
        else blueprint.m_CraftedResultDecoration = deco;
        BuildTrade();
        bool feet = FootWraps.Build();
        bool legs = Underwear.Build();
        bool tops = Clothes.BuildAll();
        Log.Msg($"PUR фигурка: собрана (украшение {deco?.name}, карточка {cardData?.name}, чертёж {blueprint?.name}, обмен {(trade == null ? "нет" : "есть")})");
        if (!feet || !legs || !tops)
            Log.Warning($"PUR фигурка: вещи не все — портянки {feet}, кальсоны {legs}, одежда {tops}");
        return feet && legs && tops;
    }

    /// <summary>Каталог собран с заглушками путей: подставляем папку мода и грузим копию.</summary>
    static bool LoadCatalog()
    {
        var dir = Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "Purgatory");
        EnsureBundleFiles(dir); // ассеты вшиты в dll — при первом запуске раскладываем их сюда
        var src = Path.Combine(dir, "catalog.json");
        if (!File.Exists(src)) { Log.Warning("PUR фигурка: нет " + src); return false; }
        var esc = dir.Replace('/', '\\').Replace(@"\", @"\\"); // в JSON обратная косая удвоена
        var text = File.ReadAllText(src)
            .Replace(@"{UnityEngine.AddressableAssets.Addressables.RuntimePath}\\StandaloneWindows64", esc)
            .Replace("CHI_BUNDLE_DIR", esc);
        var rt = Path.Combine(dir, "catalog_runtime.json");
        File.WriteAllText(rt, text);
        // Без автоосвобождения: иначе Status хэндла бросает исключение.
        var h = Addressables.LoadContentCatalogAsync(rt, false, null);
        h.WaitForCompletion();
        Log.Msg($"PUR фигурка: каталог {h.Status}");
        return h.Status == UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded;
    }

    static BlueprintData FindBlueprint(string part)
    {
        var all = BlueprintManager.Instance?.m_AllBlueprints;
        if (all == null) return null;
        foreach (var b in all) if (b != null && b.name.Contains(part)) return b;
        return null;
    }

    /// <summary>Украшение: меш и текстура из бандла, шейдер — как у елового полена, компоненты — копия статуэтки волка.
    /// Если бандл выгружался, префаб приходит без них — достраиваем (идемпотентно).</summary>
    static DecorationItem EnsureFigurine(DecorationItem wolf)
    {
        if (figDeco != null)
        {
            if (blueprint != null) blueprint.m_CraftedResultDecoration = figDeco;
            return figDeco;
        }
        var go = LoadGo(FigKey);
        if (go == null) return null;
        var deco = go.GetComponent<DecorationItem>();
        if (deco != null)
        {
            figDeco = deco;
            if (blueprint != null) blueprint.m_CraftedResultDecoration = deco;
            return deco;
        }
        var woodMat = LoadGo("GEAR_Softwood")?.GetComponentInChildren<Renderer>()?.sharedMaterial;
        var renderers = go.GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            var tex = r.sharedMaterial?.mainTexture;
            if (woodMat == null) continue;
            r.sharedMaterial = new Material(woodMat) { name = "Chi_Figurine_Mat", mainTexture = tex };
        }
        deco = go.AddComponent<DecorationItem>();
        Copy(wolf, deco);
        deco.m_DisplayName = Loc("CHI_FIG_NAME");
        deco.m_Description = Loc("CHI_FIG_DESC");
        deco.m_IconReference = new AssetReferenceTexture2D(IconGuid);
        deco.m_TintedRenderers = new Il2CppList.List<Renderer>();
        deco.m_DecorationChildren = new Il2CppList.List<DecorationItem>();
        deco.m_ReferencePoints = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<DecorationItem.PlacementReference>(0);

        var wolfBd = wolf.GetComponent<BreakDown>();
        if (wolfBd != null)
        {
            var bd = go.AddComponent<BreakDown>();
            Copy(wolfBd, bd);
            bd.m_LocalizedDisplayName = Loc("CHI_FIG_NAME");
            bd.m_RendererList = new Il2CppList.List<Renderer>();
            foreach (var r in renderers) bd.m_RendererList.Add(r);
            bd.m_LayerInfos = new Il2CppList.List<BreakDown.LayerInfo>();
            deco.m_Breakdown = bd;
        }
        var wolfPl = wolf.GetComponent<Placeable>();
        var pl = go.AddComponent<Placeable>();
        if (wolfPl != null) Copy(wolfPl, pl);
        pl.m_Addressable = new AssetReferencePlaceable(FigGuid); // по нему сохранение находит префаб
        figDeco = deco;
        if (blueprint != null) blueprint.m_CraftedResultDecoration = deco;
        Log.Msg("PUR фигурка: украшение пришло без компонентов (бандл перезагружен) — достроил");
        return deco;
    }

    /// <summary>Карточка: данные и иконка (один раз), затем компоненты на префабе из бандла.</summary>
    static void BuildCard()
    {
        MakeCardData();
        EnsureCardPrefab();
    }

    /// <summary>Данные и иконка карточки. Клон живёт, пока игра держит бандл: после нескольких загрузок сохранения
    /// она выгружает и его — тогда создаём заново. Без этого торговец не находит данные, строка обмена пустеет,
    /// а ящик падает в `PrepareAndShowRewards` (проверено логом: после 6-й загрузки данные мёртвые).</summary>
    static GearItemData MakeCardData()
    {
        if (cardData != null) return cardData;
        var vcard = LoadGo("GEAR_BlueprintCard_WolfSkinHat");
        var vgi = vcard?.GetComponent<GearItem>();
        var donor = vgi?.m_GearItemData;
        if (donor == null) { Log.Warning("PUR фигурка: нет данных ванильной карточки — пересоздать нечем"); return null; }

        cardData = UnityEngine.Object.Instantiate(donor);
        cardData.name = "GearItemData_ChiBlueprintCard_FigurineX";
        cardData.m_PrefabReference = new AssetReferenceGearItem(CardGuid);
        cardData.m_LocalizedName = Loc("CHI_FIGCARD_NAME");
        cardData.m_LocalizedDescription = Loc("CHI_FIGCARD_DESC");
        cardIcon = Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)"ico_GearItem__BlueprintCard_WolfSkinHat").WaitForCompletion();
        if (cardIcon != null) Figurine.SetIcon(cardData, cardIcon);
        else Log.Warning("PUR фигурка: иконка ванильной карточки не найдена");
        UnityEngine.Object.DontDestroyOnLoad(cardData);
        if (cardMade) Log.Msg("PUR фигурка: данные карточки пересозданы (игра выгрузила прежние)");
        cardMade = true;
        return cardData;
    }

    /// <summary>Материал и компоненты карточки — на ассете из бандла в памяти. Если игра выгрузила бандл,
    /// загруженный заново префаб приходит без них: `GearItem.InstantiateGearItem` не находит GearItem,
    /// возвращает null, и ящик торговца падает в `PrepareAndShowRewards` (проверено логом: второй забег).
    /// Повторный вызов безопасен — компонент уже на месте, выходим.</summary>
    internal static GearItem EnsureCardPrefab()
    {
        if (MakeCardData() == null) return null;
        if (cardGi != null)
        {
            cardGi.m_GearItemData = cardData;
            RefreshCardIcon();
            return cardGi;
        }
        var card = LoadGo(CardKey);
        if (card == null) return null;
        var gi = card.GetComponent<GearItem>();
        if (gi == null)
        {
            var vcard = LoadGo("GEAR_BlueprintCard_WolfSkinHat");
            var vgi = vcard?.GetComponent<GearItem>();
            if (vgi == null || cardData == null) return null;
            var vmat = vcard.GetComponentInChildren<MeshRenderer>()?.sharedMaterial;
            foreach (var r in card.GetComponentsInChildren<MeshRenderer>(true)) if (vmat != null) r.sharedMaterial = vmat;

            gi = card.AddComponent<GearItem>();
            Copy(vgi, gi);
            gi.m_GearItemData = cardData;
            gi.m_MeshRenderers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<MeshRenderer>(card.GetComponentsInChildren<MeshRenderer>(true).ToArray());
            gi.m_SkinnedMeshRenderers = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<SkinnedMeshRenderer>(0);
            var ins = card.AddComponent<Inspect>();
            Copy(vcard.GetComponent<Inspect>(), ins);
            gi.m_Inspect = ins;
            var nc = card.AddComponent<NarrativeCollectibleItem>();
            Copy(vcard.GetComponent<NarrativeCollectibleItem>(), nc);
            nc.m_NarrativeTextLocID = "CHI_FIGCARD_DESC";
            gi.m_NarrativeCollectibleItem = nc;
            Log.Msg("PUR фигурка: префаб карточки пришёл без компонентов (бандл перезагружен) — достроил");
        }
        else if (cardData != null) gi.m_GearItemData = cardData;
        cardGi = gi;
        Bundle.Register(CardGuid, EnsureCardPrefab);
        RefreshCardIcon();
        return cardGi;
    }

    /// <summary>Иконка карточки — текстура из бандла: после выгрузки берём заново и переставляем в данные.</summary>
    static void RefreshCardIcon()
    {
        if (cardIcon != null || cardData == null) return;
        cardIcon = Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)"ico_GearItem__BlueprintCard_WolfSkinHat").WaitForCompletion();
        if (cardIcon != null) Figurine.SetIcon(cardData, cardIcon);
    }

    /// <summary>Перед открытием панели крафта: украшение и карточка должны быть собраны на живой копии бандла.</summary>
    internal static void Ensure()
    {
        var wolf = FindBlueprint("StatueWolf")?.m_CraftedResultDecoration;
        if (wolf != null) EnsureFigurine(wolf);
        if (cardGi == null) EnsureCardPrefab();
    }

    static void BuildBlueprint(BlueprintData wolfBp, DecorationItem deco)
    {
        if (blueprint != null)
        {
            blueprint.m_CraftedResultDecoration = deco;
            return;
        }
        blueprint = UnityEngine.Object.Instantiate(wolfBp);
        blueprint.name = BpName;
        blueprint.m_CraftedResultDecoration = deco;
        blueprint.m_CraftingIcon = new AssetReferenceTexture2D(ListIconGuid);
        blueprint.m_Locked = true; // открывает только карточка
        // Клон наследует от донора (волка) «уже открытое» состояние: Locked=false — и тогда UnlockWithNotification
        // считает, что открывать нечего, и молчит (проверено логом 2026-11-12: с Locked=false список пуст, с true — открывает).
        blueprint.Locked = true;
        blueprint.m_IgnoreLockInSurvival = false;
        blueprint.m_XPModesToDisable = new Il2CppList.List<ExperienceModeType>();
        RequireFirAndCedar(blueprint);
        UnityEngine.Object.DontDestroyOnLoad(blueprint);
        EnsureIn(BlueprintManager.Instance);
    }

    /// <summary>Крафт: у статуэтки волка в чертеже одно кедровое полено, а фигурке нужно одно еловое и одно кедровое
    /// (STRELOK, 08.12). Материалы ставим свои, количество — по одному, инструменты остаются волчьи. В игре еловые
    /// дрова — это `GEAR_Hardwood` (кедровые — `GEAR_Softwood`).</summary>
    static void RequireFirAndCedar(BlueprintData bp)
    {
        var fir = Figurine.LoadGo("GEAR_Hardwood")?.GetComponent<GearItem>();
        var cedar = Figurine.LoadGo("GEAR_Softwood")?.GetComponent<GearItem>();
        if (fir == null || cedar == null)
        {
            Log.Warning($"PUR фигурка: нет дров (еловое {(fir == null ? "нет" : "есть")}, кедровое {(cedar == null ? "нет" : "есть")}) — в чертеже остались волчьи материалы");
            return;
        }
        bp.m_RequiredGear = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<BlueprintData.RequiredGearItem>(2);
        bp.m_RequiredGear[0] = new BlueprintData.RequiredGearItem { m_Item = fir, m_Count = 1 };
        bp.m_RequiredGear[1] = new BlueprintData.RequiredGearItem { m_Item = cedar, m_Count = 1 };
        Log.Msg($"PUR фигурка: крафт — {fir.name} x1, {cedar.name} x1");
    }

    /// <summary>Для разведки до меню: всё ли достроено.</summary>
    public static void DiagCheck()
    {
        var go = LoadGo(FigKey);
        var comps = new List<string>();
        if (go != null) foreach (var c in go.GetComponents<Component>()) comps.Add(c.GetIl2CppType().Name);
        Log.Msg($"PUR FIGCHECK украшение {go?.name}: [{string.Join(",", comps)}] деко={go?.GetComponent<DecorationItem>()?.GetCraftingDisplayName()} шейдер={go?.GetComponentInChildren<Renderer>()?.sharedMaterial?.shader?.name} текстура={go?.GetComponentInChildren<Renderer>()?.sharedMaterial?.mainTexture?.name}");
        var card = LoadGo(CardKey);
        Log.Msg($"PUR FIGCHECK карточка {card?.name}: имя={card?.GetComponent<GearItem>()?.DisplayName} иконка={card?.GetComponent<GearItem>()?.GetInventoryIconTexture()?.name}");
        Log.Msg($"PUR FIGCHECK чертёж в списке={BlueprintManager.Instance?.GetAllBlueprints()?.Contains(blueprint)} открыт={Unlocked(BlueprintManager.Instance)} игрой={BlueprintManager.Instance?.IsBlueprintUnlocked(BpName, false)}");
        Log.Msg($"PUR FIGCHECK обмен: награда={trade?.GetGainedItemData()?.name} иконка={trade?.GetGainedItemIcon()?.name} заголовок={trade?.BuildTradeExchangeHeader()}");
        var byGuid = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.Object)(Il2CppSystem.String)FigGuid).WaitForCompletion();
        Log.Msg($"PUR FIGCHECK по GUID: {byGuid?.name}, иконка по GUID: {Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)IconGuid).WaitForCompletion()?.name}, список: {Addressables.LoadAssetAsync<Texture2D>((Il2CppSystem.Object)(Il2CppSystem.String)ListIconGuid).WaitForCompletion()?.name}");
    }

    /// <summary>Копия всех полей m_* (свойства Il2CppInterop), кроме ID и ссылок внутрь чужого префаба.</summary>
    internal static void Copy(Il2CppSystem.Object from, Il2CppSystem.Object to)
    {
        if (from == null || to == null) return;
        var srcRoot = from.TryCast<Component>()?.transform.root;
        for (var type = from.GetType(); type != null && type.Namespace?.StartsWith("Il2Cpp") == true; type = type.BaseType)
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (!p.Name.StartsWith("m_") || p.Name == "m_InstanceID" || p.Name.EndsWith("Handle") || !p.CanWrite || !p.CanRead || p.GetIndexParameters().Length > 0) continue;
                object v;
                try { v = p.GetValue(from); } catch { continue; }
                if (srcRoot != null && (v is Component c && c != null && c.transform.root == srcRoot || v is GameObject g && g != null && g.transform.root == srcRoot)) continue;
                try { p.SetValue(to, v); } catch (Exception ex) { Log.Msg($"PUR фигурка: поле {type.Name}.{p.Name} не скопировано: {ex.Message}"); }
            }
    }

    public static void EnsureIn(BlueprintManager mgr)
    {
        var all = mgr?.m_AllBlueprints;
        if (all == null) return;
        if (blueprint != null && !all.Contains(blueprint)) all.Add(blueprint);
        if (FootWraps.Blueprint != null && !all.Contains(FootWraps.Blueprint)) all.Add(FootWraps.Blueprint);
        if (Underwear.Blueprint != null && !all.Contains(Underwear.Blueprint)) all.Add(Underwear.Blueprint);
        Clothes.EnsureIn(mgr);
        Bedroll.EnsureIn(mgr);
    }

    /// <summary>Открыт ли наш чертёж — по списку открытых (он же в сохранении), без правил игры про m_Locked.</summary>
    /// <summary>Игра хранит открытый чертёж под именем префаба результата (в сохранении остаётся только оно — проверено в забеге).</summary>
    static bool Unlocked(BlueprintManager mgr) => mgr?.m_UnlockedBlueprints?.Contains(FigKey) == true;

    /// <summary>Список крафта отбирает чертежи своим фильтром, мимо IsBlueprintUnlocked (проверено в забеге): без карточки — не показывать.</summary>
    [HarmonyPatch(typeof(Panel_Crafting), nameof(Panel_Crafting.ItemPassesFilter))]
    static class HideInCrafting
    {
        static void Postfix(BlueprintData __0, ref bool __result)
        {
            if (__result && __0 != null && __0.name == BpName && !Unlocked(BlueprintManager.Instance)) __result = false;
            // Своя одежда и спальник доступны на всех уровнях сложности (решение STRELOK 2026-11-09).
            // Раньше здесь было скрытие вне ЧИСТИЛИЩА.
        }
    }

    /// <summary>Игра считает «открытым» и запертый чертёж (в меню проверено: True без карточки) — наш открыт только карточкой.</summary>
    [HarmonyPatch(typeof(BlueprintManager), nameof(BlueprintManager.IsBlueprintUnlocked))]
    static class OnlyByCard
    {
        static void Postfix(BlueprintManager __instance, string __0, ref bool __result)
        {
            if (__0 == BpName) __result = Unlocked(__instance);
        }
    }

    [HarmonyPatch(typeof(BlueprintManager), nameof(BlueprintManager.GetAllBlueprints))]
    static class BpAll { static void Prefix(BlueprintManager __instance) => EnsureIn(__instance); }

    [HarmonyPatch(typeof(BlueprintManager), nameof(BlueprintManager.GetFilteredBlueprints))]
    static class BpFiltered { static void Prefix(BlueprintManager __instance) => EnsureIn(__instance); }

    [HarmonyPatch(typeof(BlueprintManager), nameof(BlueprintManager.FindBlueprintsForGear))]
    static class BpForGear { static void Prefix(BlueprintManager __instance) => EnsureIn(__instance); }
}
