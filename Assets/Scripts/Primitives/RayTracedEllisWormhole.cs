using System.Collections.Generic;
using UnityEngine;

// Scene primitive, following RayTracedBlackHole's registration and diameter convention.
[ExecuteAlways]
public sealed class RayTracedEllisWormhole : MonoBehaviour
{
    private static readonly List<RayTracedEllisWormhole> active = new List<RayTracedEllisWormhole>();
    public static IReadOnlyList<RayTracedEllisWormhole> Active => active;

    [Range(8f, 256f)] public float sphereOfInfluence = 16f;
    [Range(16, 10000)] public int stepLimit = 10000;
    [Range(-3f, 1f)] public float logThroatRate;
    [Range(-3f, 1f)] public float logShellRate;
    [Range(0.25f, 5f)] public float shellDistance = 1f;
    public float ThroatRadius => Mathf.Max(0.005f, Mathf.Abs(transform.localScale.x) * 0.5f);

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);
    private void OnValidate() { shellDistance = Mathf.Clamp(shellDistance, 0.25f, 5f); }
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, ThroatRadius);
    }
}
