using UnityEngine;

[RequireComponent( typeof(Camera) )]
public class FlyCamera : MonoBehaviour {
	public float acceleration = 50; // how fast you accelerate
	public float accSprintMultiplier = 4; // how much faster you go when "sprinting"
	public float lookSensitivity = 1; // mouse look sensitivity
	public float dampingCoefficient = 5; // how quickly you break to a halt after you stop your input
	public bool focusOnEnable = true; // whether or not to focus and lock cursor immediately on enable

	public bool focusOnClick = true; // allow scenes with interactive HUDs to handle focus themselves

	public void Focus() => Focused = true;

	Vector3 velocity; // local physical velocity when metric flight is enabled
    [Header("Relativistic flight")]
    public bool metricAwareFlight;
    [Min(0.01f)] public float lightSpeed = 100f;
    public RayTracedEllisWormhole CurrentWormhole { get; private set; }
    public double SignedCoordinate { get; private set; }
    public bool FarSide => CurrentWormhole != null && SignedCoordinate < 0.0;
    public double ShipSeconds { get; private set; }
    public double DistantSeconds { get; private set; }
    public double CurrentLapse { get; private set; } = 1.0;
    public double CurrentStretch { get; private set; } = 1.0;
    public double Gamma { get; private set; } = 1.0;
    [Tooltip("Include the coordinate rotation of locally nonrotating observers near Kerr.")]
    public bool kerrFrameDragging = true;
    public bool ClockValid { get; private set; } = true;
    public string FlightRegion { get; private set; } = "Exterior";
    public Vector3 WormholeRadial { get; private set; }
    private Vector3 lastPosition;
    private Vector3 lastCenter;
    private float lastRadius, lastShape;
    private bool hasLastPosition;

    public bool HasWormholeState => metricAwareFlight && CurrentWormhole != null;

    // Camera axes are represented in a local orthonormal frame using the
    // outward areal radial direction on either sheet. Parallel transport
    // through the throat flips the radial basis, not the player's heading.
    private Vector3 ChartRadial => FarSide ? -WormholeRadial : WormholeRadial;


    private void SelectWormhole()
    {
        if (CurrentWormhole != null && !CurrentWormhole.isActiveAndEnabled)
            CurrentWormhole = null;
        if (CurrentWormhole != null && FarSide) return; // remain in the other universe
        RayTracedEllisWormhole best = null;
        float bestDistance = float.PositiveInfinity;
        foreach (var hole in RayTracedEllisWormhole.Active)
        {
            if (!hole || !hole.isActiveAndEnabled) continue;
            float distance = Vector3.Distance(transform.position,hole.transform.position);
            float normalized = distance/(hole.ThroatRadius*hole.EffectiveSOI);
            if (normalized <= 1f && normalized < bestDistance)
            {
                best = hole;
                bestDistance = normalized;
            }
        }
        if (best != CurrentWormhole)
        {
            CurrentWormhole = best;
            if (best != null) InitializeChart();
        }
    }

    private void InitializeChart()
    {
        var hole = CurrentWormhole;
        Vector3 offset = transform.position-hole.transform.position;
        WormholeRadial = offset.sqrMagnitude > 1e-12f ? offset.normalized : -transform.forward;
        SignedCoordinate = hole.NearSideCoordinate(offset.magnitude);
        lastCenter = hole.transform.position;
        lastRadius = hole.ThroatRadius;
        lastShape = hole.ShapeExponent;
    }

    private void ProjectChart()
    {
        var hole = CurrentWormhole;
        transform.position = hole.transform.position + WormholeRadial*(float)hole.ArealRadius(SignedCoordinate);
    }

