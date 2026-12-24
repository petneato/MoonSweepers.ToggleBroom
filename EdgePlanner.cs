using System;

namespace ToggleBroom;

// Distances in metres on the local tangent plane. Positive across is driver right.
internal interface ISweepSurface
{
    float Remaining(float ahead, float across);
    float Height(float ahead, float across);
}

// Pure controller. No Unity dependencies, physics writes, or allocations per scan.
internal sealed class EdgePlanner
{
    const int HalfSamples = 12;
    const float Threshold = .32f;
    readonly float[] strip = new float[2 * HalfSamples + 1];
    readonly float[,] edge = new float[2, 3];
    readonly float[,] score = new float[2, 3];
    float previousError, bendMargin;
    public int Side { get; private set; } // -1 = cleared ground on left, +1 = right
    public float Turn { get; private set; }
    public float Limit { get; private set; }
    public bool Rough { get; private set; }
    public bool Missing { get; private set; }
    public string Stop { get; private set; }
    float lastSeen;
    int missedScans;
    internal float LostFor(float now) => Math.Max(0, now - lastSeen);
    const float DefaultBrake = 2.5f;
    float brakeStart = -1, brakeSpeed;
    internal float BrakeEstimate { get; private set; } = DefaultBrake;
    internal string Terrain { get; private set; }

    public void Reset()
    {
        Turn = Limit = previousError = lastSeen = bendMargin = 0;
        Side = 0;
        missedScans = 0;
        Stop = null;
        Missing = Rough = false;
        Terrain = null;
        BrakeEstimate = DefaultBrake;
        brakeStart = -1;
    }

    // Measure only sustained, grounded braking under our own control. Short
    // taps, frame stalls and landing impacts are unreliable deceleration data.
    internal void ObserveBrake(float now, float speed, bool onBrake)
    {
        if (!onBrake || speed < 2 || !float.IsFinite(now + speed))
        {
            brakeStart = -1;
            return;
        }
        if (brakeStart < 0 || now - brakeStart > .35f || now < brakeStart)
        {
            brakeStart = now;
            brakeSpeed = speed;
            return;
        }
        float elapsed = now - brakeStart;
        if (elapsed < .12f) return;
        float measured = (brakeSpeed - speed) / elapsed;
        // Keep headroom and learn stronger brakes slowly. Ignore implausible
        // spikes. Only moderate terrain can use the shorter braking distance.
        if (measured <= 25)
        {
            float target = Math.Clamp(.65f * measured, 1.5f, 4f);
            BrakeEstimate += (target < BrakeEstimate ? .75f : .2f) * (target - BrakeEstimate);
        }
        brakeStart = now;
        brakeSpeed = speed;
    }

