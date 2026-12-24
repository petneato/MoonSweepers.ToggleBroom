using System;
using MoonCleaners;
using UnityEngine;

namespace ToggleBroom;

// Only drives the vehicle currently occupied by the local driver. Never modifies
// the transform, velocity, dust, cargo, upgrades, or terrain.
internal sealed class EdgeDrive : ISweepSurface
{
    const float Interval = .125f;
    readonly EdgePlanner plan = new();
    MoonPrototypeVehicle vehicle;
    MoonWalker driver;
    MoonWorld world;
    MoonTerrain terrain;
    Vector3 origin, forward, right;
    float nextScan, nextLog, lastTurn, lastThrottle, stoppedAt, airborneAt, stalledAt;
    float acquireUntil, minDust, maxDust, boostAfter;
    bool braking, applied, boostRequested;
    public bool Active => driver is not null;
    public string Status { get; private set; }

    public string Start(MoonWalker local)
    {
        if (!local || !local.Mounted || local.Passenger) return "Edge Lock needs the driver seat";
        var v = local.mountedVehicle;
        if (!v || !v.IsDriven || !v.World || v.World.Terrain == null) return "Vehicle not ready";
        if (!v.Grounded || v.InAir) return "Wait for ground contact";
        if (v.CleaningWidth <= .1f || v.DustCapacityKg <= 0) return "Use a sweeping vehicle";
        if (v.DustFull) return "Unload the vehicle first";
        if (v.ForwardSpeed < -.5f) return "Face forward before locking";
        if (v.CruiseOn || v.Autopilot) return "Turn off cruise and autopilot first";
        plan.Reset();
        vehicle = v;
        driver = local;
        world = v.World;
        terrain = world.Terrain;
        nextScan = nextLog = lastTurn = lastThrottle = boostAfter = 0;
        airborneAt = stalledAt = stoppedAt = -1;
        acquireUntil = Time.time + 4f;
        Status = "Edge Lock - scanning";
        Plugin.Logger.LogInfo($"Edge Lock requested at {v.ForwardSpeed:F1} m/s, input {MoonInput.Throttle:F2}, steer {MoonInput.Steer:F2}, brake {v.brake}, boost {v.BoostOn}, boosting {v.Boosting}");
        return null;
    }

    public void Release()
    {
        var v = vehicle;
        vehicle = null;
        driver = null;
        world = null;
        terrain = null;
        Status = null;
        bool clear = applied;
        applied = false;
        bool clearBrake = braking;
        braking = false;
        bool clearBoost = boostRequested;
        boostRequested = false;
        if (!clear || !v) return;
        if (clearBoost && v.boost && !v.boostLatched && !(Application.isFocused && MoonInput.Boost.Held)) v.boost = false;
        if (v.throttle == lastThrottle) v.throttle = 0;
        if (v.steer == lastTurn) v.steer = 0;
        if (clearBrake && v.brake) v.brake = false;
    }

