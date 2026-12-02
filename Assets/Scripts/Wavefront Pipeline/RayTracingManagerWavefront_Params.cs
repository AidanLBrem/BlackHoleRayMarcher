using System;
using System.Collections.Generic;
using UnityEngine;
using Debug = UnityEngine.Debug;
using UnityEngine.Profiling;

public partial class RayTracingManagerWavefront
{
    bool ShouldResetAccumulation(Camera cam)
    {
        if (!historyInitialized)
        {
            lastCameraPosition = cam.transform.position;
            lastCameraRotation = cam.transform.rotation;
            lastCameraFov      = cam.fieldOfView;
            lastScreenWidth    = Screen.width;
            lastScreenHeight   = Screen.height;
            historyInitialized = true;
            return true;
        }

        float posDelta = Vector3.Distance(cam.transform.position, lastCameraPosition);
        float rotDelta = Quaternion.Angle(cam.transform.rotation, lastCameraRotation);
        float fovDelta = Mathf.Abs(cam.fieldOfView - lastCameraFov);

        bool changed =
            posDelta > 0.0005f || rotDelta > 0.05f || fovDelta > 0.01f ||
            Screen.width != lastScreenWidth || Screen.height != lastScreenHeight;

        if (changed)
        {
            lastCameraPosition = cam.transform.position;
            lastCameraRotation = cam.transform.rotation;
            lastCameraFov      = cam.fieldOfView;
            lastScreenWidth    = Screen.width;
            lastScreenHeight   = Screen.height;
        }

        return changed;
    }
    void UpdateAtmosphereParams() { }
    void UpdateCameraParams(Camera camera)
    {
        var flight = camera.GetComponent<FlyCamera>();
        int observerIndex = -1;
        if (flight != null && flight.HasWormholeState)
        {
            var ellis = RayTracedEllisWormhole.Active;
            for (int i = 0; i < ellis.Count; i++)
                if (ellis[i] == flight.CurrentWormhole)
                    observerIndex = RayTracedKerrBlackHole.Active.Count + i;
        }
        if (classifyCompute != null)
        {
            classifyCompute.SetInt("observerWormholeIndex", observerIndex);
            classifyCompute.SetFloat("observerWormholeQ", observerIndex >= 0 ? (float)flight.SignedCoordinate : 0f);
            classifyCompute.SetVector("observerWormholeRadial", observerIndex >= 0 ? flight.WormholeRadial : Vector3.forward);
        }
        if (initCompute != null) initCompute.SetInt("metricCameraActive", observerIndex >= 0 ? 1 : 0);
        if (observerIndex >= 0) numRenderedFrames = 0; // signed coordinate can change without a representable world position

        float planeHeight = camera.nearClipPlane * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 2f;
        float planeWidth  = planeHeight * camera.aspect;

        if (initCompute != null)
        {
            initCompute.SetVector("ViewParams",               new Vector3(planeWidth, planeHeight, camera.nearClipPlane));
            initCompute.SetMatrix("CameraLocalToWorldMatrix", camera.transform.localToWorldMatrix);
            initCompute.SetVector("CameraWorldPos",           camera.transform.position);
            initCompute.SetInt("numRenderedFrames",           numRenderedFrames);
        }

        if (blackHoleSOIStepSize == 0) blackHoleSOIStepSize = 1.0f;
    }

    void UpdateRayTracingParams()
    {
        if (classifyCompute != null)
        {
            if (useTlas)
            {
                classifyCompute.EnableKeyword("USE_TLAS");
                neeCompute.EnableKeyword("USE_TLAS");
            }
            else
            {
                classifyCompute.DisableKeyword("USE_TLAS");
                neeCompute.DisableKeyword("USE_TLAS");
            }
            if (forceSoftwareRaytracing)
            {
                classifyCompute.EnableKeyword("FORCE_SOFTWARE_RT");
                reflectionCompute.EnableKeyword("FORCE_SOFTWARE_RT");
                neeCompute.EnableKeyword("FORCE_SOFTWARE_RT");
            }
            else
            {
                classifyCompute.DisableKeyword("FORCE_SOFTWARE_RT");
                reflectionCompute.DisableKeyword("FORCE_SOFTWARE_RT");
                neeCompute.DisableKeyword("FORCE_SOFTWARE_RT");
            }
        }
    }
    // Five float4s: explicit 80-byte GPU layout, independent of legacy BlackHole.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ExoticMetric
    {
        public Vector4 centerRadius;
        public Vector4 rotation;
        public Vector4 profile;
        public Vector4 settings;
        public Vector4 geometry;
    }
    [Header("Exotic spacetime")]
    public bool useSpacetimeSky;
    private bool previousSpacetimeSky;
    private ComputeBuffer exoticMetricBuffer;
    private ExoticMetric[] previousMetrics = Array.Empty<ExoticMetric>();

