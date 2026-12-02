using System.Collections.Generic;
using UnityEngine;

// This tells the CPU what objects are black holes.
public class RayTracedBlackHole : MonoBehaviour
{
    private static readonly List<RayTracedBlackHole> active = new List<RayTracedBlackHole>();
    public static IReadOnlyList<RayTracedBlackHole> Active => active;

    public float blackHoleSOIMultiplier = 1.0f;
    public float SchwarzschildRadius => transform.localScale.x * 0.5f;

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);
}