    public void Scan(ISweepSurface ground, float width, float lead, float speed, float now, float cruise, float overlap, bool fullSpeed = false)
    {
        if (Stop != null) return;
        if (!float.IsFinite(width + lead + speed + now + cruise + overlap) || width <= 0)
        {
            Halt("Invalid vehicle data");
            return;
        }

        // Keep a small reserve on sustained turns at boost speed. Decay it
        // gradually to avoid leaving a thin strip at the exit of the bend.
        float dt = Math.Clamp(now - lastSeen, 0f, .25f);
        float bend = Math.Clamp((Math.Abs(Turn) - .035f) * 9f, 0, 1);
        float margin = Math.Min(width * .05f, .10f) * bend * Math.Clamp((speed - 7f) / 4f, 0, 1);
        bendMargin = Math.Max(margin, bendMargin - dt * .075f);
        float offset = width * (.5f - overlap) - bendMargin;
        float start = Math.Clamp(lead + .85f, 1.6f, 7f);
        float step = Math.Clamp(.28f * width + speed * .16f, 1.25f, 3.4f);
        float scanStart = start;
        if (missedScans > 0)
        {
            // Continue looking while the brakes are already on. Alternate
            // between normal and interleaved rows to resolve patchy strips.
            if (LostFor(now) >= 1.15f || (speed < 1f && LostFor(now) >= .6f))
            {
                Halt("Edge lost");
                return;
            }
            if ((missedScans & 1) != 0)
            {
                scanStart += step * .4f;
                step *= .6f;
            }
        }
        float spacing = Math.Clamp((width * .94f + 1.4f) / HalfSamples, .16f, 1.55f);
        for (int row = 0; row < 3; row++)
        {
            float ahead = scanStart + row * step;
            score[0, row] = score[1, row] = float.PositiveInfinity;
            for (int i = 0; i < strip.Length; i++)
            {
                float remaining = ground.Remaining(ahead, (i - HalfSamples) * spacing);
                if (!float.IsFinite(remaining)) { Halt("Dust data unavailable"); return; }
                strip[i] = Math.Clamp(remaining, 0, 1);
            }
            // Require a patch on each side of a crossing, not an isolated dusty pixel.
            for (int i = 1; i < strip.Length - 2; i++)
            {
                bool leftClean = strip[i] < Threshold;
                if (leftClean == (strip[i + 1] < Threshold)) continue;
                int side = leftClean ? -1 : 1;
                if (Side != 0 && Side != side) continue;
                float left = (strip[i - 1] + strip[i]) * .5f;
                float right = (strip[i + 1] + strip[i + 2]) * .5f;
                if (Math.Min(left, right) > .28f || Math.Max(left, right) < .55f) continue;
                float t = (Threshold - strip[i]) / (strip[i + 1] - strip[i]);
                float x = (i + t - HalfSamples) * spacing;
                float distance = Math.Abs(x - (side * offset + previousError));
                int index = leftClean ? 0 : 1;
                if (distance >= score[index, row]) continue;
                edge[index, row] = (i - HalfSamples) * spacing;
                score[index, row] = distance;
            }

            // A coarse sample can span more than the intended overlap. Refine
            // only the best crossing per side, keeping the broad search cheap.
            for (int k = 0; k < 2; k++)
            {
                if (!float.IsFinite(score[k, row])) continue;
                float lo = edge[k, row], hi = lo + spacing;
                for (int pass = 0; pass < 4; pass++)
                {
                    float x = (lo + hi) * .5f;
                    float dust = ground.Remaining(ahead, x);
                    if (!float.IsFinite(dust)) { Halt("Dust data unavailable"); return; }
                    if ((dust < Threshold) == (k == 0)) lo = x;
                    else hi = x;
                }
                edge[k, row] = (lo + hi) * .5f;
                score[k, row] = Math.Abs(edge[k, row] - ((k * 2 - 1) * offset + previousError));
            }
        }

        // Fit a short line along the same boundary. Prefer the closest supported
        // crossing on acquisition, then keep that clean side until explicitly reset.
        float best = float.PositiveInfinity, error = 0, slope = 0;
        int selected = 0;
        for (int k = 0; k < 2; k++)
        {
            int side = k * 2 - 1;
            for (int a = 0; a < 2; a++)
            for (int b = a + 1; b < 3; b++)
            {
                float quality = score[k, a] + score[k, b];
                if (!float.IsFinite(quality)) continue;
                float m = (edge[k,b] - edge[k,a]) / ((b-a) * step);
                if (Math.Abs(m) > .95f) continue;
                float near = edge[k,a] - m * (step * a + scanStart - start);
                float e = near - side * offset * MathF.Sqrt(1 + m*m);
                float tolerance = missedScans > 0 ? Math.Clamp(.4f * width, .65f, 1.5f) : Math.Max(1.45f, .66f * width);
                if (Math.Abs(e - previousError) > tolerance) continue;
                quality += .4f * Math.Abs(m) + a * spacing - (b - a) * spacing * .65f;
                if (quality >= best) continue;
                best = quality;
                selected = side;
                error = e;
                slope = m;
            }
        }

        Missing = selected == 0;
        if (Missing)
        {
            Turn = Limit = 0;
            if (Side == 0) Halt("Line up alongside a swept edge");
            else missedScans++;
            return;
        }

        Side = selected;
        missedScans = 0;
        lastSeen = now;
        previousError = error;
        float gain = 1f / Math.Max(2.4f, start + .32f * width + .12f * speed);
        // At the higher cruise setting the same delay covers more ground.
        // Correct heading sooner so a narrow sweeper stays on a curved edge.
        float response = 1 + Math.Clamp((speed - 4f) * .22f, 0, 1.8f);
        float request = Math.Clamp(response * (error * gain + .86f * slope), -.88f, .88f);
        Turn += .55f * (request - Turn);
        Limit = fullSpeed ? float.PositiveInfinity : cruise / (1f + 1.65f * Math.Abs(Turn));
        Rough = false;
        Terrain = null;
        InspectTerrain(ground, width, start, speed, fullSpeed);
    }

