using System;
using ToggleBroom;

static class TerrainChecks
{
    public static void Run(Action<bool,string> check)
    {
        var plan = new EdgePlanner();
        var road = new Surface { Dust = (d,x) => x >= .84f ? 0 : 1 };
        void Scan(float speed = 11.88f) => plan.Scan(road, 2, .85f, speed, 0, 5.5f, .08f, true);
        void Brake(float rate)
        {
            for (int i=0; i<5; ++i) plan.ObserveBrake(.125f*i, 11.88f-rate*.125f*i, true);
            plan.ObserveBrake(.63f, 8, false);
        }
        float Hinge(float d) => .09f * Math.Abs(d - 2.2f);
        road.Ground = (d,x) => Hinge(d);
        Scan();
        float bowl = plan.Limit;
        check(plan.Terrain == "dip" && bowl > 6 && bowl < 8, "rounded bowl carries speed");
        road.Ground = (d,x) => -Hinge(d);
        Scan();
        float rim = plan.Limit;
        check(plan.Terrain == "rim" && rim < 4.1f && rim < bowl, "convex rim keeps its low limit");
        road.Ground = (d,x) => -.04f * Math.Abs(d - 2.2f);
        Scan();
        plan.Controls(11.8f,true,out float throttle,out bool brake);
        check(plan.Terrain == "crest" && plan.Limit > 7.6f && plan.Limit < 11.4f && brake && throttle == 0,
            "slow at boost speed before a rounded crest");
        plan.Controls(7.6f,true,out throttle,out brake);
        check(!brake && throttle > 0, "cross that same crest without braking at 7.6 m/s");
        road.Ground = (d,x) => .04f * Math.Abs(d - 2.2f);
        Scan();
        check(!plan.Rough && float.IsPositiveInfinity(plan.Limit), "no crest penalty at the bottom of a shallow dip");
        foreach (int side in new[]{-1,1})
        {
            road.Ground = (d,x) => side*x > .5f ? -Math.Max(0, .18f * (Math.Min(d,3.3f)-2.2f)) : 0;
            Scan();
            check(plan.Terrain=="rim" && plan.Limit < 4.1f, $"rim under wheel {side} with flat centre");
        }
        road.Ground = (d,x) => .36f*d;
        Scan();
        check(plan.Terrain == "slope" && plan.Limit > 6.5f, "predictable steady slope");
        road.Ground = (d,x) => .09f*Math.Abs(d-22);
        Scan();
        float before = plan.Limit;
        Brake(9);
        Scan();
        check(plan.BrakeEstimate > 2.5f && plan.BrakeEstimate <= 4 && plan.Limit > before,
            "measured braking shortens approach to a rounded dip");
        road.Ground = (d,x) => d >= 22 ? -4 : 0;
        Scan();
        float drop = plan.Limit;
        plan.Reset();
        Scan();
        check(plan.BrakeEstimate == 2.5f && plan.Terrain=="drop" && Math.Abs(drop-plan.Limit)<.001f,
            "strong brake history never delays braking for a cliff and resets on release");
        Brake(2);
        Scan();
        check(plan.Limit < drop, "weak brakes increase stopping distance");
        plan.Reset();
        plan.ObserveBrake(1, 11, true);
        plan.ObserveBrake(1.02f, 9, false);
        plan.ObserveBrake(2, 11, true);
        plan.ObserveBrake(2.5f, 8, true);
        check(plan.BrakeEstimate == 2.5f, "ignore brake taps and long gaps");
        road.Ground = (d,x) => d > 13 ? -4 : 0;
        Scan(2);
        check(plan.Terrain == "drop" && plan.Limit > 2, "preview next rim from a slow basin");
        road.Ground = (d,x) => d > 2 ? -4 : 0;
        Scan();
        check(plan.Stop != null && plan.Limit==0, "emergency stop at a steep drop");
    }
}
