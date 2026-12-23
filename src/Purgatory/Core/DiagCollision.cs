using Il2Cpp;
using UnityEngine;

namespace Purgatory;

/// <summary>
/// Разведка дропа: чем вещь «стоит» на земле — коллайдеры, Rigidbody, узлы и их повороты.
/// Нужна, когда дроп прыгает при переноске или ложится в двух разных положениях:
/// сравнить свою вещь с ванильной того же слота (2026-11-21, рукавицы).
/// </summary>
static class DiagCollision
{
    static MelonLoader.MelonLogger.Instance Log => PurgatoryMod.Log;
    public static void Dump(params string[] keys)
    {
        foreach (var key in keys)
        {
            var go = Figurine.LoadGo(key);
            if (go == null) { Log.Msg($"PUR DROP {key}: префаба нет"); continue; }

            var root = go.transform;
            Log.Msg($"PUR DROP {key}: слой {go.layer} поворот {V(root.eulerAngles)} масштаб {V(root.lossyScale)}");

            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                Log.Msg($"PUR DROP {key} узел {Path(root, t)}: поз {V(t.localPosition)} пов {V(t.localEulerAngles)} масштаб {V(t.localScale)} активен {t.gameObject.activeSelf}");

            foreach (var c in go.GetComponentsInChildren<BoxCollider>(true))
                Log.Msg($"PUR DROP {key} Box {Path(root, c.transform)}: центр {V(c.center)} размер {V(c.size)} триггер {c.isTrigger} включён {c.enabled}");

            foreach (var c in go.GetComponentsInChildren<SphereCollider>(true))
                Log.Msg($"PUR DROP {key} Sphere {Path(root, c.transform)}: центр {V(c.center)} r {c.radius:0.###}");

            foreach (var c in go.GetComponentsInChildren<CapsuleCollider>(true))
                Log.Msg($"PUR DROP {key} Capsule {Path(root, c.transform)}: центр {V(c.center)} r {c.radius:0.###} h {c.height:0.###} ось {c.direction}");

            foreach (var c in go.GetComponentsInChildren<MeshCollider>(true))
                Log.Msg($"PUR DROP {key} Mesh {Path(root, c.transform)}: выпуклый {c.convex}");

            foreach (var rb in go.GetComponentsInChildren<Rigidbody>(true))
                Log.Msg($"PUR DROP {key} RB {Path(root, rb.transform)}: масса {rb.mass:0.###} drag {rb.drag:0.###} angDrag {rb.angularDrag:0.###} " +
                        $"гравитация {rb.useGravity} кинематик {rb.isKinematic} ограничения {rb.constraints} центр масс {V(rb.centerOfMass)} " +
                        $"обнаружение {rb.collisionDetectionMode}");
        }
    }

    static string Path(Transform root, Transform t) => t == root ? "." : t.name;

    static string V(Vector3 v) => $"({v.x:0.###},{v.y:0.###},{v.z:0.###})";
}