    // Coordinate motion per local reference-observer second in the isolated
    // exterior metrics. Use the same spherical Boyer-Lindquist chart as HLSL.
    private Vector3 ExteriorVelocity(Vector3 position, out double lapse, out double stretch,
        out string region, out bool valid)
    {
        lapse = 1.0;
        stretch = 1.0;
        region = "Exterior";
        valid = true;
        float best = float.PositiveInfinity;
        Vector3 result = velocity;
        foreach (var hole in RayTracedBlackHole.Active)
        {
            if (!hole || !hole.isActiveAndEnabled) continue;
            float rs = hole.SchwarzschildRadius;
            if (rs <= 0f) continue;
            Vector3 rel = position-hole.transform.position;
            float r = rel.magnitude;
            float shell = Mathf.Max(4f,hole.blackHoleSOIMultiplier)*rs;
            if (r > shell || r/shell >= best) continue;
            best = r/shell;
            region = hole.name;
            if (r <= rs) { valid = false; lapse = 0; stretch = 0; result = Vector3.zero; continue; }
            valid = true;
            double alpha = System.Math.Sqrt(1.0-rs/(double)r);
            Vector3 n = rel/r;
            float vr = Vector3.Dot(velocity,n);
            lapse = alpha;
            stretch = 1.0/alpha;
            result = velocity+n*vr*((float)alpha-1f);
        }
        foreach (var hole in RayTracedKerrBlackHole.Active)
        {
            if (!hole || !hole.isActiveAndEnabled) continue;
            float M = hole.GravitationalRadius;
            Vector3 rel = position-hole.transform.position;
            double r = rel.magnitude/M;
            double shell = Mathf.Max(8f,hole.sphereOfInfluence);
            if (r > shell || r/shell >= best) continue;
            best = (float)(r/shell);
            region = hole.name+" (ZAMO)";
            double a = Mathf.Clamp(hole.spin,-1f,1f);
            double horizon = 1.0+System.Math.Sqrt(System.Math.Max(0,1-a*a));
            if (r <= horizon) { valid = false; lapse = 0; stretch = 0; result = Vector3.zero; continue; }
            valid = true;
            Vector3 n = rel.normalized;
            Vector3 pole = hole.transform.up;
            double cos = Vector3.Dot(n,pole);
            double sigma = r*r+a*a*cos*cos;
            double delta = (r-horizon)*(r-2+horizon);
            double A = (r*r+a*a)*sigma+2*r*a*a*(1-cos*cos);
            lapse = System.Math.Sqrt(sigma*delta/A);
            stretch = System.Math.Sqrt(sigma/delta);
            Vector3 east = Vector3.Cross(pole,n);
            float sin = east.magnitude;
            if (sin < 1e-6f) east = hole.transform.right;
            else east /= sin;
            Vector3 north = Vector3.Cross(n,east).normalized;
            result = n*(float)(Vector3.Dot(velocity,n)/stretch)
                + north*(float)(Vector3.Dot(velocity,north)*r/System.Math.Sqrt(sigma))
                + east*(float)(Vector3.Dot(velocity,east)*r*System.Math.Sqrt(sigma/A));
            if (kerrFrameDragging)
                result += east*(float)(2*a*r/A*r*sin*lightSpeed/System.Math.Max(lapse,1e-8));
        }
        return result;
    }

