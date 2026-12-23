using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using HarmonyLib;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Purgatory;

/// <summary>
/// Своя одежда на руках от первого лица: рукава пуховика и пуховые рукавицы.
///
/// Игра держит одежду рук отдельно: CHARACTER_FPSPlayer/NEW_FPHand_Rig/GAME_DATA/Clothing.
/// У наших вещей там ванильная модель (по данным — донор: свитер / шерстяные варежки).
/// Подменяем у неё меш на свой (HND1 из Resources: рукава 923 вершины, рукавицы 1370) и ставим
/// материал своей вещи со всеми тремя картами. Кости и bindpose остаются игровые — меш собран
/// в позе покоя скелета, порядок костей у моделей рук одинаковый.
///
/// Меш собирается лениво, по первой надобности: игра выгружает ассеты при загрузке меню.
/// </summary>
static class ParkaSleeves
{
    internal const string JacketKey = "GEAR_ImprovisedInsulatedJacket";
    internal const string MittensKey = "GEAR_ImprovisedInsulatedMittens";
    internal const string ShirtKey = "GEAR_ImprovisedShirt";

    /// <summary>Вшитые в dll меши: вещь → ресурс HND1.</summary>
    static readonly (string Key, string Resource)[] Items =
    {
        (JacketKey, "Chi.sleeves.bin"),
        (MittensKey, "Chi.mittens.bin"),
        (ShirtKey, "Chi.shirt_sleeves.bin"),
    };

    /// <summary>Рукавицы, под которые рукав поджимать не надо: пуховые узкие, поджатие им мешает.
    /// У ванильных рукавиц m_LayerPriority = 1, у куртки = 0 — игра подтыкала куртку под них.
    /// Уравниваем приоритет, и поджатия под этими вещами не будет (2026-11-17, STRELOK).
    /// Оленьих варежек (`GEAR_DeerSkinGloves`) тут нет: это вещь DeerSkinClothing, чужой приоритет
    /// наш мод не меняет. Правило у неё ванильное — под варежками рукав поджимается, как под
    /// кроличьими (2026-11-17, STRELOK).</summary>
    static readonly string[] NoTuckParts = { MittensKey };

    static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, int> meshBones = new Dictionary<string, int>();
    static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    static readonly HashSet<string> meshFailed = new HashSet<string>();
    static string mismatchLogged;
    static string loggedGear;
    static string signature;
    static float nextSweep;
    static bool s_ObhodFullLogged;

    /// <summary>Найденный контейнер рук и дешёвая подпись набора. Поиск объекта и полный разбор
    /// материалов — не каждые 0.25 с: только когда набор детей или приоритеты реально изменились.</summary>
    static Transform s_Root;
    static int s_RootScene;
    static string s_CheapKey;

    static (string Key, string Resource)? ItemOf(string keyOrName)
    {
        if (keyOrName == null) return null;
        foreach (var item in Items)
            if (keyOrName.IndexOf(item.Key, StringComparison.Ordinal) >= 0) return item;
        return null;
    }

    /// <summary>Материал своей вещи создаёт <see cref="Clothes"/>; без него подменять нечем.</summary>
    internal static void UseMaterial(string key, Material mat)
    {
        if (ItemOf(key) != null && mat != null) materials[key] = mat;
    }

    /// <summary>Обход активных моделей рук: игра переиспользует экземпляры и включает их по-разному.</summary>
    public static void Process()
    {
        if (Time.unscaledTime < nextSweep) return;
        nextSweep = Time.unscaledTime + 0.25f;
        try
        {
            var root = ClothingRoot();
            if (root == null) return;
            // Полный разбор (материалы, шейдер, queue, вес канала) — только когда набор изменился.
            var cheap = CheapKey(root);
            if (cheap != s_CheapKey) { s_CheapKey = cheap; LogContainer(root); }
            for (var i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                if (child == null || !child.gameObject.activeInHierarchy) continue;
                var fpc = child.GetComponent<FirstPersonClothing>();
                if (fpc != null) { NoTuck(fpc, root); Apply(fpc, "обход"); }
            }
            DumpPose();
            BakeIfNeeded(root);
        }
        catch (Exception ex)
        {
            // первый раз — со стеком (видно строку), дальше коротко, чтобы не залить лог
            if (!s_ObhodFullLogged) { s_ObhodFullLogged = true; PurgatoryMod.Log.Error("PUR руки FP, обход: " + ex); }
            else PurgatoryMod.Log.Error("PUR руки FP, обход: " + ex.Message);
        }
    }

