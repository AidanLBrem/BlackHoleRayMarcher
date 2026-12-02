using System.Collections.Generic;
using UnityEngine;

// Scene primitive, following RayTracedBlackHole's registration and diameter convention.
public sealed class RayTracedKerrBlackHole : MonoBehaviour
{
    private static readonly List<RayTracedKerrBlackHole> active = new List<RayTracedKerrBlackHole>();
    public static IReadOnlyList<RayTracedKerrBlackHole> Active => active;

    public float spin = 0.9f;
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