    private void AdvanceMetric(float dt)
    {
        if (dt <= 0f) return;
        if (hasLastPosition && (transform.position-lastPosition).sqrMagnitude > 1e-8f)
        {
            // An explicit teleport/edit starts on the near sheet.
            CurrentWormhole = null;
        }
        float c = Mathf.Max(0.01f,lightSpeed);
        velocity = Vector3.ClampMagnitude(velocity,0.99f*c);
        double beta = velocity.magnitude/c;
        Gamma = 1.0/System.Math.Sqrt(1.0-beta*beta);
        // Game wall time is the local reference observer's time, so controls
        // remain usable even in extremely slow or fast coordinate time.
        double remaining = dt;
        int guard = 0;
        while (remaining > 1e-8 && guard++ < 4096)
        {
            SelectWormhole();
            if (CurrentWormhole == null)
            {
                // A small bounded step prevents jumping through the SOI.
                double h = System.Math.Min(remaining,0.01);
                Vector3 chartVelocity = ExteriorVelocity(transform.position,out double lapse,out double radialStretch,out string region,out bool valid);
                // Limit large coordinate drift near a horizon.
                h = System.Math.Min(h,0.05/System.Math.Max(1e-8,chartVelocity.magnitude));
                Vector3 displacement = chartVelocity*(float)h;
                float distance = displacement.magnitude;
                if (distance > 1e-8f)
                {
                    Vector3 d = displacement/distance;
                    foreach (var hole in RayTracedEllisWormhole.Active)
                    {
                        if (!hole || !hole.isActiveAndEnabled) continue;
                        Vector3 rel = transform.position-hole.transform.position;
                        float radius = hole.ThroatRadius*hole.EffectiveSOI;
                        float b = Vector3.Dot(rel,d);
                        float disc = b*b-rel.sqrMagnitude+radius*radius;
                        if (disc < 0f) continue;
                        float entry = -b-Mathf.Sqrt(disc);
                        if (entry >= 0f && entry < distance)
                            distance = entry;
                    }
                    if (distance < displacement.magnitude)
                        h = System.Math.Min(h,(distance+1e-5)/chartVelocity.magnitude);
                }
                // Do not cross a horizon in an exterior-only chart.
                Vector3 midpoint = transform.position+chartVelocity*(float)(h*0.5);
                Vector3 midVelocity = ExteriorVelocity(midpoint,out lapse,out radialStretch,out region,out valid);
                Vector3 destination = transform.position+midVelocity*(float)h;
                ExteriorVelocity(destination,out _,out _,out _,out bool endpointValid);
                if (valid && endpointValid) transform.position = destination;
                ClockValid = valid && endpointValid;
                FlightRegion = region;
                CurrentStretch = radialStretch;
                CurrentLapse = lapse;
                if (ClockValid)
                {
                    ShipSeconds += h/Gamma;
                    DistantSeconds += h/System.Math.Max(1e-8,CurrentLapse);
                }
                remaining -= h;
                continue;
            }

            var w = CurrentWormhole;
            // Preserve signed coordinate if shape/scale changes; translate
            // the embedded observer with the moving throat.
            if (lastCenter != w.transform.position || lastRadius != w.ThroatRadius || lastShape != w.ShapeExponent)
            {
                ProjectChart();
                lastCenter = w.transform.position;
                lastRadius = w.ThroatRadius;
                lastShape = w.ShapeExponent;
            }
            double q = SignedCoordinate;
            double stretch = w.Stretch(q);
            double r = w.ArealRadius(q);
            Vector3 n = WormholeRadial;
            Vector3 axis = ChartRadial;
            double radialSpeed = Vector3.Dot(velocity,axis);
            Vector3 tangent = velocity-(float)radialSpeed*axis;
            double dq = radialSpeed/(w.ThroatRadius*stretch);
            double angularSpeed = tangent.magnitude/r;
            double hStep = System.Math.Min(remaining,0.01);
            hStep = System.Math.Min(hStep,0.02/System.Math.Max(1e-8,System.Math.Abs(dq)));
            hStep = System.Math.Min(hStep,0.02/System.Math.Max(1e-8,angularSpeed));
            // Resolve steep spatial profiles using a midpoint predictor.
            double mid = q+0.5*hStep*dq;
            double midStretch = w.Stretch(mid);
            double nextQ = q+hStep*radialSpeed/(w.ThroatRadius*midStretch);
            double midLapse = w.Lapse(mid);
            Quaternion transport = Quaternion.identity;
            if (tangent.sqrMagnitude > 1e-12f)
            {
                Vector3 rotationAxis = Vector3.Cross(n,tangent).normalized;
                float angle = (float)(tangent.magnitude*hStep/w.ArealRadius(mid)*Mathf.Rad2Deg);
                transport = Quaternion.AngleAxis(angle,rotationAxis);
                WormholeRadial = (transport*n).normalized;
                velocity = transport*velocity;
                transform.rotation = transport*transform.rotation;
            }
            // On a crossing, rotate the camera and velocity by 180 degrees
            // about a tangent axis to keep forward thrust directed through
            // the throat and out into the destination sheet.
            if ((q < 0.0) != (nextQ < 0.0))
            {
                Vector3 tangentAxis = Vector3.ProjectOnPlane(velocity,WormholeRadial);
                if (tangentAxis.sqrMagnitude < 1e-8f)
                    tangentAxis = Vector3.ProjectOnPlane(transform.up,WormholeRadial);
                if (tangentAxis.sqrMagnitude < 1e-8f)
                    tangentAxis = Vector3.ProjectOnPlane(transform.right,WormholeRadial);
                Quaternion flip = Quaternion.AngleAxis(180f,tangentAxis.normalized);
                transform.rotation = flip*transform.rotation;
                velocity = flip*velocity;
            }
            SignedCoordinate = nextQ;
            ProjectChart();
            ClockValid = true;
            FlightRegion = w.name;
            CurrentStretch = w.Stretch(nextQ);
            CurrentLapse = w.Lapse(nextQ);
            ShipSeconds += hStep/Gamma;
            DistantSeconds += hStep/System.Math.Max(1e-8,midLapse);
            remaining -= hStep;
        }
        lastPosition = transform.position;
        hasLastPosition = true;
    }

