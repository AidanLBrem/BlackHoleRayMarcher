using System;
using UnityEngine;

// Local orthonormal velocity is measured per reference-observer second.
// Unity frame time is the pilot's proper time. This is a prescribed-metric
// flight controller, not a coupled matter/Einstein solver.
[RequireComponent(typeof(Camera))]
public sealed class RelativisticFlight : MonoBehaviour
{
    [Min(0.01f)] public float lightSpeed = 100f;
    public bool freeFall;
    public bool frameDragging = true;
    [Range(0.001f, 0.05f)] public float maxCoordinateStep = 0.015f;

    public double ShipSeconds { get; private set; }
    public double DistantSeconds { get; private set; }
    public double ClockRate { get; private set; } = 1.0;
    public double LocalLapse { get; private set; } = 1.0;
    public double RadialStretch { get; private set; } = 1.0;
    public float LocalSpeed { get; private set; }
    public RayTracedEllisWormhole Wormhole { get; private set; }
    public double SignedCoordinate { get; private set; }
    public bool FarSide => Wormhole != null && farSide;
    public string MetricName { get; private set; } = "Flat space";

    private bool farSide;
    public bool StepBudgetExhausted { get; private set; }
    private Vector3 radial = Vector3.forward;
    private Vector3 lastPosition;
    private bool hasPosition;

    private void OnEnable()
    {
        hasPosition = false;
        Wormhole = null;
        farSide = false;
    }

    private RayTracedEllisWormhole FindWormhole(Vector3 position)
    {
        RayTracedEllisWormhole best = null;
        float nearest = float.PositiveInfinity;
        foreach (var hole in RayTracedEllisWormhole.Active)
        {
            float r = Vector3.Distance(position, hole.transform.position);
            float ratio = r / hole.ThroatRadius;
            if (ratio <= hole.EffectiveSOI && ratio < nearest)
            {
                best = hole;
                nearest = ratio;
            }
        }
        return best;
    }

    private void EnterWormhole(RayTracedEllisWormhole hole)
    {
        Wormhole = hole;
        farSide = false;
        Vector3 offset = transform.position - hole.transform.position;
        radial = offset.sqrMagnitude > 1e-12f ? offset.normalized : -transform.forward;
        SignedCoordinate = hole.NearSideCoordinate(offset.magnitude);
        transform.position = hole.transform.position + radial * (float)hole.RadiusAt(SignedCoordinate);
    }

    // The outward local direction reverses relative to increasing q on the
    // negative sheet. Reflect the radial frame at crossing by rotating the
    // camera and velocity together, keeping its forward motion continuous.
    private void CrossThroat(ref Vector3 velocity)
    {
        Vector3 axis = Vector3.ProjectOnPlane(velocity, radial);
        if (axis.sqrMagnitude < 1e-8f) axis = Vector3.ProjectOnPlane(transform.up, radial);
        if (axis.sqrMagnitude < 1e-8f) axis = Vector3.ProjectOnPlane(transform.right, radial);
        Quaternion turn = Quaternion.AngleAxis(180f, axis.normalized);
        transform.rotation = turn * transform.rotation;
        velocity = turn * velocity;
        farSide = !farSide;
    }

    // Timelike geodesic in the static spherical wormhole's orthonormal frame.
    // u=gamma*v, and derivatives are with respect to proper radial length.
    private void ApplyWormholeGravity(ref Vector3 velocity, double q, int sheet, double dt)
    {
        const double h = 0.0001;
        double scale = Wormhole.ThroatRadius * Wormhole.StretchAt(q);
        double gradN = (Math.Log(Wormhole.LapseAt(q+h))-Math.Log(Wormhole.LapseAt(q-h)))/(2*h*scale);
        double gradR = (Math.Log(Wormhole.RadiusAt(q+h))-Math.Log(Wormhole.RadiusAt(q-h)))/(2*h*scale);
        double gamma = Gamma(velocity);
        Vector3 u = velocity*(float)gamma;
        double ur = sheet*Vector3.Dot(u,radial);
        Vector3 ut = u-radial*(float)(sheet*ur);
        double dur = -gamma*gamma*lightSpeed*(double)lightSpeed*gradN + ut.sqrMagnitude*gradR;
        u += (radial*(float)(sheet*dur)-ut*(float)(ur*gradR))*(float)dt;
        double c = Math.Max(0.01,lightSpeed);
        velocity = u/(float)Math.Sqrt(1.0+u.sqrMagnitude/(c*c));
    }

