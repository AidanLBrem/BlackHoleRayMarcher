using UnityEngine;

public sealed class SpacetimeComparison : MonoBehaviour
{
    [SerializeField] private Shader kerrShader;
    [SerializeField] private Shader wormholeShader;
    [SerializeField, Range(-0.99f, 0.99f)] private float spin = 0.9f;
    [SerializeField, Range(3f, 18f)] private float observerRadius = 14f;
    [SerializeField, Range(-5f, 5f)] private float throatDistance = 2.4f;

    private readonly SkyView kerr = new SkyView();
    private readonly SkyView wormhole = new SkyView();
    private FlyCamera flyCamera;
    private Vector3 kerrCenter;
    private Vector3 previousPosition;
    private Vector3 wormholeRadial = Vector3.back;
    private Quaternion wormholeFrame = Quaternion.identity;
    private GUIStyle title;
    private GUIStyle readout;

    private void Awake()
    {
        flyCamera = GetComponent<FlyCamera>();
        previousPosition = transform.position;
        kerrCenter = transform.position + transform.forward * observerRadius;
        wormholeRadial = -transform.forward;
    }

    private void LateUpdate()
    {
        Vector3 travel = transform.position - previousPosition;
        previousPosition = transform.position;
        // Integrate proper displacement in the Ellis spatial metric. Substeps keep
        // lateral motion smooth during a sprint across a throat of unit radius.
        int steps = Mathf.CeilToInt(travel.magnitude / 0.1f);
        if (steps == 0) return;
        Vector3 step = travel / steps;
        for (int i = 0; i < steps; i++)
        {
            Vector3 local = wormholeFrame * step;
            float radial = Vector3.Dot(local, wormholeRadial);
            float midDistance = throatDistance + 0.5f * radial;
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
        float viewHeight = Mathf.Max(1f, panel.height - 132f);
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
            spin = Slider(w, y, $"Spin  {spin:F2}", spin, -0.99f, 0.99f);
            Vector3 offset = transform.position - kerrCenter;
            float r = offset.magnitude;
            Vector3 radial = r > 0f ? offset / r : -transform.forward;
            float adjusted = Slider(w, y + 24, $"Radius  {r:F1} M", r, 0f, Mathf.Max(18f, r));
            if (adjusted != r)
            {
                r = adjusted;
                kerrCenter = transform.position - radial * r;
            }
            if (GUI.Button(new Rect(w - 150, y + 53, 70, 24), "Flip spin")) spin = -spin;
            if (GUI.Button(new Rect(w - 74, y + 53, 74, 24), "Zero spin")) spin = 0f;

            float a2 = spin*spin;
            bool exterior = r > 1f + Mathf.Sqrt(1f - a2);
            string clock = "At or inside horizon";
            if (exterior)
            {
                float sigma = r*r + a2*radial.y*radial.y;
                float delta = r*r - 2*r + a2;
                float A = (r*r + a2)*(r*r + a2) - a2*delta*(1f - radial.y*radial.y);
                clock = $"{Mathf.Sqrt(sigma*delta/A):F4} local s / distant s";
            }
            GUI.Label(new Rect(0, y + 51, w - 152, 44), $"Clock (ZAMO)\n{clock}", readout);
            kerr.Draw(image, spin, r, true, radial, transform.rotation);
        }
        else
        {
            throatDistance = Slider(w, y, $"Distance  {throatDistance:F2} b", throatDistance, Mathf.Min(-5f, throatDistance), Mathf.Max(5f, throatDistance));
            GUI.Label(new Rect(0, y + 24, w, 24), "Blue sky on the near side · Amber sky on the far side", readout);
            if (GUI.Button(new Rect(w - 94, y + 53, 94, 24), "At throat")) throatDistance = 0f;
            GUI.Label(new Rect(0, y + 51, w - 96, 44), "Clock (stationary)\n1.0000 local s / distant s", readout);
            wormhole.Draw(image, throatDistance, 0f, false, wormholeRadial, wormholeFrame * transform.rotation);
        }
        GUI.EndGroup();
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
        private Vector3 lastRadial;
        private Quaternion lastRotation;

        public void Open(Shader shader)
        {
            if (shader != null && shader.isSupported)
                material = new Material(shader);
        }

        public void Draw(Rect rect, float first, float second, bool isKerr, Vector3 radial, Quaternion rotation)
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
                lastRadial != radial || lastRotation != rotation)
            {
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
                else material.SetFloat("_ObserverDistance", first);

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
