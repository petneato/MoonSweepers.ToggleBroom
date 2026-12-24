using System;
using MoonCleaners;
using ToggleBroom;
using UnityEngine;

// Exercise the real input and vehicle adapter without loading the game.
static class Handover
{
    public static void Checks(Action<bool,string> check)
    {
        var driver = new MoonWalker();
        var car = driver.mountedVehicle;
        var edge = new EdgeDrive();
        string Tick() { Time.time += .13f; return edge.Step(); }
        MoonInput.Throttle = 1;
        car.ForwardSpeed = 11.88f;
        car.BoostOn = car.Boosting = car.boost = true;
        car.throttle = 1;
        check(edge.Start(driver) == null && Tick() == null && car.brake && !car.boost &&
            car.throttle == 0 && edge.Status.Contains("clean left"), "lock and brake at 11.88 m/s with W and boost");
        check(Tick() == null && car.brake, "controller's own brake does not cancel");
        car.ForwardSpeed = 4;
        check(Tick() == null && !car.brake && car.throttle > 0, "throttle resumes at tracking speed");
        MoonInput.Throttle = 0;
        Application.isFocused = false;
        check(Tick() == null && car.throttle > 0, "maintain established lock in background");
        Application.isFocused = true;
        MoonInput.Steer = 1;
        check(Tick()?.EndsWith("steering") == true, "steering takes over");
        edge.Release();
        check(car.throttle == 0 && car.steer == 0, "release outputs");
        check(edge.Start(driver) == null && Tick() == null && car.throttle == 0, "wait for driver to release steering");
        MoonInput.Steer = .04f;
        car.World.AllDust = true;
        check(Tick() == null && Tick() == null && !car.brake && car.throttle == 0, "no blind driving during acquisition");
        car.World.AllDust = false;
        check(Tick() == null && car.throttle > 0, "acquire after aligning");
        MoonInput.MoveBack.Held = true;
        check(Tick()?.EndsWith("reverse") == true, "reverse takes over");
        edge.Release();
        MoonInput.MoveBack.Held = false;
        MoonInput.Jump.Held = true;
        check(edge.Start(driver) == null && Tick()?.EndsWith("brake") == true, "brake takes over");
        edge.Release();
        MoonInput.Jump.Held = false;
        car.World.AllDust = true;
        check(edge.Start(driver) == null && Tick() == null, "start search without edge");
        Time.time += 4;
        check(Tick() != null && car.throttle == 0 && !car.brake, "search times out safely");
        edge.Release();
        car.World.AllDust = false;
        car.ForwardSpeed = 11.88f;
        car.BoostOn = car.Boosting = car.boost = false;
        Plugin.EdgeFullSpeed = true;
        check(edge.Start(driver) == null && Tick() == null && !car.brake && car.boost && car.throttle == 1,
            "full throttle and boost at 11.88 m/s, no user boost needed");
        car.ForwardSpeed = 15;
        check(Tick() == null && car.boost && !car.brake && car.throttle == 1, "no speed limiter above 12 m/s");
        edge.Release();
        check(!car.boost && !car.boostLatched, "release boost without changing the game toggle");
        car.ForwardSpeed = 11.88f;
        car.World.Terrain.Drop = true;
        check(edge.Start(driver) == null && Tick() == null && !car.boost && car.brake && car.throttle == 0,
            "cut boost and brake before crater");
        car.World.Terrain.Drop = false;
        check(Tick() == null && car.boost && !car.brake && car.throttle == 1,"resume boost when clear");
        car.Grounded = false;
        check(Tick() == null && !car.boost && !car.brake && car.throttle == 0, "release all drive inputs while airborne");
        car.Grounded = true;
        check(Tick() == null && !car.boost && car.throttle > 0, "settle on landing before boosting");
        Time.time += .65f;
        check(Tick() == null && car.boost, "resume boost after a stable landing");
        car.World.AllDust = true;
        check(Tick() == null && !car.boost && car.brake && car.throttle == 0, "brake on missing boundary");
        car.World.AllDust = false;
        check(Tick() == null && !car.boost && !car.brake && car.throttle > 0, "confirm recovered edge before boosting");
        car.Grounded = false;
        Tick();
        Time.time += .3f;
        car.Grounded = true;
        check(Tick() == null && car.brake && !car.boost && car.throttle == 0 && edge.Status.Contains("Lost ground contact"),
            "long flight still triggers a stop even if a frame was skipped");
        edge.Release();
    }
}

namespace ToggleBroom
{
    static class Plugin
    {
        internal const float EdgeSpeed = 5.5f, EdgeOverlap = .08f;
        internal static bool EdgeFullSpeed;
        internal static readonly Log Logger = new();
        internal class Log { public void LogInfo(string s) {} }
    }
}
namespace UnityEngine
{
    class Component
    {
        public bool isActiveAndEnabled = true;
        public static implicit operator bool(Component c) => c != null;
    }
    static class Time { public static float time, deltaTime = .13f; }
    static class Application { public static bool isFocused = true; }
    static class Mathf
    {
        public static float MoveTowards(float a, float b, float d) => a + Math.Clamp(b-a,-d,d);
    }
    record struct Vector3(float x, float y, float z)
    {
        public float sqrMagnitude => Dot(this,this);
        public Vector3 normalized { get { float r = MathF.Sqrt(sqrMagnitude); return new(x/r,y/r,z/r); } }
        public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 Cross(Vector3 a,Vector3 b) => new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
        public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
    }
}
namespace MoonCleaners
{
    static class MoonInput
    {
        public static bool Typing => false;
        public static float Throttle, Steer;
        public static Binding MoveBack = new(), Jump = new(), Boost = new();
        public class Binding { public bool Held; }
    }
    class MoonWalker : Component
    {
        public MoonPrototypeVehicle mountedVehicle = new();
        public bool Mounted = true, Passenger = false, MenuBlocked = false, UIBlocked = false,
            Building = false, Overview = false, Survey = false;
    }
    class MoonPrototypeVehicle : Component
    {
        public MoonWorld World = new();
        public bool Grounded = true, InAir = false, IsDriven = true, DustFull = false, CruiseOn = false,
            Autopilot = false, Flipped = false, Flipping = false, Boosting, BoostOn, boost, boostLatched = false, brake, hasCleanPoint = false;
        public float CleaningWidth = 4, DustCapacityKg = 100, ForwardSpeed, throttle, steer;
        public Vector3 lastCleanPoint = default;
        public (Vector3 position, Vector3 forward) transform => (new(0,1000,0),new(0,0,1));
    }
    class MoonWorld : Component
    {
        public bool AllDust;
        public MoonTerrain Terrain = new();
        public float RemainingAt(Vector3 dir) => AllDust || dir.x > -.0014f ? 1 : 0;
    }
    class MoonTerrain
    {
        public bool Drop;
        public float Height(Vector3 dir) => Drop && dir.z > .025f ? -6 : 0;
    }
}