    private void AdvanceWormhole(ref Vector3 velocity, double dt)
    {
        var hole = Wormhole;
        double q = SignedCoordinate;
        int sheet = farSide ? -1 : 1;
        double stretch = hole.StretchAt(q);
        double lapse = hole.LapseAt(q);
        if (freeFall)
            ApplyWormholeGravity(ref velocity,q,sheet,dt);
        LimitSpeed(ref velocity);
        double gamma = Gamma(velocity);
        double localDt = dt * gamma;
        double vr = Vector3.Dot(velocity, radial);
        Vector3 tangent = velocity - radial * (float)vr;
        // Midpoint integration of dq/dtau = gamma*v_radial/(b*S).
        double dq = sheet * vr * localDt / (hole.ThroatRadius * stretch);
        double mid = q + 0.5*dq;
        dq = sheet * vr * localDt / (hole.ThroatRadius * hole.StretchAt(mid));
        double next = q + dq;
        double radius = hole.RadiusAt(q + 0.5*dq);

        // Transport the local flight frame along the angular displacement.
        if (tangent.sqrMagnitude > 1e-12f)
        {
            Vector3 axis = Vector3.Cross(radial, tangent.normalized).normalized;
            Quaternion transport = Quaternion.AngleAxis((float)(tangent.magnitude * localDt / radius * Mathf.Rad2Deg), axis);
            radial = (transport * radial).normalized;
            velocity = transport * velocity;
            transform.rotation = transport * transform.rotation;
        }
        SignedCoordinate = next;
        if ((next < 0.0 && !farSide) || (next > 0.0 && farSide))
            CrossThroat(ref velocity);

        transform.position = hole.transform.position + radial * (float)hole.RadiusAt(next);
        RecordClock(dt, gamma, hole.LapseAt(q + 0.5*dq), hole.StretchAt(q + 0.5*dq), hole.name);
        // Keep the far sheet associated with this wormhole even beyond its SOI.
        if (!farSide && hole.RadiusAt(next) > hole.EffectiveSOI * hole.ThroatRadius)
            Wormhole = null;
    }

    private void LimitSpeed(ref Vector3 velocity)
    {
        velocity = Vector3.ClampMagnitude(velocity, Mathf.Max(0.01f, lightSpeed) * 0.995f);
    }

    private double Gamma(Vector3 velocity)
    {
        double beta = velocity.magnitude / Math.Max(0.01, lightSpeed);
        return 1.0 / Math.Sqrt(Math.Max(1e-8, 1.0 - beta*beta));
    }

    private void RecordClock(double dt, double gamma, double lapse, double stretch, string source)
    {
        LocalLapse = lapse;
        RadialStretch = stretch;
        ClockRate = lapse / gamma;
        ShipSeconds += dt;
        DistantSeconds += dt / Math.Max(1e-12, ClockRate);
        MetricName = source;
    }

    private void AdvanceExterior(ref Vector3 velocity, double dt)
    {
        // Use the closest normalized SOI, rather than adding incompatible
        // strong-field metrics. Schwarzschild and Kerr use exterior charts.
        Vector3 position = transform.position;
        RayTracedBlackHole schwarzschild = null;
        RayTracedKerrBlackHole kerr = null;
        float best = 1f;
        foreach (var h in RayTracedBlackHole.Active)
        {
            float rs = h.SchwarzschildRadius;
            if (rs <= 0f) continue;
            float ratio = Vector3.Distance(position,h.transform.position) / (rs*Mathf.Max(4f,h.blackHoleSOIMultiplier));
            if (ratio < best) { best = ratio; schwarzschild = h; kerr = null; }
        }
        foreach (var h in RayTracedKerrBlackHole.Active)
        {
            float ratio = Vector3.Distance(position,h.transform.position) / (h.GravitationalRadius*Mathf.Max(8f,h.sphereOfInfluence));
            if (ratio < best) { best = ratio; kerr = h; schwarzschild = null; }
        }
        LimitSpeed(ref velocity);
        double gamma = Gamma(velocity);
        if (schwarzschild == null && kerr == null)
        {
            transform.position += velocity * (float)(dt*gamma);
            RecordClock(dt,gamma,1.0,1.0,"Flat space");
            return;
        }
        if (schwarzschild != null)
        {
            Vector3 rel = position-schwarzschild.transform.position;
            float rs = schwarzschild.SchwarzschildRadius;
            double r = Math.Max(rs*(1.0+1e-5),rel.magnitude);
            Vector3 n = rel.sqrMagnitude>1e-12f?rel.normalized:-transform.forward;
            double lapse = Math.Sqrt(1.0-rs/r);
            if (freeFall)
            {
                // Static-frame acceleration of a slowly moving test particle.
                velocity -= n*(float)(lightSpeed*(double)lightSpeed*rs/(2*r*r*lapse)*dt);
                LimitSpeed(ref velocity);
                gamma = Gamma(velocity);
            }
            float vr = Vector3.Dot(velocity,n);
            Vector3 displacement = (velocity-n*vr+n*(float)(vr*lapse))*(float)(dt*gamma);
            Vector3 next = rel+displacement;
            if (next.magnitude < rs*1.00001f) next = n*(rs*1.00001f);
            transform.position = schwarzschild.transform.position+next;
            RecordClock(dt,gamma,lapse,1.0/lapse,schwarzschild.name);
            return;
        }

        float M = kerr.GravitationalRadius;
        Quaternion rotation = kerr.transform.rotation;
        Vector3 local = Quaternion.Inverse(rotation)*(position-kerr.transform.position);
        Vector3 nK = local.sqrMagnitude>1e-12f?local.normalized:Vector3.forward;
        double a = Mathf.Clamp(kerr.spin,-1f,1f), a2 = a*a;
        double horizon = 1+Math.Sqrt(Math.Max(0,1-a2));
        double rK = Math.Max(horizon+1e-5,local.magnitude/M);
        double sinTheta = Math.Sqrt(Math.Max(0,1-nK.y*nK.y));
        double sigma = rK*rK+a2*nK.y*nK.y;
        double delta = (rK-horizon)*(rK-(2-horizon));
        double A = (rK*rK+a2)*sigma+2*rK*a2*sinTheta*sinTheta;
        double alpha = Math.Sqrt(sigma*delta/A);
        Vector3 east = Vector3.Cross(Vector3.up,nK).normalized;
        if (east.sqrMagnitude<1e-8f) east=Vector3.right;
        Vector3 north=Vector3.Cross(nK,east).normalized;
        Vector3 v = Quaternion.Inverse(rotation)*velocity;
        if (freeFall)
        {
            double h=1e-4*Math.Max(1,rK);
            double lo=Math.Max(horizon+1e-6,rK-h);
            double hi=rK+h;
            double gradient=(Math.Log(KerrLapse(hi,a,nK.y))-Math.Log(KerrLapse(lo,a,nK.y)))/(hi-lo);
            v-=nK*(float)(lightSpeed*(double)lightSpeed*gradient*Math.Sqrt(delta/sigma)/M*dt);
            velocity=rotation*v;
            LimitSpeed(ref velocity);
            gamma=Gamma(velocity);
            v=Quaternion.Inverse(rotation)*velocity;
        }
        Vector3 chartVelocity=nK*(float)(Vector3.Dot(v,nK)*Math.Sqrt(delta/sigma))
            +north*(float)(Vector3.Dot(v,north)*rK/Math.Sqrt(sigma))
            +east*(float)(Vector3.Dot(v,east)*rK/Math.Sqrt(A/sigma));
        // ZAMO shift: dphi/dt=2a r/A in units c/M.
        double drift=frameDragging ? 2*a*rK/A*lightSpeed/M*dt*gamma/alpha : 0;
        Vector3 nextK=local+chartVelocity*(float)(dt*gamma);
        if(nextK.magnitude < (horizon+1e-5)*M) nextK=nK*(float)((horizon+1e-5)*M);
        if(frameDragging)
        {
            Quaternion drag=Quaternion.AngleAxis((float)(drift*Mathf.Rad2Deg),rotation*Vector3.up);
            nextK=Quaternion.Inverse(rotation)*(drag*(rotation*nextK));
            velocity=drag*velocity;
            transform.rotation=drag*transform.rotation;
        }
        transform.position=kerr.transform.position+rotation*nextK;
        RecordClock(dt,gamma,alpha,Math.Sqrt(sigma/delta),kerr.name);
    }

