#ifndef EXOTIC_GEODESICS_INCLUDED
#define EXOTIC_GEODESICS_INCLUDED

// Each isolated metric has its own chart. World-space collision positions use
// spherical Boyer-Lindquist coordinates (Kerr) or areal radius (Ellis).
// No multi-metric superposition is implied.
struct ExoticMetric
{
    float4 centerRadius; // xyz center, w = M or b
    float4 rotation;     // local -> world quaternion
    float4 profile;      // Kerr spin or Ellis log throat, log shell, shell distance
    float4 settings;     // metric type, SOI in units of radius, step budget, reserved
};
StructuredBuffer<ExoticMetric> exoticMetrics;
int numExoticMetrics;

float3 RotateMetric(float4 q, float3 v)
{
    float3 t = 2.0 * cross(q.xyz, v);
    return v + q.w * t + cross(q.xyz, t);
}
float3 MetricLocal(ExoticMetric m, float3 v)
{
    return RotateMetric(float4(-m.rotation.xyz, m.rotation.w), v);
}
float MetricSOI(ExoticMetric m)
{
    return m.centerRadius.w * m.settings.y;
}
int InsideExoticMetric(float3 pos, float3 dir)
{
    int selected = -1;
    float best = 1e30;
    [loop] for (int i = 0; i < numExoticMetrics; i++)
    {
        ExoticMetric m = exoticMetrics[i];
        float3 rel = pos - m.centerRadius.xyz;
        float r = length(rel);
        float shell = MetricSOI(m);
        float normalized = r / max(shell, 1e-8);
        // At the shell an outgoing ray belongs to ordinary propagation.
        if (normalized <= 1.000001 && (normalized < 0.999999 || dot(rel, dir) < 0.0)
            && normalized < best)
        {
            best = normalized;
            selected = i;
        }
    }
    return selected;
}
bool RayEntersAnyMetric(float3 pos, float3 dir, float tMax, out float tEntry)
{
    RayEntersSOI(pos, dir, tMax, tEntry);
    [loop] for (int i = 0; i < numExoticMetrics; i++)
    {
        ExoticMetric m = exoticMetrics[i];
        float3 rel = pos - m.centerRadius.xyz;
        float shell = MetricSOI(m);
        if (length(rel) >= shell * 0.999999 && dot(rel, dir) >= 0.0) continue;
        float t = RaySphereEntryDistance(pos, dir, m.centerRadius.xyz, shell);
        if (t >= 0.0 && t < tEntry) tEntry = t;
    }
    return tEntry < tMax;
}