    void InspectTerrain(ISweepSurface ground, float width, float start, float speed, bool fullSpeed)
    {
        // Three lines across the chassis. Preview farther at speed. Sample changes
        // in slope as well as slope itself: a rounded hill and a lip are different.
        const float stride = 1.1f;
        float decel = fullSpeed ? Math.Min(DefaultBrake, BrakeEstimate) : DefaultBrake;
        float track = Math.Clamp(.34f * width, .65f, 2.8f);
        float margin = Math.Clamp(start, 2f, 4.5f) + speed * .42f;
        // Look beyond the bottom of a crater even when moving slowly.
        int count = Math.Clamp((int)MathF.Ceiling((margin + speed*speed / (2*decel) + 4) / stride), fullSpeed ? 14 : 8, 72);
        float left = ground.Height(0, -track), mid = ground.Height(0, 0), right = ground.Height(0, track);
        float lastL = 0, lastM = 0, lastR = 0;
        for (int i = 1; i <= count; i++)
        {
            float d = i * stride;
            float bend = Turn * Math.Min(d * .42f, .048f * d * d);
            float l = ground.Height(d, bend - track);
            float m = ground.Height(d, bend);
            float r = ground.Height(d, bend + track);
            float gl = (l - left) / stride, gm = (m - mid) / stride, gr = (r - right) / stride;
            float grade = MaxAbs(gl, gm, gr);
            float lip = i == 1 ? 0 : MaxAbs(gl - lastL, gm - lastM, gr - lastR);
            float cross = Math.Max(Math.Abs(l - m), Math.Abs(r - m)) / track;
            if (!float.IsFinite(grade + lip + cross)) { Halt("Terrain data unavailable"); return; }
            float risk = Math.Max(grade, Math.Max(lip * 1.65f, cross));
            // A convex rim unloads the wheels. Take the worst track, even
            // when the centre stays flat. A rising gradient is a bowl.
            float crest = i == 1 ? 0 : Math.Max(lastL - gl, Math.Max(lastM - gm, lastR - gr));
            float room = Math.Max(0, d - stride - margin);
            if (fullSpeed && crest > .035f && crest <= .125f)
            {
                // At boost speed even a rounded crest can launch the vehicle.
                // Approximate the curvature by change of grade over distance.
                // Aim below 5.2 m/s² of vertical acceleration (v² * curvature).
                float safe = MathF.Sqrt(5.2f * stride / crest + 2f * decel * room);
                if (safe < Limit) { Limit = safe; Rough = true; Terrain = "crest"; }
            }
            if (fullSpeed ? lip > .125f || grade > .32f || cross > .38f : risk > .15f)
            {
                float cap = grade > .88f || cross > .82f || lip > .85f ? 0 :
                    Math.Clamp(5f - 7f * (risk - .15f), 1.25f, 5f);
                bool moderate = fullSpeed && crest <= .125f && lip <= .30f &&
                    grade <= .52f && cross <= .50f;
                float availableBrake = decel;
                if (moderate)
                {
                    // Blend back to the original limits near sharp transitions.
                    float severity = Math.Max(Math.Max((lip - .125f) / .175f, (crest - .07f) / .055f),
                        Math.Max((grade - .32f) / .20f, (cross - .38f) / .12f));
                    float allowance = 1 - Math.Clamp(severity, 0, 1);
                    cap += (8f - cap) * allowance;
                    availableBrake += (BrakeEstimate - decel) * allowance;
                }
                float safe = MathF.Sqrt(cap * cap + 2f * availableBrake * room);
                if (safe < Limit)
                {
                    Limit = safe;
                    Rough = true;
                    Terrain = cap == 0 ? "drop" : crest > .125f ? "rim" :
                        cross > .38f ? "side slope" : lip > .125f ? "dip" : "slope";
                }
                if (cap == 0 && room <= 0) { Halt("Steep drop or rim"); return; }
            }
            left = l; mid = m; right = r;
            lastL = gl; lastM = gm; lastR = gr;
        }
    }

    static float MaxAbs(float a, float b, float c) =>
        Math.Max(Math.Abs(a), Math.Max(Math.Abs(b), Math.Abs(c)));

    public void Halt(string reason)
    {
        Stop = reason;
        Limit = Turn = 0;
    }

    public void Controls(float speed, bool grounded, out float throttle, out bool brake)
    {
        throttle = 0;
        brake = false;
        if (!grounded) return;
        brake = Stop != null || Missing || speed > Limit + .4f;
        if (!brake) throttle = Math.Clamp((Limit - speed) * .68f, 0, 1);
    }
}