    // Called after the game's input update, before the next physics step.
    // Returning a message tells the driver to release the controls immediately.
    public string Step()
    {
        var v = vehicle;
        if (!driver || !driver.isActiveAndEnabled || !world || !v || !v.isActiveAndEnabled ||
            !driver.Mounted || driver.Passenger || driver.mountedVehicle != v || !v.IsDriven ||
            driver.MenuBlocked || driver.UIBlocked || driver.Building || driver.Overview || driver.Survey ||
            MoonInput.Typing || v.CruiseOn || v.Autopilot || v.Flipped || v.Flipping)
            return "Edge Lock off";
        float now = Time.time;
        float travel = v.ForwardSpeed;
        float speed = Math.Abs(travel);
        if (!float.IsFinite(speed)) return "Edge Lock off - invalid speed";
        // W and a latched boost can both be active at handover. Neither means
        // "cancel". Check actual driver intent independently of our own outputs.
        bool focused = Application.isFocused;
        if (focused && (MoonInput.MoveBack.Held || MoonInput.Throttle < -.25f))
            return "Edge Lock off - reverse";
        if (focused && MoonInput.Jump.Held) return "Edge Lock off - brake";
        if (applied && v.brake && !braking) return "Edge Lock off - vehicle brake";
        bool steering = focused && Math.Abs(MoonInput.Steer) > .25f;
        if (steering && applied) return "Edge Lock off - steering";
        if (!applied)
        {
            if (!focused) return "Edge Lock off - focus lost before lock";
            if (now >= acquireUntil) return steering ? "Release steering to lock" : "Line up alongside a swept edge";
            if (steering)
            {
                Status = "Edge Lock - release steering to lock";
                return null;
            }
        }
        bool grounded = v.Grounded && !v.InAir;
        plan.ObserveBrake(now, speed, applied && braking && grounded && Plugin.EdgeFullSpeed &&
                          !plan.Missing && plan.Stop == null && Math.Abs(lastTurn) < .35f);
        if (v.DustFull) plan.Halt("Hopper full");
        if (travel < -1f) plan.Halt("Rolling backwards");
        if (!grounded && airborneAt < 0) airborneAt = now;
        if (airborneAt >= 0)
        {
            float duration = now - airborneAt;
            if (duration > .28f && plan.Stop == null)
            {
                Plugin.Logger.LogInfo($"Airborne {duration:F2}s, previous terrain {plan.Terrain ?? "clear"}, limit {plan.Limit:F1}, steer {plan.Turn:F2}");
                plan.Halt("Lost ground contact");
            }
            if (grounded)
            {
                // Recheck the ground before supplying any input on landing.
                nextScan = 0;
                if (duration >= .06f && plan.Stop == null)
                {
                    boostAfter = now + .6f;
                    Plugin.Logger.LogInfo($"Landed after {duration:F2}s at {speed:F1} m/s, checking terrain before boost");
                }
                airborneAt = -1;
            }
        }
        if (grounded && speed < .28f && !plan.Missing && plan.Stop == null)
        {
            if (stalledAt < 0) stalledAt = now;
            if (now - stalledAt > 3f) plan.Halt("Vehicle stuck");
        }
        else stalledAt = -1;

        if (grounded && now >= nextScan && plan.Stop == null)
        {
            nextScan = now + (speed > 7f ? Interval * .5f : Interval);
            var frame = v.transform;
            origin = frame.position;
            var up = origin.normalized;
            right = Vector3.Cross(up, frame.forward).normalized;
            forward = Vector3.Cross(right, up).normalized;
            if (origin.sqrMagnitude < 1 || forward.sqrMagnitude < .5f) return "Edge Lock - invalid heading";
            float width = v.CleaningWidth;
            // Look past our own current sweep so the new strip is not the target.
            float lead = Math.Clamp(.35f * width, .85f, 3.5f);
            if (v.hasCleanPoint) lead = Math.Max(lead, Vector3.Dot(v.lastCleanPoint - origin, forward));
            minDust = float.PositiveInfinity;
            maxDust = float.NegativeInfinity;
            bool wasMissing = plan.Missing;
            float lostFor = plan.LostFor(now);
            plan.Scan(this, width, lead, speed, now, Plugin.EdgeSpeed, Plugin.EdgeOverlap, Plugin.EdgeFullSpeed);
            if (plan.Side == 0 && plan.Missing)
            {
                // Let the user finish lining up. Do not apply any throttle, brake
                // or steering until two rows actually agree on a boundary.
                Status = "Edge Lock - line up beside a swept edge";
                if (now >= nextLog)
                {
                    nextLog = now + 1f;
                    Plugin.Logger.LogInfo($"Searching for edge: dust {minDust:F3}..{maxDust:F3}, width {width:F1}, lead {lead:F1}, speed {speed:F1}");
                }
                plan.Reset();
                return null;
            }
            if (!applied && plan.Side == 0) return plan.Stop ?? "No swept edge";
            if (plan.Missing && !wasMissing)
                Plugin.Logger.LogInfo($"Edge missing, side {plan.Side}, speed {speed:F1}, last steer {lastTurn:F2}, dust {minDust:F3}..{maxDust:F3}");
            if (wasMissing && !plan.Missing && plan.Stop == null)
            {
                boostAfter = Math.Max(boostAfter, now + .25f);
                Plugin.Logger.LogInfo($"Edge recovered after {lostFor:F2}s on side {plan.Side} at {speed:F1} m/s");
            }
            string mode = speed > plan.Limit + .4f ? "slowing" :
                plan.Rough && speed > plan.Limit - 1.5f ? plan.Terrain : now < boostAfter ? "settling" :
                Plugin.EdgeFullSpeed ? "full power" : "tracking";
            Status = plan.Missing ? "Edge Lock - searching" :
                $"EDGE  {(plan.Side < 0 ? "clean left" : "clean right")}    {mode}    {speed:F1} m/s";
            if (!applied || now >= nextLog)
            {
                nextLog = now + (applied ? 6f : 2f);
                var limit = float.IsPositiveInfinity(plan.Limit) ? "vehicle max" : $"{plan.Limit:F1}";
                Plugin.Logger.LogInfo($"{Status}, width {width:F1}, steer {plan.Turn:F2}, limit {limit}, terrain {plan.Terrain ?? "clear"}, braking estimate {plan.BrakeEstimate:F2} m/s², boost input {boostRequested}, boosting {v.Boosting}, dust {minDust:F3}..{maxDust:F3}");
            }
        }

        if (!applied && plan.Side == 0) return plan.Stop;
        if (plan.Stop != null)
        {
            if (stoppedAt < 0) Plugin.Logger.LogInfo($"Edge Lock braking: {plan.Stop} at {speed:F1} m/s");
            Status = $"Edge Lock - braking: {plan.Stop}";
            if (stoppedAt < 0) stoppedAt = now;
            if (grounded && speed < .28f && now - stoppedAt >= .35f) return "Stopped - " + plan.Stop;
        }
        plan.Controls(speed, grounded, out lastThrottle, out bool brake);
        float steer = grounded ? plan.Turn : 0;
        lastTurn = grounded ? Mathf.MoveTowards(lastTurn, steer, 3.5f * Time.deltaTime) : 0;
        applied = true;
        boostRequested = Plugin.EdgeFullSpeed && grounded && now >= boostAfter && !brake && lastThrottle >= .999f;
        v.boost = boostRequested;
        v.steer = lastTurn;
        v.throttle = lastThrottle;
        if (brake || braking) v.brake = brake;
        braking = brake;
        return null;
    }

    // The moon is spherical. Project offsets back to unit directions, even at a
    // pole or a cube-face seam. Both sampling APIs are read-only.
    Vector3 Direction(float ahead, float across)
    {
        float x = origin.x + forward.x * ahead + right.x * across;
        float y = origin.y + forward.y * ahead + right.y * across;
        float z = origin.z + forward.z * ahead + right.z * across;
        float inv = 1f / MathF.Sqrt(x*x + y*y + z*z);
        return new Vector3(x * inv, y * inv, z * inv);
    }

    public float Remaining(float ahead, float across)
    {
        float dust = world.RemainingAt(Direction(ahead, across));
        minDust = Math.Min(minDust, dust);
        maxDust = Math.Max(maxDust, dust);
        return dust;
    }
    public float Height(float ahead, float across) => terrain.Height(Direction(ahead, across));
}