// Kerr geodesic state, evolved in energy-normalized Mino time.
// u=1/r; n is the auxiliary sphere before accumulated frame dragging.
struct KerrState
{
    float u, du, a, L, Q;
    float quadratic, cubic, quartic;
    float3 n, velocity;
    float twist;
};
float KerrRadialForce(KerrState k, float u)
{
    return u * (k.quadratic + u * (3.0*k.cubic - 2.0*k.quartic*u));
}
float3 KerrAngularForce(float3 n, float3 v, float a2)
{
    float3 north = float3(0,1,0);
    return a2*n.y*(north - n.y*n) - dot(v,v)*n;
}
float3 KerrTwist(float3 v, float angle)
{
    float s,c;
    sincos(angle,s,c);
    return float3(c*v.x+s*v.z,v.y,c*v.z-s*v.x);
}
bool InitKerr(ExoticMetric m, ray r, out KerrState k)
{
    k = (KerrState)0;
    float3 local = MetricLocal(m, r.position-m.centerRadius.xyz) / m.centerRadius.w;
    float radius = length(local);
    k.a = -clamp(m.profile.x,-1.0,1.0);
    float a2 = k.a*k.a;
    float horizon = 1.0 + sqrt(max(0.0,1.0-a2));
    if (radius <= horizon + 1e-5) return false;
    k.n = local/radius;
    float3 east = safeNormalize(float3(k.n.z,0,-k.n.x));
    float sinTheta = length(k.n.xz);
    if (sinTheta < 1e-7) east = float3(1,0,0);
    float3 north = cross(k.n,east);
    float sigma = radius*radius+a2*k.n.y*k.n.y;
    float delta = radius*radius-2.0*radius+a2;
    float A = (radius*radius+a2)*sigma+2.0*radius*a2*sinTheta*sinTheta;

    // World directions are chart tangents; convert to the local ZAMO tetrad.
    float3 d = MetricLocal(m,normalize(r.direction));
    float3 physical = float3(dot(d,k.n)*sqrt(sigma/delta),
        dot(d,east)*sqrt(A/sigma)/radius, dot(d,north)*sqrt(sigma)/radius);
    physical = normalize(physical);
    float azimuth = sqrt(A/sigma)*physical.y;
    float momentum = sinTheta*azimuth;
    float E = sqrt(sigma*delta/A)+2.0*k.a*radius/A*momentum;
    if (E <= 1e-6) return false;
    k.L = momentum/E;
    float polar = sqrt(sigma)*physical.z/E;
    k.velocity = east*(azimuth/E)+north*polar;
    k.Q = polar*polar+k.n.y*k.n.y*((azimuth/E)*(azimuth/E)-a2);
    k.quadratic = a2-k.L*k.L-k.Q;
    k.cubic = (k.L-k.a)*(k.L-k.a)+k.Q;
    k.quartic = a2*k.Q;
    k.u = 1.0/radius;
    // The existing sky solver evolves u in compactified Mino time.
    // Its radial potential is (du/ds)^2 = 1 + quadratic*u^2 + 2*cubic*u^3 - quartic*u^4.
    k.du = -sqrt(sigma*delta)*physical.x/(radius*radius*E);
    return true;
}
float KerrTwistRate(KerrState k, float u)
{
    return k.a*u*(2.0-k.a*k.L*u)/max(1e-7,1.0-2.0*u+k.a*k.a*u*u);
}
float3 KerrPosition(ExoticMetric m, KerrState k)
{
    return m.centerRadius.xyz + m.centerRadius.w * RotateMetric(m.rotation,KerrTwist(k.n,k.twist)/k.u);
}
float3 KerrDirection(ExoticMetric m, KerrState k)
{
    float3 tangent = k.velocity + KerrTwistRate(k,k.u)*cross(float3(0,1,0),k.n);
    float3 d = -k.du*k.n + k.u*tangent;
    return RotateMetric(m.rotation,safeNormalize(KerrTwist(d,k.twist)));
}
// Return false on capture. Clip the final chord to the horizon so foreground
// geometry gets a chance to win the collision test before the ray is absorbed.
bool StepKerr(inout KerrState k)
{
    float horizonU = 1.0/(1.0+sqrt(max(0.0,1.0-k.a*k.a)));
    float stiffness = abs(k.quadratic)+6.0*k.u*(abs(k.cubic)+abs(k.quartic*k.u));
    float h = min(0.04/max(1.0,length(k.velocity)),0.07/sqrt(max(1.0,stiffness)));
    // Bound radial displacement and angular twist, including near-extremal spin.
    h = min(h,0.04*k.u/max(abs(k.du),1e-6));
    h = min(h,0.04/max(1.0,abs(KerrTwistRate(k,k.u))));
    float halfDu = k.du+0.5*h*KerrRadialForce(k,k.u);
    float nextU = k.u+h*halfDu;
    bool captured = nextU >= horizonU-1e-6;
    if (captured)
    {
        float target = max(k.u,horizonU-1e-6);
        h *= saturate((target-k.u)/max(nextU-k.u,1e-10));
        nextU = target;
    }
    nextU = max(nextU,1e-7);
    float midU = 0.5*(k.u+nextU);
    k.twist += h*KerrTwistRate(k,midU);
    float3 midV = k.velocity+0.5*h*KerrAngularForce(k.n,k.velocity,k.a*k.a);
    float3 midN = safeNormalize(k.n+0.5*h*k.velocity);
    k.n = safeNormalize(k.n+h*midV);
    k.velocity += h*KerrAngularForce(midN,midV,k.a*k.a);
    k.velocity -= dot(k.n,k.velocity)*k.n;
    k.u = nextU;
    k.du = halfDu+0.5*h*KerrRadialForce(k,k.u);
    return !captured;
}

