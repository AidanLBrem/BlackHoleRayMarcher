using System;

internal struct WormholeClocks
{
    public double ShipSeconds { get; private set; }
    public double OutsideSeconds { get; private set; }

    // Match LapseAndLogSlope in EllisWormhole.shader. The profile is symmetric
    // and becomes exactly flat beyond twice the shell distance.
    public static double Lapse(double distance, double shellDistance, double logThroat, double logShell)
    {
        double depth = Math.Abs(distance)/shellDistance;
        if (depth >= 2.0) return 1.0;
        double t = depth < 1.0 ? depth : depth - 1.0;
        double blend = t*t*(3.0 - 2.0*t);
        double logRate = depth < 1.0
            ? logThroat + (logShell - logThroat)*blend
            : logShell*(1.0 - blend);
        return Math.Pow(10.0, logRate);
    }

    public void Advance(double properSeconds, double gamma, double lapse)
    {
        ShipSeconds += properSeconds;
        OutsideSeconds += properSeconds*gamma/lapse;
    }
}