    private static double KerrLapse(double r,double a,double cosTheta)
    {
        double a2=a*a, sigma=r*r+a2*cosTheta*cosTheta;
        double delta=r*r-2*r+a2;
        double A=(r*r+a2)*sigma+2*r*a2*(1-cosTheta*cosTheta);
        return Math.Sqrt(Math.Max(1e-20,sigma*delta/A));
    }

    public void Advance(ref Vector3 velocity, float properDt)
    {
        if (properDt <= 0f) return;
        // A manual teleport resets the chart, but ordinary projected motion
        // never reconstructs q from the float world position near the throat.
        if (hasPosition && (transform.position-lastPosition).sqrMagnitude>1e-6f)
        {
            Wormhole=null;
            farSide=false;
        }
        if (Wormhole != null && !Wormhole.isActiveAndEnabled)
        {
            Wormhole=null;
            farSide=false;
        }
        double remaining=properDt;
        int steps=0;
        while(remaining>1e-9 && steps++<4096)
        {
            if(Wormhole==null)
            {
                var hole=FindWormhole(transform.position);
                if(hole!=null) EnterWormhole(hole);
            }
            LimitSpeed(ref velocity);
            double dt=Math.Min(remaining,0.005);
            if(Wormhole!=null)
            {
                double q=SignedCoordinate;
                double speed=Math.Max(0.01,velocity.magnitude*Gamma(velocity));
                double scale=Math.Min(Wormhole.ThroatRadius*Wormhole.StretchAt(q),Wormhole.RadiusAt(q));
                dt=Math.Min(dt,Math.Max(1e-8,maxCoordinateStep*scale/speed));
                if (freeFall)
                {
                    double h = 0.0001;
                    double gradient = Math.Abs(Math.Log(Wormhole.LapseAt(q+h))-Math.Log(Wormhole.LapseAt(q-h)))/(2*h);
                    double accel = lightSpeed*(double)lightSpeed*gradient/(Wormhole.ThroatRadius*Wormhole.StretchAt(q));
                    if (accel > 0.0) dt = Math.Min(dt,Math.Max(1e-8,0.02*lightSpeed/accel));
                }
                AdvanceWormhole(ref velocity,dt);
            }
            else AdvanceExterior(ref velocity,dt);
            remaining-=dt;
        }
        StepBudgetExhausted = remaining > 1e-9;
        LocalSpeed=velocity.magnitude;
        lastPosition=transform.position;
        hasPosition=true;
    }
}
