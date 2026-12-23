using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Il2Cpp;
using Il2CppTLD.Gear;
using Il2CppTLD.IntBackedUnit;
using UnityEngine;

namespace Purgatory;

/// <summary>Спальник: разведка — иконки, устройство ванильных спальников и поля компонентов.</summary>
static partial class Bedroll
{
    /// <summary>Разведка иконок: чем игра рисует волоку и лосиную сумку — чтобы понять, откуда чужая иконка.</summary>
    public static void DiagIcons()
    {
        foreach (var key in new[] { "GEAR_Travois", "GEAR_MooseHideBag", Key })
        {
            var gi = Figurine.LoadGo(key)?.GetComponent<GearItem>();
            var d = gi?.m_GearItemData;
            string tex = "нет данных";
            string inv = "нет предмета";
            try
            {
                var simple = d?.m_IconData?.TryCast<GearItemInventoryIconSimpleData>();
                tex = simple != null ? (simple.m_Icon?.name ?? "(пусто)") : (d?.m_IconData == null ? "iconData=null" : "не Simple");
                if (gi != null) inv = gi.GetInventoryIconTexture()?.name ?? "(null)";
            }
            catch (Exception ex) { tex = "ошибка " + ex.GetType().Name; }
            Log.Msg($"PUR ICON {key}: предмет={gi?.name} данные={d?.name} iconData={d?.m_IconData?.GetIl2CppType().Name} текстура={tex} инвентарь={inv}");
        }
    }

    /// <summary>Разведка для меню: что лежит в ванильных спальниках (компоненты, дети, все поля).</summary>
    public static void Dump()
    {
        foreach (var key in new[] { DonorKey, VanillaKey })
        {
            try { DumpOne(key); }
            catch (Exception ex) { Log.Error($"PUR BR {key}: {ex}"); }
        }
    }

    static void DumpOne(string key)
    {
        var go = Figurine.LoadGo(key);
        if (go == null) { Log.Warning($"PUR BR {key}: префаб не загрузился"); return; }
        Log.Msg($"PUR BR {key}: префаб «{go.name}»");
        DumpTree(go.transform, go.transform, key);
        foreach (var c in go.GetComponents<Component>())
        {
            var name = c.GetIl2CppType().Name;
            Log.Msg($"PUR BR {key}: === {name}");
            try { DumpComponent(c, key); }
            catch (Exception ex) { Log.Warning($"PUR BR {key}: {name}: {ex.Message}"); }
        }
        var gi = go.GetComponent<GearItem>();
        if (gi == null) { Log.Warning($"PUR BR {key}: нет GearItem"); return; }
        Log.Msg($"PUR BR {key}: имя «{gi.DisplayName}», в инвентаре «{gi.m_GearItemData?.m_LocalizedName?.m_LocalizationID}»");
        if (gi.m_GearItemData != null)
        {
            Log.Msg($"PUR BR {key}: --- данные предмета {gi.m_GearItemData.name}");
            DumpFields(gi.m_GearItemData, key);
        }
    }

    /// <summary>Поля компонента: тип прокси у GetComponents — базовый, поэтому через TryCast.</summary>
    static void DumpComponent(Component c, string key)
    {
        if (c.TryCast<Bed>() is Bed bed) DumpFields(bed, key);
        else if (c.TryCast<Inspect>() is Inspect ins) DumpFields(ins, key);
        else if (c.TryCast<DegradeOnUse>() is DegradeOnUse deg) DumpFields(deg, key);
        else if (c.TryCast<Harvest>() is Harvest hv) DumpFields(hv, key);
        else if (c.TryCast<HarvestBase>() is HarvestBase hb) DumpFields(hb, key);
        else if (c.TryCast<GearItem>() is GearItem gi) DumpFields(gi, key);
        else if (c.TryCast<Repairable>() is Repairable rp) DumpFields(rp, key);
        else Log.Msg($"PUR BR {key}:     (поля этого типа не снимаются)");
    }

    static void DumpTree(Transform root, Transform t, string key)
    {
        var path = t == root ? "." : t.name;
        var comps = new List<string>();
        foreach (var c in t.GetComponents<Component>())
        {
            var s = c.GetIl2CppType().Name;
            if (c.TryCast<Renderer>() is Renderer r && r.sharedMaterial != null)
                s += $"«{r.sharedMaterial.name}»/шейдер {r.sharedMaterial.shader?.name}/tex {r.sharedMaterial.mainTexture?.name}";
            if (c.TryCast<Collider>() is Collider k) s += $"(коллайдер {k.GetIl2CppType().Name})";
            if (c.TryCast<Rigidbody>() is Rigidbody rb) s += $"(mass {rb.mass:0.###}, kinematic {rb.isKinematic}, gravity {rb.useGravity})";
            comps.Add(s);
        }
        Log.Msg($"PUR BR {key}: узел {path} active={t.gameObject.activeSelf} layer={t.gameObject.layer} pos={V(t.localPosition)} scale={V(t.localScale)} [{string.Join(", ", comps)}]");
        for (int i = 0; i < t.childCount; i++) DumpTree(root, t.GetChild(i), key);
    }

    static void DumpFields(Il2CppSystem.Object o, string key)
    {
        if (o == null) return;
        for (var type = o.GetType(); type != null && type.Namespace?.StartsWith("Il2Cpp") == true; type = type.BaseType)
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (!p.Name.StartsWith("m_") || p.Name == "m_InstanceID" || p.Name.EndsWith("Handle") || !p.CanRead || p.GetIndexParameters().Length > 0) continue;
                string val;
                try { val = Fmt(p.GetValue(o)); } catch (Exception ex) { val = "ошибка " + ex.GetType().Name; }
                Log.Msg($"PUR BR {key}:     {type.Name}.{p.Name} = {val}");
            }
    }

    static string Fmt(object v)
    {
        if (v == null) return "null";
        if (v is string s) return s.Length == 0 ? "\"\"" : s;
        if (v is LocalizedString ls) return $"«{ls.m_LocalizationID}»";
        if (v is ItemWeight w) return $"{w / ItemWeight.FromKilograms(1f):0.###} кг";
        if (v is UnityEngine.Object uo) return $"{uo.GetType().Name}«{uo.name}»";
        if (v is Vector3 vec) return V(vec);
        if (v is Enum e) return e.ToString();
        if (v is IEnumerable en)
        {
            var parts = new List<string>();
            int n = 0;
            try { foreach (var x in en) { if (n++ >= 12) { parts.Add("…"); break; } parts.Add(Fmt(x)); } }
            catch { return v.GetType().Name + "(?)"; }
            return "[" + string.Join(", ", parts) + "]";
        }
        return v.ToString();
    }

    static string V(Vector3 v) => $"({v.x:0.###},{v.y:0.###},{v.z:0.###})";
}
