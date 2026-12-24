using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MoonCleaners;
using UnityEngine.InputSystem;
using ToggleBroom;

static class Check
{
    static void Assert(bool ok,string msg){ if (!ok) throw new Exception(msg); Console.WriteLine("PASS "+msg); }
    static void Main(){
        var normal = new MoonInput.Binding("normal", "Walk", 0, Key.A, 0, null);
        MoonInput.Bindings.Add(normal);
        GameBindings.Install(new Harmony(),45,46);
        var all = MoonInput.Bindings;
        var sweep = all[1]; var walk = all[2];
        var edge = all[3];
        Assert(all.Count==4 && sweep.key==Key.Insert && walk.key==Key.Delete && edge.key==Key.PageUp && edge.section==MoonInput.Section.Driving,"register defaults and Driving/Page Up");
        GameBindings.Install(new Harmony(),45,46);
        Assert(all.Count==4 && normal.key==Key.A,"no duplicates and no stock action changes");
        bool ReadEdge(Key key){MoonInput.pressed=key; return GameBindings.Read(out _,out _,out bool v) && v;}
        Assert(!ReadEdge(Key.None) && !ReadEdge(Key.End) && ReadEdge(Key.PageUp), "Page Up activates Edge Lock");
        edge.key=Key.A;MoonInput.BindingsVersion++;
        Assert(!ReadEdge(Key.A) && !ReadEdge(Key.PageUp) && ReadEdge(Key.A), "Driving rebind suppresses capture frame and replaces Page Up live");
        Switches sw = new();
        void Tick(Key k,bool focus=true,bool esc=false,bool blocked=false){
            MoonInput.pressed=k;
            bool w=false, s=false;
            if(focus && !GameBindings.Read(out w,out s,out _)) throw new Exception("fell back to legacy keys");
            sw.Tick(focus,blocked,esc,w,s);
        }
        Tick(Key.None); Tick(Key.Insert);Tick(Key.None);Tick(Key.Delete);
        Assert(sw.Walk && sw.Sweep,"both toggles work");
        Tick(Key.None,false);Tick(Key.Delete,false);Tick(Key.Delete);
        Assert(sw.Walk && sw.Sweep,"alt-tab and focus edge");
        Tick(Key.None,true,true);
        Assert(!sw.Walk && !sw.Sweep,"Escape stops both");
        walk.key=Key.F1; MoonInput.BindingsVersion++;Tick(Key.F1);Tick(Key.None);
        Assert(!sw.Walk,"ignore captured input");
        Tick(Key.Delete);Tick(Key.None);
        Assert(!sw.Walk,"old key inactive");
        Tick(Key.F1);Tick(Key.F1);Tick(Key.None);
        Assert(sw.Walk,"new key takes effect once without restart");
        Tick(Key.None,true,false,true);
        Assert(!sw.Walk,"menu cancels walk");
        MoonInput.register=true;
        MoonInput.Bindings.Clear();
        MoonUserSettings.current.bindings.Add(new Entry{id="togglebroom.sweep",key="PageUp"});
        MoonUserSettings.current.bindings.Add(new Entry{id="togglebroom.edge",key="Home"});
        GameBindings.Install(new Harmony(),45,46);
        Assert(all.Count==3 && all[0].key==Key.PageUp && all[2].key==Key.Home,"automatic registration and late restore");
        Tick(Key.None); Tick(Key.PageUp);
        Assert(sw.Sweep && !sw.Walk,"restored input");
        MoonInput.Bindings.Clear();
        GameBindings.Install(new Harmony(),33,34);
        Assert(all[0].key==Key.PageUp && all[1].key==Key.PageDown,"custom legacy defaults");
    }
}
namespace ToggleBroom{
    static class Plugin {public static int sweepKey=45,walkKey=46; public static Log Logger=new();}
    class Log{public void LogInfo(string s){} public void LogWarning(string s)=>throw new Exception(s);}
}
namespace MoonCleaners{
    class Entry{public string id,key,pad="";}
    class MoonUserSettings {public static MoonUserSettings current=new();public List<Entry> bindings=new();}
    class MoonKeyBindingsView{public List<Row> lines=new(); public class Row{public MoonInput.Binding binding=null; public bool Choosable=>true;}}
    static class MoonInput {
        public enum Section{OnFoot,Driving}
        public enum PadButton{None}
        public static bool register;
        public static Key pressed;
        public static int BindingsVersion;
        public static List<Binding> Bindings=new();
        public class Binding{
            public string Id,Name;
            public Key key;
            public bool Pressed=>key==pressed;
            public string KeyCode=>key.ToString();
            public Section section;
            public Binding(string id,string label,Section sec,Key k,PadButton p,object f){Id=id;Name=label;section=sec;key=k;if(register)Bindings.Add(this);}
            public void Load(string value,string p){key=Enum.Parse<Key>(value);}
        }
    }
    static class ListExt{public static T get_Item<T>(this List<T> source,int i)=>source[i];}
}
namespace HarmonyLib{
    class Harmony{public void Patch(object obj,HarmonyMethod postfix){}}
    class HarmonyMethod{public HarmonyMethod(Type t,string s){}}
    static class AccessTools{public static object Method(Type t,string s)=>null;}
}
namespace UnityEngine.InputSystem{
    enum Key{None,Digit0,Digit1=10,A=25,Insert=60,Delete,PageUp,PageDown,Home,End,LeftArrow,RightArrow,UpArrow,DownArrow,Space,Backspace,Tab,CapsLock,Enter,Numpad0=90,F1=100,F13=112}
}
