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
    [Header("Spatial geometry")]
    [Tooltip("Areal radius R/b = (1 + |q|^p)^(1/p). p = 2 is Ellis.")]
    [Range(2f, 12f)] public float spatialShapeExponent = 2f;
    [Tooltip("Log10 of proper radial distance per coordinate unit at the throat.")]
    [Range(-3f, 3f)] public float logThroatStretch;
    [Range(-3f, 3f)] public float logShellStretch;
    [Range(0.25f, 10f)] public float stretchShellDistance = 1f;

    [Header("Time dilation")]
    [Range(-3f, 1f)] public float logThroatRate;
    [Range(-3f, 1f)] public float logShellRate;
    [Range(0.25f, 5f)] public float shellDistance = 1f;
    public float ThroatRadius => Mathf.Max(0.005f, Mathf.Abs(transform.localScale.x) * 0.5f);

    private void OnEnable() => active.Add(this);
    private void OnDisable() => active.Remove(this);
    public float ShapeExponent => Mathf.Clamp(spatialShapeExponent, 2f, 12f);
    public float StretchShellDistance => Mathf.Clamp(stretchShellDistance, 0.25f, 10f);
    public float LapseShellDistance => Mathf.Clamp(shellDistance, 0.25f, 5f);

    // q is the signed radial coordinate in throat-radius units, not proper
    // distance when S differs from one. Unity uses the near-side areal radius.
    public double NearSideCoordinate(double arealRadius)
    {
        double r = System.Math.Max(1.0, arealRadius / ThroatRadius);
        double p = ShapeExponent;
        return r * System.Math.Pow(System.Math.Max(0.0, 1.0 - System.Math.Pow(r, -p)), 1.0/p);
    }

    public double ArealRadius(double q)
    {
        double a = System.Math.Abs(q);
        double p = ShapeExponent;
        double r = a <= 1.0 ? System.Math.Pow(1.0 + System.Math.Pow(a,p),1.0/p)
            : a * System.Math.Pow(1.0 + System.Math.Pow(1.0/a,p),1.0/p);
        return ThroatRadius*r;
    }

    public double Stretch(double q) => WormholeClocks.Lapse(q, StretchShellDistance,
        Mathf.Clamp(logThroatStretch,-3f,3f), Mathf.Clamp(logShellStretch,-3f,3f));

    public double Lapse(double q) => WormholeClocks.Lapse(q,LapseShellDistance,logThroatRate,logShellRate);

    public float EffectiveSOI
    {
        get
        {
            float q = 2f * Mathf.Max(LapseShellDistance, StretchShellDistance);
            float p = ShapeExponent;
            float r = q * Mathf.Pow(1f + Mathf.Pow(1f/q, p), 1f/p);
            return Mathf.Max(8f, sphereOfInfluence, r + 1f);
        }
    }

    private void OnValidate()
    {
        spatialShapeExponent = ShapeExponent;
        stretchShellDistance = StretchShellDistance;
        shellDistance = LapseShellDistance;
        logThroatStretch = Mathf.Clamp(logThroatStretch, -3f, 3f);
        logShellStretch = Mathf.Clamp(logShellStretch, -3f, 3f);
    }
    private void OnDrawGizmos()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, ThroatRadius);
    }
}
