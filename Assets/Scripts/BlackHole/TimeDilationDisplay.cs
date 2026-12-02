using TMPro;
using UnityEngine;

[RequireComponent(typeof(TextMeshProUGUI))]
public class TimeDilationDisplay : MonoBehaviour
{
    private TextMeshProUGUI label;

    private void Awake() => label = GetComponent<TextMeshProUGUI>();

    // Reference observer rates, not the proper time of a moving camera.
    public static bool TryGetClockRate(Vector3 position, out float rate)
        => TryGetClockRate(position, out rate, out _, out _);

    private static void SelectRate(float candidate, string name, ref float rate, ref string source)
    {
        // Select the largest multiplicative departure from flat time, including
        // sped-up Ellis clocks. Do not multiply unrelated metric lapses.
        if (source == null || Mathf.Abs(Mathf.Log(Mathf.Max(candidate, 1e-20f))) >
                              Mathf.Abs(Mathf.Log(Mathf.Max(rate, 1e-20f))))
        {
            rate = candidate;
            source = name;
        }
    }

    public static bool TryGetClockRate(Vector3 position, out float rate, out string source, out string reason)
    {
        rate = 1f;
        source = null;
        reason = null;
        foreach (var hole in RayTracedBlackHole.Active)
        {
            float rs = hole.SchwarzschildRadius;
            if (rs <= 0f) continue;
            float r = Vector3.Distance(position, hole.transform.position);
            if (r <= rs)
            {
                rate = 0f;
                source = hole.name;
                reason = "At or inside horizon";
                return false;
            }
            SelectRate(Mathf.Sqrt(1f - rs/r), hole.name + " (stationary)", ref rate, ref source);
        }

        foreach (var hole in RayTracedKerrBlackHole.Active)
        {
            Vector3 local = Quaternion.Inverse(hole.transform.rotation) *
                            (position - hole.transform.position) / hole.GravitationalRadius;
            float r = local.magnitude;
            float a = Mathf.Clamp(hole.spin, -1f, 1f);
            float a2 = a*a;
            float horizon = 1f + Mathf.Sqrt(Mathf.Max(0f, 1f-a2));
            if (r <= horizon)
            {
                rate = 0f;
                source = hole.name;
                reason = "At or inside horizon";
                return false;
            }
            float cosTheta = local.y/r;
            float sigma = r*r + a2*cosTheta*cosTheta;
            float delta = (r-horizon)*(r-(2f-horizon));
            float A = (r*r+a2)*sigma + 2f*r*a2*(1f-cosTheta*cosTheta);
            SelectRate(Mathf.Sqrt(Mathf.Max(0f, sigma*delta/A)),
                       hole.name + " (ZAMO)", ref rate, ref source);
        }

        foreach (var hole in RayTracedEllisWormhole.Active)
        {
            double r = Vector3.Distance(position, hole.transform.position)/hole.ThroatRadius;
            if (r < 1.0 - 1e-5)
            {
                rate = 0f;
                source = hole.name;
                reason = "Outside valid near-side chart";
                return false;
            }
            double l = hole.NearSideCoordinate(r * hole.ThroatRadius);
            float lapse = (float)WormholeClocks.Lapse(l, hole.LapseShellDistance,
                hole.logThroatRate, hole.logShellRate);
            SelectRate(lapse, hole.name + " (stationary)", ref rate, ref source);
        }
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

        var flight = observer.GetComponent<FlyCamera>();
        if (flight != null && flight.metricAwareFlight)
        {
            string region = flight.HasWormholeState
                ? flight.CurrentWormhole.name + (flight.FarSide ? " (far side)" : " (near side)")
                : flight.FlightRegion;
            if (!flight.ClockValid)
            {
                label.text = $"{region}\nExterior clock unavailable at horizon";
                return;
            }
            double rateMoving = flight.CurrentLapse / flight.Gamma;
            label.text = $"{region} | Radial stretch: {flight.CurrentStretch:G5}x\n" +
                $"Clock: {rateMoving:G5} ship s / distant s | Gamma: {flight.Gamma:F3}\n" +
                $"Ship: {flight.ShipSeconds:F2} s | Distant: {flight.DistantSeconds:F2} s";
            return;
        }

        if (!TryGetClockRate(observer.transform.position, out float rate, out string source, out string reason))
        {
            label.text = $"Time dilation: {source}\n{reason}";
            return;
        }

        int count = RayTracedBlackHole.Active.Count + RayTracedKerrBlackHole.Active.Count +
                    RayTracedEllisWormhole.Active.Count;
        string heading = count > 1 ? "Time dilation (strongest deviation)" : "Time dilation";
        if (source != null) heading += ": " + source;
        label.text = $"{heading}\n{rate:G5} local s / distant s  |  {1.0/rate:G5} distant s / local s";
    }
}
