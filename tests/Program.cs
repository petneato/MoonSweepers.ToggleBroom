using System;
using ToggleBroom;

sealed class Surface : ISweepSurface
{
    internal Func<float,float,float> Dust = (d,x) => x > -1.4f ? 1 : 0;
    internal Func<float,float,float> Ground = (d,x) => 0;
    public float Remaining(float ahead, float across) => Dust(ahead, across);
    public float Height(float ahead, float across) => Ground(ahead, across);
}

static class Program
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    // A deliberately simple yaw and friction model, not a reproduction of Unity physics.
    static void Drive(int side, float width, float bend, float turnRate, float cruise, float overlap)
    {
        float pos = .6f, distance = 0, angle = -.08f, speed = 0;
        var map = new Surface();
        float target = (.5f - overlap) * width;
        float Edge(float y) => bend * MathF.Sin(y * .115f) + side * target;
        map.Dust = (d,x) => {
            float lateral = pos + MathF.Cos(angle) * x + MathF.Sin(angle) * d;
            float along = distance + MathF.Cos(angle) * d - MathF.Sin(angle) * x;
            return (lateral - Edge(along)) * side >= 0 ? 0 : 1;
        };
        var plan = new EdgePlanner();
        bool full = cruise > 8;
        float dt = full ? .0625f : .125f;
        float maxError = 0, minCoverage = float.PositiveInfinity, totalCoverage = 0;
        int samples = 0;
        for (int i=0; i<320; i++)
        {
            plan.Scan(map, width, Math.Max(.85f,.35f*width), speed, dt*i, cruise, overlap, full);
            if (plan.Stop != null || plan.Side != side) throw new Exception($"Lost {side} edge at {distance} m");
            plan.Controls(speed, true, out float throttle, out bool brake);
            if (full && (brake || throttle != 1)) throw new Exception("Unnecessary speed reduction");
            speed = Math.Max(0, speed + dt*(throttle*4f - .12f*speed - (brake ? 5 : 0)));
            if (full) speed = Math.Min(speed, cruise);
            angle += turnRate * plan.Turn * dt;
            pos += dt * speed * MathF.Sin(angle);
            distance += dt * speed * MathF.Cos(angle);
            if (i > 40)
            {
                maxError = Math.Max(maxError, Math.Abs(pos - Edge(distance) + side * target));
                float tip = pos + side * .5f * width * MathF.Cos(angle);
                float along = distance - side * .5f * width * MathF.Sin(angle);
                float covered = side * (tip - Edge(along));
                minCoverage = Math.Min(minCoverage, covered);
                totalCoverage += covered;
                samples++;
            }
        }
        float mean = totalCoverage / samples;
        Check(maxError < width*.20f && distance > 100 && minCoverage > 0, $"target {cruise}, side {side}, width {width}, curve {bend}, overlap {overlap}, mean {mean:F3}m, min {minCoverage:F3}m");
        if (bend == 0) Check(Math.Abs(mean - width * overlap) < .01f * width && minCoverage > 0, "straight pass meets overlap target with no gap");
    }

    static void Main()
    {
        Handover.Checks(Check);
        TerrainChecks.Run(Check);
        foreach (float overlap in new[]{ .08f, .14f })
        foreach (float cruise in new[]{ 5.5f, 8f, 11.88f })
        foreach (int side in new[]{ -1, 1 })
        foreach (float width in new[]{ 2, 4, 8 })
        foreach (float rate in new[]{ .65f, 1.55f })
            Drive(side, width, rate < 1 ? .95f : 0, rate, cruise, overlap);
        var plan = new EdgePlanner();
        var map = new Surface();
        void Tick(float t=0, float v=5) => plan.Scan(map,4,1,v,t,5.5f,.14f);
        Tick();
        Check(plan.Side == -1 && Math.Abs(plan.Turn)<.1f && plan.Limit>5, "centered, level");
        map.Dust = (d,x) => x > -1.4f ? 0 : 1;
        Tick(.125f);
        plan.Controls(4,true,out float throttle,out bool brake);
        Check(plan.Side == -1 && plan.Missing && brake && throttle == 0,"no side switch, brake on lost edge");
        Tick(.8f);
        plan.Controls(5,true,out throttle,out brake);
        Check(plan.Missing && plan.Side == -1 && brake && throttle == 0, "stay on the brakes while checking for the original side");
        Tick(1.2f);
        Check(plan.Stop != null, "stop after sustained loss");
        foreach (int side in new[] { -1, 1 })
        {
            plan.Reset();
            map.Dust = (d,x) => side*x >= 1.44f ? 0 : 1;
            Tick();
            map.Dust = (d,x) => side*x >= 1.44f && (Math.Abs(d-2.618f)<.23f || Math.Abs(d-4.922f)<.23f) ? 0 : 1;
            Tick(.125f);
            plan.Controls(5,true,out throttle,out brake);
            Check(plan.Missing && brake && throttle==0, "no throttle on missing samples");
            Tick(.25f);
            Check(plan.Side == side && !plan.Missing && plan.Stop == null, $"interleaved scans recover side {side}");
            map.Dust = (d,x) => 0;
            Tick(.375f);
            Tick(.75f);
            map.Dust = (d,x) => side*x >= 1.44f ? 0 : 1;
            Tick(1.0f);
            Check(!plan.Missing && plan.Side == side && plan.Stop == null, $"same-side recovery after 0.75s on side {side}");
            map.Dust = (d,x) => 1;
            Tick(1.1f,0);
            Tick(1.65f,0);
            Check(plan.Stop == "Edge lost", "stationary vehicle stays stopped after losing the edge");
        }
        map = new Surface();
        plan.Reset();
        map.Dust = (d,x) => Math.Abs(x) < .1f ? 0 : 1;
        Tick();
        Check(plan.Side == 0 && plan.Stop != null,"reject one-pixel streak");
        plan.Reset();
        map = new Surface();
        map.Ground = (d,x) => x > .7f && d > 6 ? -4 : 0;
        Tick();
        plan.Controls(5,true,out throttle,out brake);
        Check(plan.Rough && brake && throttle == 0 && plan.Limit < 4, "brake before a right-wheel crater");
        plan.Reset();
        map.Dust = (d,x) => x > -.72f ? 1 : 0;
        map.Ground = (d,x) => d > 15 ? -6 : 0;
        plan.Scan(map, 2, .85f, 8, 0, 8, .14f);
        plan.Controls(8,true,out throttle,out brake);
        Check(plan.Side == -1 && plan.Rough && brake && throttle == 0 && plan.Limit < 7.5f, "8 m/s preview brakes 15 m ahead of crater");
        plan.Reset();
        map = new Surface();
        map.Ground = (d,x) => x < -.7f && d > 2 ? -4 : 0;
        Tick(.125f);
        Check(plan.Stop != null && plan.Limit==0, "stop for left-wheel cliff");
        plan.Controls(3,false,out throttle,out brake);
        Check(!brake && throttle==0,"no airborne drive");
        plan.Reset();
        map.Ground = (d,x) => d > 1 && d < 4 ? -.48f : 0;
        Tick();
        Check(plan.Stop==null && plan.Rough && plan.Limit<3, "slow crawl through moderate depression");
        plan.Reset();
        map.Ground = (d,x) => .11f*d;
        Tick();
        Check(plan.Stop==null && plan.Limit > 5, "gentle slope");
        plan.Reset();
        map.Ground = (d,x) => float.NaN;
        Tick();
        Check(plan.Stop!=null, "reject invalid terrain data");
        plan.Reset();
        map.Dust = (d,x) => float.NaN;
        Tick();
        Check(plan.Stop!=null, "reject invalid dust data");
    }
}
