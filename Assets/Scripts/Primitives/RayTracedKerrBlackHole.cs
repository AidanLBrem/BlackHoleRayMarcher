using System.Collections.Generic;
using UnityEngine;

// Scene primitive, following RayTracedBlackHole's registration and diameter convention.
[ExecuteAlways]
public sealed class RayTracedKerrBlackHole : MonoBehaviour
{
    private static readonly List<RayTracedKerrBlackHole> active = new List<RayTracedKerrBlackHole>();
    public static IReadOnlyList<RayTracedKerrBlackHole> Active => active;

    [Range(8f, 256f)] public float sphereOfInfluence = 32f;
    [Range(16, 10000)] public int stepLimit = 10000;
    [Range(-1f, 1f)] public float spin = 0.9f;
    public float GravitationalRadius => Mathf.Max(0.005f, Mathf.Abs(transform.localScale.x) * 0.5f);
    public float HorizonRadius => GravitationalRadius * (1f + Mathf.Sqrt(Mathf.Max(0f, 1f - spin * spin)));

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);
    private void OnValidate() { spin = Mathf.Clamp(spin, -1f, 1f); }
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, HorizonRadius);
    }
}