    void AllocateExoticMetrics()
    {
        var kerr = RayTracedKerrBlackHole.Active;
        var ellis = RayTracedEllisWormhole.Active;
        int count = kerr.Count + ellis.Count;
        var metrics = new ExoticMetric[count];
        int index = 0;
        foreach (var hole in kerr)
        {
            var p = hole.transform.position;
            var q = hole.transform.rotation;
            metrics[index++] = new ExoticMetric
            {
                centerRadius = new Vector4(p.x, p.y, p.z, hole.GravitationalRadius),
                rotation = new Vector4(q.x, q.y, q.z, q.w),
                profile = new Vector4(Mathf.Clamp(hole.spin, -1f, 1f), 0, 0, 0),
                settings = new Vector4(1, Mathf.Max(8f, hole.sphereOfInfluence), Mathf.Clamp(hole.stepLimit, 16, 10000), 0)
            };
        }
        foreach (var hole in ellis)
        {
            var p = hole.transform.position;
            var q = hole.transform.rotation;
            metrics[index++] = new ExoticMetric
            {
                centerRadius = new Vector4(p.x, p.y, p.z, hole.ThroatRadius),
                rotation = new Vector4(q.x, q.y, q.z, q.w),
                profile = new Vector4(hole.logThroatRate, hole.logShellRate, hole.LapseShellDistance, 0),
                settings = new Vector4(2, hole.EffectiveSOI, Mathf.Clamp(hole.stepLimit, 16, 10000), 0),
                geometry = new Vector4(hole.ShapeExponent, Mathf.Clamp(hole.logThroatStretch, -3f, 3f), Mathf.Clamp(hole.logShellStretch, -3f, 3f), hole.StretchShellDistance)
            };
        }

        bool changed = previousMetrics.Length != metrics.Length;
        for (int i = 0; !changed && i < count; i++)
            changed = !previousMetrics[i].Equals(metrics[i]);
        if (changed || previousSpacetimeSky != useSpacetimeSky) numRenderedFrames = 0;
        previousSpacetimeSky = useSpacetimeSky;
        previousMetrics = metrics;
        if (classifyCompute == null) return;
        ShaderHelper.UploadStructuredBuffer(ref exoticMetricBuffer, count == 0 ? new ExoticMetric[1] : metrics);
        classifyCompute.SetBuffer(0, "exoticMetrics", exoticMetricBuffer);
        classifyCompute.SetInt("numExoticMetrics", count);
        classifyCompute.SetInt("useSpacetimeSky", useSpacetimeSky ? 1 : 0);
    }

    void allocateBlackHoleBuffer()
    {
        if (blackHolesDirty)
        {
            cachedBlackHoleObjects = FindObjectsOfType<RayTracedBlackHole>();

            if (cachedBlackHoles.Length != cachedBlackHoleObjects.Length)
                cachedBlackHoles = new BlackHole[cachedBlackHoleObjects.Length];

            for (int i = 0; i < cachedBlackHoleObjects.Length; i++)
            {
                cachedBlackHoles[i] = new BlackHole
                {
                    position               = cachedBlackHoleObjects[i].transform.position,
                    radius                 = cachedBlackHoleObjects[i].SchwarzschildRadius,
                    blackHoleSOIMultiplier = cachedBlackHoleObjects[i].blackHoleSOIMultiplier,
                };

                if (cachedBlackHoles[i].blackHoleSOIMultiplier <= 0)
                {
                    Debug.LogError("BlackHoleSOIMultiplier is <= 0 for " + cachedBlackHoleObjects[i].name);
                    cachedBlackHoles[i].blackHoleSOIMultiplier = 1.0f;
                }
            }

            blackHolesDirty = false;
        }
        else
        {
            for (int i = 0; i < cachedBlackHoleObjects.Length; i++)
            {
                cachedBlackHoles[i].position = cachedBlackHoleObjects[i].transform.position;
                cachedBlackHoles[i].radius   = cachedBlackHoleObjects[i].SchwarzschildRadius;
            }
        }

        if (cachedBlackHoleObjects.Length > 0 && classifyCompute != null)
            ApplyBlackHoleLUT(classifyCompute, cachedBlackHoleObjects[0]);

        ShaderHelper.UploadStructuredBuffer(ref blackHoleBuffer, cachedBlackHoles);

        if (classifyCompute != null)
        {
            classifyCompute.SetBuffer(0, "blackholes",  blackHoleBuffer);
            classifyCompute.SetInt("num_black_holes",   cachedBlackHoleObjects.Length);
        }
    }
}
