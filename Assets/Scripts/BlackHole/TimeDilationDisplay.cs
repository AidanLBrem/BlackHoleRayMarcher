using TMPro;
using UnityEngine;

[RequireComponent(typeof(TextMeshProUGUI))]
public class TimeDilationDisplay : MonoBehaviour
{
    private TextMeshProUGUI label;

    private void Awake() => label = GetComponent<TextMeshProUGUI>();

    // Proper time per second at infinity for a stationary observer in a
    // Schwarzschild field. A stationary observer only exists outside the horizon.
    public static bool TryGetClockRate(Vector3 position, out float rate)
    {
        float strongestRatio = 0f;
        var holes = RayTracedBlackHole.Active;
        for (int i = 0; i < holes.Count; i++)
        {
            var hole = holes[i];
            float radius = hole.SchwarzschildRadius;
            if (radius <= 0f) continue;

            float distance = Vector3.Distance(position, hole.transform.position);
            if (distance <= radius)
            {
                rate = 0f;
                return false;
            }

            strongestRatio = Mathf.Max(strongestRatio, radius / distance);
        }

        rate = Mathf.Sqrt(1f - strongestRatio);
        return true;
    }

    private void LateUpdate()
    {
        Camera observer = Camera.main;
        if (observer == null)
        {
            label.text = "Time dilation: No observer";
            return;
        }

        if (!TryGetClockRate(observer.transform.position, out float rate))
        {
            label.text = "Time dilation: At or inside horizon\nNo stationary clock";
            return;
        }

        string format = RayTracedBlackHole.Active.Count > 1
            ? "Time dilation (strongest hole)\n{0:0.0000} local s / distant s"
            : "Time dilation\n{0:0.0000} local s / distant s";
        label.SetText(format, rate);
    }
}