// Ellis metric ds²=-N(l)²dt²+dl²+(l²+b²)dOmega².
// x=atan(l/b) preserves the signed proper-distance chart across the throat.
struct EllisState
{
    float x, v, impact, phi;
    float3 n, tangent;
};
float2 EllisProfile(ExoticMetric m, float l)
{
    float depth = abs(l)/m.profile.z;
    if (depth >= 2.0) return float2(1,0);
    float start = depth < 1.0 ? m.profile.x : m.profile.y;
    float end = depth < 1.0 ? m.profile.y : 0.0;
    float t = depth < 1.0 ? depth : depth-1.0;
    float logN = lerp(start,end,t*t*(3.0-2.0*t));
    float slope = 2.302585093*(end-start)*6.0*t*(1.0-t)*sign(l)/m.profile.z;
    return float2(pow(10.0,logN),slope);
}
float EllisForce(EllisState e,float x,float2 profile)
{
    float bn=e.impact*profile.x;
    return bn*bn*(sin(x)*cos(x)-profile.y);
}
void InitEllis(ExoticMetric m,ray r,out EllisState e)
{
    e=(EllisState)0;
    float3 local=MetricLocal(m,r.position-m.centerRadius.xyz)/m.centerRadius.w;
    float radius=length(local);
    e.n=safeNormalize(local);
    float l=sqrt(max(radius*radius-1.0,0.0));
    float3 d=MetricLocal(m,normalize(r.direction));
    float radial=dot(d,e.n);
    float3 tangential=d-radial*e.n;
    float transverse=length(tangential);
    e.tangent=transverse>1e-7?tangential/transverse:float3(0,0,0);
    // Convert areal-coordinate tangent into proper radial velocity.
    float2 physical=normalize(float2(radial*max(radius,1.0)/max(l,1e-4),transverse));
    e.x=atan(l);
    e.v=physical.x;
    e.impact=sqrt(1.0+l*l)*physical.y/EllisProfile(m,l).x;
}
float3 EllisRadial(EllisState e)
{
    return e.n*cos(e.phi)+e.tangent*sin(e.phi);
}
float3 EllisPosition(ExoticMetric m,EllisState e)
{
    return m.centerRadius.xyz+m.centerRadius.w*RotateMetric(m.rotation,EllisRadial(e)/cos(e.x));
}
float3 EllisDirection(ExoticMetric m,EllisState e)
{
    float3 n=EllisRadial(e);
    float3 tangent=-e.n*sin(e.phi)+e.tangent*cos(e.phi);
    float l=tan(e.x);
    float angular=e.impact*EllisProfile(m,l).x;
    return RotateMetric(m.rotation,safeNormalize(n*l*e.v+tangent*angular));
}
void StepEllis(ExoticMetric m,inout EllisState e)
{
    float l=tan(e.x);
    float2 profile=EllisProfile(m,l);
    float h=0.035/max(1.0,e.impact*profile.x);
    if(abs(l)<2.0*m.profile.z+0.5 && any(m.profile.xy!=0.0))
        h=min(h,0.06/((1.0+l*l)*(1.0/m.profile.z+abs(profile.y))*max(1.0,e.impact*profile.x)));
    // Keep finite world-space collision chords in the compactified outer chart.
    h=min(h,0.04*(1.570796327-abs(e.x))/max(abs(e.v),1e-5));
    float halfV=e.v+0.5*h*EllisForce(e,e.x,profile);
    e.x=clamp(e.x+h*halfV,-1.570795,1.570795);
    float2 nextProfile=EllisProfile(m,tan(e.x));
    e.v=halfV+0.5*h*EllisForce(e,e.x,nextProfile);
    e.phi+=0.5*h*e.impact*(profile.x+nextProfile.x);
}
#endif
