using UnityEngine;

public sealed class SpacetimeComparison : MonoBehaviour
{
    [SerializeField] private Shader kerrShader;
    [SerializeField] private Shader wormholeShader;
    [SerializeField, Range(3f, 18f)] private float observerRadius = 14f;
    [SerializeField, Range(-5f, 5f)] private float throatDistance = 2.4f;

    [Tooltip("Speed of light in throat radii per ship second, for the flight clock experiment.")]
    [SerializeField, Min(0.01f)] private float lightSpeed = 100f;
    private WormholeClocks clocks;
    private bool timing;
    private const int MinSteps = 16;
    private const int MaxSteps = 4096;
    [SerializeField, Range(MinSteps, MaxSteps)] private int kerrStepLimit = 448;
    [SerializeField, Range(MinSteps, MaxSteps)] private int wormholeStepLimit = 768;


    private double Lapse(float distance) =>
        WormholeClocks.Lapse(distance, shellDistance, logThroatRate, logShellRate);

    private readonly SkyView kerr = new SkyView();
    private readonly SkyView wormhole = new SkyView();
    private FlyCamera flyCamera;
    [SerializeField] private Transform kerrObject;
    [SerializeField] private Transform wormholeObject;
    private RayTracedKerrBlackHole kerrPrimitive;
    private RayTracedEllisWormhole wormholePrimitive;
    private float spin { get => kerrPrimitive.spin; set => kerrPrimitive.spin = Mathf.Clamp(value, -1f, 1f); }
    private float logThroatRate { get => wormholePrimitive.logThroatRate; set => wormholePrimitive.logThroatRate = value; }
    private float logShellRate { get => wormholePrimitive.logShellRate; set => wormholePrimitive.logShellRate = value; }
    private float shellDistance { get => wormholePrimitive.shellDistance; set => wormholePrimitive.shellDistance = value; }
    private Vector3 kerrCenter => kerrObject.position;
    private float KerrSize => kerrPrimitive.GravitationalRadius;
    private float WormholeSize => wormholePrimitive.ThroatRadius;
    private Vector3 lastWormholeCenter;
    private float lastWormholeSize;

    private Transform MakeObject(string objectName, Vector3 position)
    {
        var obj = new GameObject(objectName);
        obj.transform.position = position;
        return obj.transform;
    }

    private void ResetWormholeObserver()
    {
        Vector3 offset = transform.position - wormholeObject.position;
        float radius = offset.magnitude / WormholeSize;
        wormholeRadial = radius > 0.0001f ? offset.normalized : -transform.forward;
        throatDistance = Mathf.Sqrt(Mathf.Max(0f, radius * radius - 1f));
        wormholeFrame = Quaternion.identity;
        lastWormholeCenter = wormholeObject.position;
        lastWormholeSize = WormholeSize;
    }

    private Vector3 previousPosition;
    private Vector3 wormholeRadial = Vector3.back;
    private Quaternion wormholeFrame = Quaternion.identity;
    private GUIStyle title;
    private GUIStyle readout;

    private void Awake()
    {
        flyCamera = GetComponent<FlyCamera>();
        previousPosition = transform.position;
        if (kerrObject == null) kerrObject = MakeObject("Kerr Black Hole", transform.position + transform.forward * observerRadius);
        if (wormholeObject == null) wormholeObject = MakeObject("Ellis Wormhole", transform.position + transform.forward * Mathf.Sqrt(1f + throatDistance * throatDistance));
        kerrPrimitive = kerrObject.GetComponent<RayTracedKerrBlackHole>();
        if (kerrPrimitive == null)
        {
            kerrPrimitive = kerrObject.gameObject.AddComponent<RayTracedKerrBlackHole>();
            kerrObject.localScale = Vector3.one * 2f;
        }
        wormholePrimitive = wormholeObject.GetComponent<RayTracedEllisWormhole>();
        if (wormholePrimitive == null)
        {
            wormholePrimitive = wormholeObject.gameObject.AddComponent<RayTracedEllisWormhole>();
            wormholeObject.localScale = Vector3.one * 2f;
        }
        ResetWormholeObserver();
    }

