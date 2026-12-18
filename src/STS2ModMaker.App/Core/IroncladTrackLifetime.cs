namespace Maker.Core;

// Compatibility for the player's exact Ironclad skin build. Nothing is written to the Workshop folder.
static class IroncladTrackLifetime
{
    internal const string Source="""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using Godot;
        using HarmonyLib;
        using MegaCrit.Sts2.Core.Bindings.MegaSpine;
        using MegaCrit.Sts2.Core.Modding;

        namespace Mod_SpireWorkshopAncients;

        internal static class IroncladTrackLifetime
        {
            const string Skin="YUIroncladThreeStages";
            [ThreadStatic] static List<GodotObject>? temporary;

            public static void Install()
            {
                ModManager.OnModDetected += Attach;
                foreach(var mod in ModManager.GetLoadedMods()) Attach(mod);
            }

            static void Attach(Mod mod)
            {
                if(mod.state!=ModLoadState.Loaded || mod.manifest?.id!=Skin) return;
                var build=mod.assemblies.SingleOrDefault(a=>a.ManifestModule.ModuleVersionId==
                    new Guid("ca2a7b0b-58d3-4321-be3b-e70d41745202"));
                if(build==null) return;
                ModManager.OnModDetected -= Attach;
                var owner=build.GetType(Skin+".AppearanceController",true)!;
                var guard=build.GetType(Skin+".AnimationSwapGuard",true)!;
                var h=new Harmony("studio.SpireWorkshopAncients.ironclad036");
                HarmonyMethod Hook(string name)=>new HarmonyMethod(typeof(IroncladTrackLifetime),name);
                void Scope(Type type, params string[] methods)
                {
                    foreach(string method in methods)
                        h.Patch(AccessTools.Method(type,method),prefix:Hook(nameof(Begin)),finalizer:Hook(nameof(End)));
                }
                // Only synchronous value-producing code in 0.3.36. Returned values do not own a track.
                Scope(owner,"CurrentAnimation","Capture","Restore","SynchronizeGhost");
                Scope(guard,"CanSwap","CaptureIdleTracks","RestoreIdleTracks","SynchronizeIdleTracks");
                h.Patch(AccessTools.Method(owner,"LiveEntry"),postfix:Hook(nameof(Track)));
                foreach(string method in new[]{"Current","SetAnimation","AddAnimation"})
                    h.Patch(AccessTools.Method(guard,method),postfix:Hook(nameof(Track)));
                h.Patch(AccessTools.Method(guard,"Object"),prefix:Hook(nameof(Child)));
                GD.Print("[SpireWorkshopAncients] Ironclad 0.3.36 transient track lifetime active");
            }

            // Match MegaSpineBinding's PRG-6985 rule: disconnect transient native wrappers on the
            // thread that created them. Never dispose a sprite, its shared animation state or a node.
            static void Begin(out List<GodotObject>? __state)
            {
                __state=temporary;
                temporary=new(4);
            }

            static void End(List<GodotObject>? __state)
            {
                var owned=temporary!;
                temporary=__state;
                for(int i=owned.Count-1;i>=0;i--) owned[i].Dispose();
            }

            static void Track(MegaTrackEntry? __result)
            {
                if(__result!=null) temporary?.Add(__result.BoundObject);
            }

            static bool Child(GodotObject __0,string __1,ref GodotObject? __result)
            {
                if(temporary==null || __1 is not ("get_animation" or "get_next" or "get_mixing_from"))return true;
                __result=null;
                if(!GodotObject.IsInstanceValid(__0) || !__0.HasMethod(__1))return false;
                using var raw=__0.Call(__1);
                if(raw.VariantType==Variant.Type.Object && raw.AsGodotObject() is {} value && GodotObject.IsInstanceValid(value))
                {
                    temporary.Add(value);
                    __result=value;
                }
                GC.KeepAlive(__0);
                return false;
            }
        }
        """;
}