    /// <summary>Контейнер рук ищется один раз: игра не пересоздаёт `CHARACTER_FPSPlayer` между сценами,
    /// а при смене сцены старая ссылка становится мёртвой (Unity-null) — тогда ищем заново.</summary>
    static Transform ClothingRoot()
    {
        var sceneId = 0;
        try { sceneId = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle; } catch { }
        if (s_Root != null && s_RootScene == sceneId) return s_Root;
        s_Root = null;
        s_RootScene = sceneId;
        s_CheapKey = null;
        var player = GameObject.Find("CHARACTER_FPSPlayer");
        if (player == null) return null;
        s_Root = player.transform.Find("NEW_FPHand_Rig/GAME_DATA/Clothing");
        return s_Root;
    }

    /// <summary>Дешёвая подпись контейнера: имена детей, их вещи, активность и приоритет слоя.
    /// Строки материалов сюда не входят — иначе пришлось бы читать шейдер на каждом тике,
    /// а меняются они только вместе с набором (вес канала и так опрашивается отдельным флагом).</summary>
    static string CheapKey(Transform root)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < root.childCount; i++)
        {
            var c = root.GetChild(i);
            if (c == null) continue;
            var fpc = c.GetComponent<FirstPersonClothing>();
            // мёртвый GearItem: обёртка не null, а get_name() кидает NRE — проверяем оператором ==
            var gear = fpc == null ? null : fpc.m_GearItem;
            sb.Append(Nm(c)).Append('|').Append(Nm(gear)).Append('|');
            sb.Append(c.gameObject.activeInHierarchy ? '1' : '0').Append('|');
            if (fpc != null) { try { sb.Append(fpc.m_LayerPriority); } catch { sb.Append('?'); } }
            sb.Append(' ');
        }
        return sb.ToString();
    }

    /// <summary>Что лежит в контейнере рук и за какими вещами закреплено — один раз на изменение.
    /// Печатаем и материал каждой части: очередь отрисовки (renderQueue) и Z-настройки — чтобы видеть,
    /// почему одна часть проступает через другую (2026-11-17, разбор «рукав поверх перчаток»).</summary>
    static void LogContainer(Transform root)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            var fpc = child != null ? child.GetComponent<FirstPersonClothing>() : null;
            var gear = fpc == null ? null : fpc.m_GearItem;
            sb.Append($"{Nm(child)}({Nm(gear)})");
            if (fpc != null)
            {
                try { sb.Append($" prio {fpc.m_LayerPriority}"); } catch { sb.Append(" prio ?"); }
                foreach (var smr in fpc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mat = smr != null ? smr.sharedMaterial : null;
                    var mesh = smr != null ? smr.sharedMesh : null;
                    var bs = "-";
                    if (mesh != null && mesh.blendShapeCount > 0)
                    {
                        try { bs = $"{mesh.GetBlendShapeName(0)}={smr.GetBlendShapeWeight(0):0.##}"; }
                        catch { bs = "вес не читается"; }
                    }
                    sb.Append($" [{Nm(smr)}: меш {Nm(mesh)}, мат {Nm(mat)}, " +
                              $"шейдер {ShaderName(mat)}, queue {Queue(mat)}, " +
                              $"ZWrite {IntProp(mat, "_ZWrite")}, ZTest {IntProp(mat, "_ZTest")}, " +
                              $"blend {mesh?.blendShapeCount ?? 0} ({bs})]");
                    // для сравнения «почему наши текстуры темнее»: разбираем материал ванильной вещи
                    var matName = Nm(mat);
                    if (mat != null && matName != "-" && !matName.StartsWith("Chi_", StringComparison.Ordinal))
                        Clothes.DumpMaterial("ванильный " + matName, mat);
                }
            }
            sb.Append(' ');
        }
        var now = sb.ToString();
        if (now == signature) return;
        signature = now;
        PurgatoryMod.Log.Msg("PUR руки в контейнере: " + now);
    }

    static string ShaderName(Material m)
    {
        try { return m != null && m.shader != null ? m.shader.name : "null"; }
        catch { return "?"; }
    }

    static int Queue(Material m)
    {
        try { return m != null ? m.renderQueue : -1; }
        catch { return -1; }
    }

    static string IntProp(Material m, string prop)
    {
        try { return m != null && m.HasProperty(prop) ? m.GetInt(prop).ToString() : "-"; }
        catch { return "?"; }
    }

    /// <summary>Имя объекта Unity, переживающее уничтоженный объект. У мёртвой обёртки `.name`
    /// кидает NRE, а `?.` такой объект не ловит (обёртка-то не null) — отсюда были падения
    /// обхода рук в 19:19 (2026-12-09).</summary>
    static string Nm(Object o)
    {
        if (o == null) return "-";
        try { return o.name ?? "-"; } catch { return "-"; }
    }

    [HarmonyPatch(typeof(ClothingSpawner), nameof(ClothingSpawner.CreateInstance))]
    static class OnCreate
    {
        static void Postfix(FirstPersonClothing __result) => Apply(__result, "CreateInstance");
    }

    [HarmonyPatch(typeof(FirstPersonClothing), nameof(FirstPersonClothing.Initialize))]
    static class OnInit
    {
        static void Postfix(FirstPersonClothing __instance) => Apply(__instance, "Initialize");
    }

    [HarmonyPatch(typeof(FirstPersonClothing), nameof(FirstPersonClothing.SetVisible))]
    static class OnVisible
    {
        static void Postfix(FirstPersonClothing __instance, bool __0)
        {
            if (__0) Apply(__instance, "SetVisible");
        }
    }

    static void Apply(FirstPersonClothing fpc, string from)
    {
        if (fpc == null) return;
        try
        {
            var gear = fpc.m_GearItem;
            var name = gear != null ? gear.name : null;
            var item = ItemOf(name);
            if (item == null) return;
            var key = item.Value.Key;
            if (!materials.TryGetValue(key, out var material) || material == null) return; // вещь ещё не собрана — повторит обход
            var own = OwnMesh(item.Value, key);
            if (own == null) return;
            var smr = ClothingRenderer(fpc);
            if (smr == null) { WarnOnce("нет SkinnedMeshRenderer"); return; }
            if (smr.sharedMesh == own) return;                  // уже подменили

            var orig = smr.sharedMesh;
            // Число костей нашего меша должно совпасть с bindpose игрового: иначе вершины
            // поедут по чужим матрицам (рукавицы живут на 22-костной модели рук).
            if (orig != null && meshBones.TryGetValue(key, out var nb) && nb != orig.bindposes.Length)
            {
                if (mismatchLogged != name)
                {
                    mismatchLogged = name;
                    PurgatoryMod.Log.Warning($"PUR руки FP: {name} — костей меша {nb}, bindpose модели " +
                                                 $"{orig.bindposes.Length}: меш не подменяю");
                }
                return;
            }
            if (orig != null) own.bindposes = orig.bindposes;   // кости и поза — игровые
            smr.sharedMesh = own;
            // Эксперимент «материал»: с флагом оставляем родной материал модели рук,
            // чтобы понять, не в нём ли причина пересечения с рукавом.
            var keepNative = key == MittensKey && NativeMaterialFlag();
            if (!keepNative) smr.sharedMaterial = material;
            else if (nativeLogged != name)
            {
                nativeLogged = name;
                PurgatoryMod.Log.Msg($"PUR руки FP: {name} — родной материал модели (проверка), " +
                                         $"был '{orig?.name ?? "-"}'");
            }
            if (loggedGear == name) return;
            loggedGear = name;
            LogRenderers(fpc);
            PurgatoryMod.Log.Msg($"PUR руки FP: {name} -> {own.vertexCount} вершин, bindpose {own.bindposes.Length} ({from}), " +
                                     $"материал '{material.name}': _MainTex '{TexName(material, "_MainTex")}', " +
                                     $"dmg '{TexName(material, "_dmg_texture")}', blend '{TexName(material, "_blendmap")}'");
        }
        catch (Exception ex) { PurgatoryMod.Log.Error($"PUR руки FP, {from}: " + ex); }
    }

    /// <summary>Рукавицы подтыкаются под рукава: приоритет −1, у куртки 0. У ванильных рукавиц
    /// приоритет 1 — тогда поджималась куртка; нам нужно наоборот (2026-11-18, STRELOK).
    /// Без канала поджатия (HND2) игра нечего стягивать — меш идёт с дельтами.</summary>
    static string noTuckLogged;
    static void NoTuck(FirstPersonClothing fpc, Transform root)
    {
        var gear = fpc.m_GearItem;
        var name = gear != null ? gear.name : null;
        if (name == null) return;
        var match = false;
        foreach (var key in NoTuckParts) if (name.IndexOf(key, StringComparison.Ordinal) >= 0) { match = true; break; }
        if (!match) return;
        try
        {
            var sleeve = SleeveAbove(root, fpc.transform);
            var target = EffectiveTuckPriority(sleeve);
            var before = fpc.m_LayerPriority;
            if (before == target) return;
            fpc.m_LayerPriority = target;
            noTuckLogged = name + "/" + target;
            PurgatoryMod.Log.Msg($"PUR руки FP: {name} — приоритет слоя {before} -> {target} " +
                                     (sleeve ? "(над рукавицей есть рукав: поджимаемся под него)"
                                             : "(рукава нет: остаёмся пухлыми)"));
        }
        catch (Exception ex) { WarnOnce("приоритет рукавиц не выставлен — " + ex.GetType().Name); }
    }

    /// <summary>Есть ли над рукавицей рукав. Приоритетом это не различить: у кожи рук тоже 0
    /// (`FPH_BareArms_M(-) prio 0`), поэтому на голой руке поджатие включалось и манжета резала кожу
    /// (2026-11-18, STRELOK). Признак рукава — канал поджатия в модели: у курток и рубашек
    /// `Tucked.*` есть, у кожи `blend 0`.</summary>
    static bool SleeveAbove(Transform root, Transform self)
    {
        for (var i = 0; i < root.childCount; i++)
        {
            var child = root.GetChild(i);
            if (child == null || child == self || !child.gameObject.activeInHierarchy) continue;
            var fpc = child.GetComponent<FirstPersonClothing>();
            if (fpc == null || fpc.m_GearItem == null) continue;      // кожа без вещи — не рукав
            foreach (var smr in fpc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr != null ? smr.sharedMesh : null;
                if (mesh == null || mesh.blendShapeCount == 0) continue;
                try
                {
                    var shape = mesh.GetBlendShapeName(0);
                    if (shape != null && shape.StartsWith("Tucked", StringComparison.Ordinal)) return true;
                }
                catch { }
            }
        }
        return false;
    }

    /// <summary>Приоритет слоя наших рукавиц: под рукавом ниже куртки (0) — тогда игра стягивает
    /// рукавицу каналом HND2; без рукава выше кожи (0) — тогда не стягивает ничего и манжета
    /// остаётся пухлой. Флаг `hands-no-tuck.flag` по-прежнему ставит 0 (проверка «как у обмоток»).</summary>
    const int TuckUnderSleeve = -1;
    const int TuckAboveSkin = 1;

    static int noTuckFlagState;
    static int EffectiveTuckPriority(bool sleeve)
    {
        if (noTuckFlagState == 0)
        {
            try
            {
                var flag = Store.PathOf("hands-no-tuck.flag");
                noTuckFlagState = File.Exists(flag) ? 2 : 1;
            }
            catch { noTuckFlagState = 1; }
        }
        return noTuckFlagState == 2 ? 0 : (sleeve ? TuckUnderSleeve : TuckAboveSkin);
    }

    static string nativeLogged;
    static int nativeFlagState;
    /// <summary>Флаг `UserData\Purgatory\hands-native-material.flag` — оставить родной материал модели.</summary>
    static bool NativeMaterialFlag()
    {
        if (nativeFlagState == 0)
        {
            try
            {
                var flag = Store.PathOf("hands-native-material.flag");
                nativeFlagState = File.Exists(flag) ? 2 : 1;
            }
            catch { nativeFlagState = 1; }
        }
        return nativeFlagState == 2;
    }
    /// снимается один раз, когда в контейнере есть наша вещь. Строка на каждую кость: имя, позиция, поворот.</summary>
    static int poseState;   // 0 — не проверяли, 1 — флага нет, 2 — снимаю, 3 — снято
    static float nextPoseCheck;
    static float nextPoseShot;
    static readonly string[] PoseBones =
    {
        "LeftShoulderJoint", "LeftUpperArmTwist", "LeftElbowJoint", "LeftForeArm_Twist01",
        "LeftForeArmTwist02", "LeftForeArmTwist03", "LeftWristJoint", "LeftPalm",
        "RightShoulderJoint", "RightUpperArmTwist", "RightElbowJoint", "RightForeArm_Twist01",
        "RightForeArmTwist02", "RightForeArmTwist03", "RightWristJoint", "RightPalm",
    };

    static void DumpPose()
    {
        try
        {
            if (poseState == 0 || poseState == 1)
            {
                if (Time.unscaledTime < nextPoseCheck) return;
                nextPoseCheck = Time.unscaledTime + 2f;
                var flag = Store.PathOf("hands-pose.flag");
                poseState = File.Exists(flag) ? 2 : 1;
                if (poseState == 2) PurgatoryMod.Log.Msg("PUR поза рук: флаг найден, снимок после надевания");
            }
            if (poseState != 2) return;
            if (Time.unscaledTime < nextPoseShot) return;
            nextPoseShot = Time.unscaledTime + 0.5f;
            var player = GameObject.Find("CHARACTER_FPSPlayer");
            var rig = player != null ? player.transform.Find("NEW_FPHand_Rig") : null;
            if (rig == null) return;
            var sb = new StringBuilder();
            var rigPos = rig.position;
            var rigRot = rig.rotation;
            sb.Append($"RIG {rigPos.x:F4},{rigPos.y:F4},{rigPos.z:F4} {rigRot.x:F4},{rigRot.y:F4},{rigRot.z:F4},{rigRot.w:F4} | ");
            foreach (var name in PoseBones)
            {
                var t = FindDeep(rig, name);
                if (t == null) continue;
                // поза относительно корня рига: абсолютные координаты привязаны к камере игрока
                var p = Quaternion.Inverse(rigRot) * (t.position - rigPos);
                var q = Quaternion.Inverse(rigRot) * t.rotation;
                sb.Append($"{name} {p.x:F4},{p.y:F4},{p.z:F4} {q.x:F4},{q.y:F4},{q.z:F4},{q.w:F4}; ");
            }
            PurgatoryMod.Log.Msg("PUR поза рук: " + sb);
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR поза рук: " + ex.Message); }
    }

    static Transform FindDeep(Transform root, string name)
    {
        if (root.name == name) return root;
        for (var i = 0; i < root.childCount; i++)
        {
            var found = FindDeep(root.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }

    /// <summary>Снимок деформированных вершин: игра сама считает скиннинг (`BakeMesh`) в текущей позе,
    /// мы пишем вершины в файл — по ним собирается сцена Blender. Флаг `hands-bake.flag`.</summary>
    static int bakeState;
    static float nextBakeCheck;
    static float nextBakeShot;
    static int bakeIndex;

    static void BakeIfNeeded(Transform root)
    {
        if (bakeState == 0 || bakeState == 1)
        {
            if (Time.unscaledTime < nextBakeCheck) return;
            nextBakeCheck = Time.unscaledTime + 2f;
            var flag = Store.PathOf("hands-bake.flag");
            bakeState = File.Exists(flag) ? 2 : 1;
            if (bakeState == 2) PurgatoryMod.Log.Msg("PUR снимок меша: флаг найден");
        }
        if (bakeState != 2 || Time.unscaledTime < nextBakeShot) return;
        nextBakeShot = Time.unscaledTime + 1f;
        try
        {
            var dir = Store.Dir;
            var sb = new StringBuilder();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null || !smr.gameObject.activeInHierarchy) continue;
                var geo = smr.sharedMesh;
                if (geo == null) continue;
                var fpc = smr.GetComponentInParent<FirstPersonClothing>();
                var gear = fpc != null ? fpc.m_GearItem : null;
                var gname = gear != null ? gear.name : "?";
                var baked = new Mesh();
                smr.BakeMesh(baked);
                var verts = baked.vertices;
                sb.Append($"MESH {gname}|{smr.name}|{verts.Length}\n");
                for (var i = 0; i < verts.Length; i++)
                {
                    var p = smr.transform.TransformPoint(verts[i]);
                    sb.Append($"{p.x:F5} {p.y:F5} {p.z:F5}\n");
                }
                Object.Destroy(baked);
            }
            var path = Path.Combine(dir, $"baked_{bakeIndex++}.txt");
            File.WriteAllText(path, sb.ToString());
            PurgatoryMod.Log.Msg($"PUR снимок меша: {path} ({sb.Length} симв.)");
        }
        catch (Exception ex) { PurgatoryMod.Log.Warning("PUR снимок меша: " + ex.Message); }
    }

    /// <summary>У модели рук бывает два меша: голая кожа (под одеждой) и сама одежда.
    /// Подменять надо одежный — у него шейдер одежды и карты износа; кожу не трогаем.</summary>
    static SkinnedMeshRenderer ClothingRenderer(FirstPersonClothing fpc)
    {
        SkinnedMeshRenderer fallback = null;
        foreach (var smr in fpc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null) continue;
            fallback = smr;
            var mat = smr.sharedMaterial;
            if (mat == null) continue;
            if (mat.HasProperty("_dmg_texture") || mat.HasProperty("_blendmap")) return smr;
            if (mat.name != null && mat.name.StartsWith("CLTH_", StringComparison.Ordinal)) return smr;
        }
        return fallback;
    }

    /// <summary>Что за меши у модели рук — один раз на вещь: видно, какой подменили.</summary>
    static void LogRenderers(FirstPersonClothing fpc)
    {
        var sb = new StringBuilder();
        foreach (var smr in fpc.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (smr == null) continue;
            var mesh = smr.sharedMesh;
            var mat = smr.sharedMaterial;
            sb.Append($"[{Nm(smr)}: меш {Nm(mesh)}, материал {Nm(mat)}] ");
        }
        PurgatoryMod.Log.Msg($"PUR руки FP: меши модели {fpc.name}: {sb}");
    }

    static string TexName(Material material, string property)
    {
        try
        {
            var t = material.GetTexture(property);
            return t != null ? t.name : "null";
        }
        catch { return "?"; }
    }

    static bool warned;
    static void WarnOnce(string what)
    {
        if (warned) return;
        warned = true;
        PurgatoryMod.Log.Warning("PUR руки FP: " + what);
    }

    /// <summary>Меш своей вещи из вшитого ресурса; собирается один раз.</summary>
    static Mesh OwnMesh((string Key, string Resource) item, string key)
    {
        if (meshes.TryGetValue(key, out var ready) && ready != null) return ready;
        if (meshFailed.Contains(key)) return null;
        try
        {
            using var stream = typeof(ParkaSleeves).Assembly.GetManifestResourceStream(item.Resource);
            if (stream == null) throw new InvalidOperationException("нет ресурса " + item.Resource);
            using var br = new BinaryReader(stream);
            var data = ReadMesh(br, item.Resource);
            var built = BuildMesh(data);
            Object.DontDestroyOnLoad(built);
            meshes[key] = built;
            meshBones[key] = data.Bones;
            PurgatoryMod.Log.Msg($"PUR руки FP: меш {item.Resource} — вершин {data.Vertices}, " +
                                     $"полигонов {data.Triangles}, костей {data.Bones}, bindpose {data.Bindposes}");
            return built;
        }
        catch (Exception ex)
        {
            meshFailed.Add(key);
            PurgatoryMod.Log.Error("PUR руки FP: меш — " + ex);
            return null;
        }
    }

    sealed class MeshData
    {
        public int Vertices, Triangles, Bones, Bindposes;
        public Vector3[] Positions, Normals;
        public Vector2[] Uvs;
        public BoneWeight[] Weights;
        public int[] Indices;
        public Vector3[] Deltas;      // HND2: дельты блендшейпа поджатия (иначе null)
    }

    static MeshData ReadMesh(BinaryReader br, string resource)
    {
        var magic = br.ReadBytes(4);
        if (magic[0] != (byte)'H' || magic[1] != (byte)'N' || magic[2] != (byte)'D')
            throw new InvalidOperationException("не тот формат меша: " + resource);
        var hasShapes = magic[3] == (byte)'2';
        var data = new MeshData
        {
            Vertices = br.ReadInt32(),
            Triangles = br.ReadInt32(),
            Bones = br.ReadInt32(),
            Bindposes = br.ReadInt32(),
        };
        var nv = data.Vertices;
        data.Positions = new Vector3[nv];
        for (var i = 0; i < nv; i++) data.Positions[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
        data.Normals = new Vector3[nv];
        for (var i = 0; i < nv; i++) data.Normals[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
        data.Uvs = new Vector2[nv];
        for (var i = 0; i < nv; i++) data.Uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
        var bones = new int[nv * 4];
        for (var i = 0; i < bones.Length; i++) bones[i] = br.ReadInt32();
        var weights = new float[nv * 4];
        for (var i = 0; i < weights.Length; i++) weights[i] = br.ReadSingle();
        data.Weights = new BoneWeight[nv];
        for (var i = 0; i < nv; i++)
            data.Weights[i] = new BoneWeight
            {
                boneIndex0 = bones[i * 4], weight0 = weights[i * 4],
                boneIndex1 = bones[i * 4 + 1], weight1 = weights[i * 4 + 1],
                boneIndex2 = bones[i * 4 + 2], weight2 = weights[i * 4 + 2],
                boneIndex3 = bones[i * 4 + 3], weight3 = weights[i * 4 + 3],
            };
        data.Indices = new int[data.Triangles * 3];
        for (var i = 0; i < data.Indices.Length; i++) data.Indices[i] = br.ReadInt32();
        if (hasShapes)
        {
            data.Deltas = new Vector3[nv];
            for (var i = 0; i < nv; i++) data.Deltas[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
        }
        return data;
    }

    static Mesh BuildMesh(MeshData data)
    {
        var nv = data.Vertices;
        var vArr = new Il2CppStructArray<Vector3>(nv);
        for (var i = 0; i < nv; i++) vArr[i] = data.Positions[i];
        var nArr = new Il2CppStructArray<Vector3>(nv);
        for (var i = 0; i < nv; i++) nArr[i] = data.Normals[i];
        var uvArr = new Il2CppStructArray<Vector2>(nv);
        for (var i = 0; i < nv; i++) uvArr[i] = data.Uvs[i];
        var tArr = new Il2CppStructArray<int>(data.Indices.Length);
        for (var i = 0; i < data.Indices.Length; i++) tArr[i] = data.Indices[i];
        var bArr = new Il2CppStructArray<BoneWeight>(nv);
        for (var i = 0; i < nv; i++) bArr[i] = data.Weights[i];

        var built = new Mesh();
        built.vertices = vArr;
        built.normals = nArr;
        built.uv = uvArr;
        built.triangles = tArr;
        built.boneWeights = bArr;

        // HND2: канал поджатия. Игра сама ставит SetBlendShapeWeight(0, вес), когда сверху
        // надевается часть с большим m_LayerPriority (перчатки/рукавицы) — как у ванильного
        // WoolSweater с каналом Tucked.WoolSweaterTucked.
        if (data.Deltas != null)
        {
            var dArr = new Il2CppStructArray<Vector3>(nv);
            var zArr = new Il2CppStructArray<Vector3>(nv);
            for (var i = 0; i < nv; i++)
            {
                dArr[i] = data.Deltas[i];
                zArr[i] = Vector3.zero;
            }
            built.AddBlendShapeFrame("Tucked.Sleeves", 100f, dArr, zArr, zArr);
            var maxDelta = 0f;
            var moved = 0;
            for (var i = 0; i < nv; i++)
            {
                var m = data.Deltas[i].magnitude;
                if (m > 1e-4f) moved++;
                if (m > maxDelta) maxDelta = m;
            }
            // Читаем канал обратно из Unity: если AddBlendShapeFrame не сохранил дельты,
            // в меше будет ноль — тогда виноват не шейдер, а передача массива.
            var backV = new Il2CppStructArray<Vector3>(nv);
            var backN = new Il2CppStructArray<Vector3>(nv);
            var backT = new Il2CppStructArray<Vector3>(nv);
            var backMax = 0f;
            try
            {
                built.GetBlendShapeFrameVertices(0, 0, backV, backN, backT);
                for (var i = 0; i < nv; i++)
                {
                    var m = backV[i].magnitude;
                    if (m > backMax) backMax = m;
                }
            }
            catch (Exception ex) { PurgatoryMod.Log.Warning("PUR руки FP: чтение канала — " + ex.Message); }
            PurgatoryMod.Log.Msg($"PUR руки FP: канал поджатия добавлен, вершин {nv}, " +
                                     $"с дельтой {moved}, макс {maxDelta * 1000f:0.0} мм, " +
                                     $"каналов в меше {built.blendShapeCount}, " +
                                     $"обратно прочитано макс {backMax * 1000f:0.0} мм");
        }
        return built;
    }
}