    private void LateUpdate()
    {
        if (lastWormholeCenter != wormholeObject.position || lastWormholeSize != WormholeSize)
        {
            ResetWormholeObserver();
            previousPosition = transform.position;
        }
        Vector3 travel = (transform.position - previousPosition) / WormholeSize;
        previousPosition = transform.position;
        // Integrate proper displacement in the Ellis spatial metric. Substeps keep
        // lateral motion smooth during a sprint across a throat of unit radius.
        float dt = Time.deltaTime; // Simulation seconds are ship proper seconds.
        if (travel == Vector3.zero)
        {
            if (timing) AdvanceClocks(dt, 1f, throatDistance);
            return;
        }
        int steps = Mathf.Max(1, Mathf.CeilToInt(travel.magnitude / Mathf.Min(0.1f, shellDistance/16f)));
        float properSpeed = dt > 0f ? travel.magnitude/(lightSpeed*dt) : 0f;
        float gamma = Mathf.Sqrt(1f + properSpeed*properSpeed);
        Vector3 step = travel / steps;
        for (int i = 0; i < steps; i++)
        {
            Vector3 local = wormholeFrame * step;
            float radial = Vector3.Dot(local, wormholeRadial);
            float midDistance = throatDistance + 0.5f * radial;
            if (timing) AdvanceClocks(dt/steps, gamma, midDistance);
            float areaRadius = Mathf.Sqrt(1f + midDistance * midDistance);
            Vector3 axis = Vector3.Cross(wormholeRadial, local);
            float angle = axis.magnitude / areaRadius * Mathf.Rad2Deg;
            if (angle > 0f)
            {
                // Parallel transport the camera basis as the angular position changes.
                wormholeFrame = Quaternion.AngleAxis(angle * (1f - midDistance / areaRadius), axis) * wormholeFrame;
                wormholeRadial = Quaternion.AngleAxis(angle, axis) * wormholeRadial;
            }
            throatDistance += radial;
        }
    }

    private void AdvanceClocks(double properSeconds, float gamma, float distance)
    {
        clocks.Advance(properSeconds, gamma, Lapse(distance));
    }

    private void OnEnable()
    {
        kerr.Open(kerrShader);
        wormhole.Open(wormholeShader);
    }

    private void OnDisable()
    {
        kerr.Close();
        wormhole.Close();
    }

    private void OnGUI()
    {
        if (title == null)
        {
            title = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold };
            readout = new GUIStyle(GUI.skin.label) { fontSize = 13 };
        }