	static bool Focused {
		get => Cursor.lockState == CursorLockMode.Locked;
		set {
			Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
			Cursor.visible = value == false;
		}
	}

	void OnEnable() {
		if( focusOnEnable ) Focused = true;
	}

	void OnDisable() => Focused = false;

	void Update() {
		// Input
		if( Focused )
			UpdateInput();
		else if( focusOnClick && Input.GetMouseButtonDown( 0 ) )
			Focused = true;

		// Physics
		velocity = Vector3.Lerp( velocity, Vector3.zero, dampingCoefficient * Time.deltaTime );
		if (metricAwareFlight) AdvanceMetric(Time.deltaTime);
		else { CurrentWormhole = null; hasLastPosition = false; transform.position += velocity * Time.deltaTime; }
	}

	void UpdateInput() {
		// Position
		velocity += GetAccelerationVector() * Time.deltaTime;

		// Rotation
		Vector2 mouseDelta = lookSensitivity * new Vector2( Input.GetAxis( "Mouse X" ), -Input.GetAxis( "Mouse Y" ) );
		Quaternion rotation = transform.rotation;
		Quaternion horiz = Quaternion.AngleAxis( mouseDelta.x, Vector3.up );
		Quaternion vert = Quaternion.AngleAxis( mouseDelta.y, Vector3.right );
		transform.rotation = horiz * rotation * vert;

		// Leave cursor lock
		if( Input.GetKeyDown( KeyCode.Escape ) )
			Focused = false;
	}

	Vector3 GetAccelerationVector() {
		Vector3 moveInput = default;

		void AddMovement( KeyCode key, Vector3 dir ) {
			if( Input.GetKey( key ) )
				moveInput += dir;
		}

		AddMovement( KeyCode.W, Vector3.forward );
		AddMovement( KeyCode.S, Vector3.back );
		AddMovement( KeyCode.D, Vector3.right );
		AddMovement( KeyCode.A, Vector3.left );
		AddMovement( KeyCode.Space, Vector3.up );
		AddMovement( KeyCode.LeftControl, Vector3.down );
		Vector3 direction = transform.TransformVector( moveInput.normalized );

		if( Input.GetKey( KeyCode.LeftShift ) )
			return direction * ( acceleration * accSprintMultiplier ); // "sprinting"
		return direction * acceleration; // "walking"
	}
}