        // Keep views beside one another on desktop and above one another on narrow windows.
        const float gap = 12f;
        bool stacked = Screen.width < 720 && Screen.height > Screen.width;
        float width = stacked ? Screen.width - 2*gap : (Screen.width - 3*gap)/2;
        float height = stacked ? (Screen.height - 3*gap)/2 : Screen.height - 2*gap;
        DrawPanel(new Rect(gap, gap, width, height), true);
        DrawPanel(new Rect(stacked ? gap : width + 2*gap, stacked ? height + 2*gap : gap,
                           width, height), false);
    }

    private void DrawPanel(Rect panel, bool isKerr)
    {
        GUI.BeginGroup(panel);
        float w = panel.width;
        GUI.Label(new Rect(0, 0, w, 28), isKerr ? "Kerr black hole" : "Ellis wormhole", title);
        float viewHeight = Mathf.Max(1f, panel.height - (isKerr ? 189f : 306f));
        Rect image = new Rect(0, 32, w, viewHeight);
        if (Event.current.type == EventType.MouseDown && Event.current.button == 0 &&
            image.Contains(Event.current.mousePosition) && flyCamera != null)
        {
            flyCamera.Focus();
            Event.current.Use();
        }

        float y = image.yMax + 4;
        if (isKerr)
        {
            // Logarithmic in the gap to extremality: equal travel gives finer
            // changes near either endpoint. Normalization includes exactly ±1.
            const double scale = 0.9999;
            float position = (float)(Mathf.Sign(spin) * -System.Math.Log10(1.0 - scale*Mathf.Abs(spin)) / 4.0);
            float selected = Slider(w, y, $"Spin  {spin:F6}", position, -1f, 1f);
            if (selected != position)
                spin = (float)(Mathf.Sign(selected) * (1.0 - System.Math.Pow(10.0, -4.0*Mathf.Abs(selected))) / scale);
            kerrStepLimit = StepSlider(w, y + 90, kerrStepLimit);
            SetRadius(kerrObject, KerrSize, SizeSlider(w, y + 114, KerrSize));
            Vector3 offset = Quaternion.Inverse(kerrObject.rotation) * (transform.position - kerrCenter);
            float r = offset.magnitude / KerrSize;
            Vector3 radial = r > 0f ? offset.normalized : Quaternion.Inverse(kerrObject.rotation) * -transform.forward;
            float adjusted = Slider(w, y + 24, $"Radius  {r:F1} M", r, 0f, Mathf.Max(18f, r));
            if (adjusted != r)
            {
                r = adjusted;
                kerrObject.position = transform.position - kerrObject.rotation * radial * (r * KerrSize);
            }
            if (GUI.Button(new Rect(w - 150, y + 53, 70, 24), "Flip spin")) spin = -spin;
            if (GUI.Button(new Rect(w - 74, y + 53, 74, 24), "Zero spin")) spin = 0f;

            float a2 = spin*spin;
            float horizon = 1f + Mathf.Sqrt(Mathf.Max(0f, 1f-a2));
            string clock = "At or inside horizon";
            if (r > horizon)
            {
                float sigma = r*r + a2*radial.y*radial.y;
                float delta = r*r - 2*r + a2;
                float A = (r*r + a2)*sigma + 2f*r*a2*(1f - radial.y*radial.y);
                clock = $"{Mathf.Sqrt(sigma*delta/A):F4} local s / distant s";
            }
            GUI.Label(new Rect(0, y + 51, w - 152, 44), $"Clock (ZAMO)\n{clock}", readout);
            kerr.Draw(image, spin, r, true, radial, Quaternion.Inverse(kerrObject.rotation) * transform.rotation, kerrStepLimit);
        }
        else
        {
            throatDistance = Slider(w, y, $"Distance  {throatDistance:F2} b", throatDistance, Mathf.Min(-5f, throatDistance), Mathf.Max(5f, throatDistance));
            logThroatRate = Slider(w, y + 24, $"Throat N  {Mathf.Pow(10f, logThroatRate):G3}", logThroatRate, -3f, 1f);
            logShellRate = Slider(w, y + 48, $"Shell N  {Mathf.Pow(10f, logShellRate):G3}", logShellRate, -3f, 1f);
            shellDistance = Slider(w, y + 72, $"Shell at ±{shellDistance:F2} b", shellDistance, 0.25f, 5f);
            float third = (w - 8f)/3f;
            if (GUI.Button(new Rect(0, y + 97, third, 23), "Flat lapse"))
                logThroatRate = logShellRate = 0f;
            if (GUI.Button(new Rect(third + 4, y + 97, third, 23), "Slow shell"))
            {
                logThroatRate = Mathf.Log10(2f);
                logShellRate = -3f;
            }
            if (GUI.Button(new Rect(2*third + 8, y + 97, third, 23), "Go to shell"))
                throatDistance = shellDistance;
            GUI.Label(new Rect(0, y + 122, w, 22), $"Local clock rate N(ℓ) = {Lapse(throatDistance):F4}", readout);
            if (GUI.Button(new Rect(0, y + 147, third, 23), timing ? "Stop clocks" : "Run clocks")) timing = !timing;
            if (GUI.Button(new Rect(third + 4, y + 147, third, 23), "Sync to zero"))
                clocks = default;
            if (GUI.Button(new Rect(2*third + 8, y + 147, third, 23), "+10 s hover"))
                AdvanceClocks(10, 1f, throatDistance);
            GUI.Label(new Rect(0, y + 173, w, 22), $"Ship {clocks.ShipSeconds:N2} s    Outside {clocks.OutsideSeconds:N2} s", readout);
            if (GUI.Button(new Rect(0, y + 195, third, 22), "At throat")) throatDistance = 0f;
            GUI.Label(new Rect(third + 4, y + 195, w - third - 4, 23), "Gray: no escape resolved", readout);
            wormholeStepLimit = StepSlider(w, y + 220, wormholeStepLimit);
            SetRadius(wormholeObject, WormholeSize, SizeSlider(w, y + 244, WormholeSize));
            wormhole.Draw(image, throatDistance, 0f, false, Quaternion.Inverse(wormholeObject.rotation) * wormholeRadial, Quaternion.Inverse(wormholeObject.rotation) * wormholeFrame * transform.rotation,
                          wormholeStepLimit, new Vector3(logThroatRate, logShellRate, shellDistance));
        }
        GUI.EndGroup();
    }

    private static void SetRadius(Transform obj, float current, float selected)
    {
        if (current != selected) obj.localScale = Vector3.one * (2f * selected);
    }

    private float SizeSlider(float width, float y, float size)
    {
        float log = Mathf.Log10(Mathf.Max(0.01f, size));
        float selected = Slider(width, y, $"Size  {size:F3}", log, Mathf.Min(-2f, log), Mathf.Max(2f, log));
        return selected == log ? size : Mathf.Pow(10f, selected);
    }

    private int StepSlider(float width, float y, int steps)
    {
        return Mathf.RoundToInt(Slider(width, y, $"Ray steps  {steps}", steps, MinSteps, MaxSteps));
    }

    private float Slider(float width, float y, string label, float value, float min, float max)
    {
        GUI.Label(new Rect(0, y, 124, 22), label, readout);
        return GUI.HorizontalSlider(new Rect(130, y + 7, Mathf.Max(10f, width - 136), 18),
                                    value, min, max);
    }

    // Reuse each sky while its observer pose and controls are stationary.
    private sealed class SkyView
    {
        private Material material;
        private RenderTexture target;
        private Vector2 lastSettings;
        private float lastAspect;
        private int lastStepLimit;
        private Vector3 lastProfile;
        private Vector3 lastRadial;
        private Quaternion lastRotation;

        public void Open(Shader shader)
        {
            if (shader != null && shader.isSupported)
                material = new Material(shader);
        }

        public void Draw(Rect rect, float first, float second, bool isKerr, Vector3 radial, Quaternion rotation, int stepLimit, Vector3 profile = default)
        {
            if (material == null)
            {
                GUI.Label(rect, "This graphics device could not load the spacetime shader.");
                return;
            }
            if (Event.current.type != EventType.Repaint || rect.width < 1 || rect.height < 1) return;

            float scale = Mathf.Min(1f, 640f / Mathf.Max(rect.width, rect.height));
            int width = Mathf.Max(1, Mathf.RoundToInt(rect.width * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(rect.height * scale));
            bool resized = target == null || target.width != width || target.height != height;
            if (resized)
            {
                ReleaseTarget();
                target = new RenderTexture(width, height, 0) { filterMode = FilterMode.Bilinear };
            }

            float aspect = rect.width / rect.height;
            Vector2 settings = new Vector2(first, second);
            if (resized || !target.IsCreated() || lastSettings != settings || lastAspect != aspect ||
                lastRadial != radial || lastRotation != rotation || lastProfile != profile || lastStepLimit != stepLimit)
            {
                material.SetInteger("_StepLimit", stepLimit);
                lastStepLimit = stepLimit;
                lastRotation = rotation;
                lastRadial = radial;
                material.SetMatrix("_ViewRotation", Matrix4x4.Rotate(rotation));
                material.SetVector("_ObserverRadial", radial);
                material.SetFloat("_Aspect", aspect);
                if (isKerr)
                {
                    material.SetFloat("_Spin", first);
                    material.SetFloat("_ObserverRadius", second);
                }
                else
                {
                    material.SetFloat("_ObserverDistance", first);
                    material.SetVector("_Profile", profile);
                    lastProfile = profile;
                }

                var previous = RenderTexture.active;
                Graphics.Blit(Texture2D.whiteTexture, target, material);
                RenderTexture.active = previous;
                lastSettings = settings;
                lastAspect = aspect;
            }
            GUI.DrawTexture(rect, target, ScaleMode.StretchToFill, false);
        }

        private void ReleaseTarget()
        {
            if (target == null) return;
            target.Release();
            Object.Destroy(target);
            target = null;
        }

        public void Close()
        {
            ReleaseTarget();
            if (material != null) Object.Destroy(material);
        }
    }
}
