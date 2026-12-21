using static Maker.Core.Workspace;
namespace Maker.Core;

// Compile both complete generated files without Steam discovery or game access.
// The declaration fixture checks C# shape, not compatibility with an installed game.
static class SceneCompileTests
{
    internal static async Task<int> Run()
    {
        var dir=Directory.CreateDirectory(Cache("checks","scene-"+Guid.NewGuid().ToString("N"))).FullName;
        using var log=new StreamWriter(Cache("scene-offline-build.txt"));
        log.WriteLine("OFFLINE: synthetic API declarations only; no game DLLs loaded, no mod executed or installed.");
        try
        {
            var p=new Project{Id="DialogueProbe",AncientScenes=[new(){
                Act=1,Name="观星者",Dialogue="欢迎。\n星光在此。",Farewell="再会。",ShowAvatar=true,
                Background=Artwork.Card,Avatar=Artwork.Relic,Portrait=Artwork.Relic,DialogueBox=Artwork.Card,
                AvatarFit=new("cover","top",135),BoxX=-6.25,BoxY=4.5,BoxScale=88.5,
                AvatarSize=128,AvatarGap=-24,AvatarX=-2.5,AvatarY=4.75,TitleX=3.5,TitleY=-15,TitleScale=78.5,
                BackgroundMotion=SceneDesign.Track("background","推镜",5,5,true,1),
                PortraitMotion=SceneDesign.Track("portrait","悬浮",5,4,true,1)
            }]};
            ProjectStore.Check(p);
            string Put(string name,string source)
            {
                var path=Path.Combine(dir,name);
                File.WriteAllText(path,source);
                return path;
            }
            log.WriteLine("AncientVisuals.cs SHA256 "+Hash(Put("AncientVisuals.cs",AncientVisuals.Generate(p))));
            log.WriteLine("AncientAnimation.cs SHA256 "+Hash(Put("AncientAnimation.cs",AncientAnimation.Generate(p))));
            Put("Declarations.cs",Declarations);
            Put("Scene.csproj","""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <LangVersion>13</LangVersion>
                    <Nullable>enable</Nullable>
                    <NuGetAudit>false</NuGetAudit>
                  </PropertyGroup>
                </Project>
                """);
            string config=Put("NuGet.Config","""<configuration><packageSources><clear /></packageSources></configuration>""");
            void Set(string key,string value)=>Environment.SetEnvironmentVariable(key,value);
            Set("TEMP",dir);Set("TMP",dir);Set("DOTNET_CLI_HOME",Cache("cli"));
            Set("DOTNET_CLI_TELEMETRY_OPTOUT","1");Set("DOTNET_GENERATE_ASPNET_CERTIFICATE","false");
            Set("DOTNET_ADD_GLOBAL_TOOLS_TO_PATH","0");Set("DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE","true");
            Set("DOTNET_CLI_UI_LANGUAGE","en-US");Set("NUGET_PACKAGES",Cache("packages"));
            Set("RestoreSources",Directory.CreateDirectory(Path.Combine(dir,"empty-feed")).FullName);
            string[] args=["build","Scene.csproj","-c","Release","-warnaserror","--disable-build-servers",
                "-p:UseSharedCompilation=false","-p:RestoreConfigFile="+config];
            log.WriteLine("> dotnet.exe "+string.Join(" ",args));
            log.WriteLine(await new ChildRunner(CancellationToken.None).Run("dotnet.exe",dir,args));
            log.WriteLine("PASS offline scene compilation, DLL SHA256 "+Hash(Path.Combine(dir,"bin","Release","net10.0","Scene.dll")));
            return 0;
        }
        catch(Exception e){log.WriteLine("FAIL "+e);return 1;}
        finally{Directory.Delete(dir,true);}
    }

    internal const string Declarations="""
        using System;
        using System.Collections.Generic;
        using Godot;
        using MegaCrit.Sts2.Core.Entities.Ancients;
        using MegaCrit.Sts2.Core.Localization;
        using MegaCrit.Sts2.Core.Map;
        using MegaCrit.Sts2.Core.Models;
        using MegaCrit.Sts2.Core.Nodes.Events;
        using MegaCrit.Sts2.Core.Runs;

        namespace HarmonyLib
        {
            public class HarmonyPatch:Attribute { public HarmonyPatch(){} public HarmonyPatch(Type type,string method){} }
            public class HarmonyPrefix:Attribute {}
            public class HarmonyPostfix:Attribute {}
        }
        namespace Godot
        {
            public readonly record struct Vector2I(int X,int Y);
            public readonly record struct Vector4(float X,float Y,float Z,float W);
            public readonly record struct Vector2(float X,float Y)
            {
                public static Vector2 One=>default;
                public static Vector2 operator *(Vector2 a,float b)=>default;
                public static Vector2 operator *(Vector2 a,Vector2 b)=>default;
                public static Vector2 operator +(Vector2 a,Vector2 b)=>default;
            }
            public readonly record struct Rect2(Vector2 Size);
            public struct Variant
            {
                public static implicit operator Variant(Vector2 value)=>default;
                public static implicit operator Variant(Vector4 value)=>default;
                public static implicit operator Variant(Vector2I value)=>default;
                public static implicit operator Variant(string value)=>default;
                public Vector2 AsVector2()=>default;
                public Vector4 AsVector4()=>default;
                public Vector2I AsVector2I()=>default;
                public object? AsGodotObject()=>null;
                public string AsString()=>"";
            }
            public static class Mathf
            {
                public static float Abs(float x)=>default;
                public static float Cos(float x)=>default;
                public static float Sin(float x)=>default;
                public static float Max(float x,float y)=>default;
                public static float Clamp(float x,float y,float z)=>default;
                public static float Lerp(float x,float y,float z)=>default;
            }
            public struct Callable
            {
                public static Callable From<T>(Action<T> action)=>default;
                public static Callable From(Action action)=>default;
                public void CallDeferred(){}
            }
            public class Tween
            {
                public void SetLoops(){}
                public void TweenMethod(Callable method,float from,float to,double time){}
            }
            public struct Color
            {
                public Color(string code){}
                public Color(Color c,float alpha){}
                public Color(float r,float g,float b,float a){}
            }
            public static class Colors { public static Color White=>default; public static Color Transparent=>default; }
            public enum Side { Top,Right,Bottom,Left }
            public enum HorizontalAlignment { Center }
            public enum VerticalAlignment { Center }
            public class GodotObject
            {
                public static bool IsInstanceValid(GodotObject obj)=>true;
                public void Connect(string signal,Callable callable){}
            }
            public class Node:GodotObject
            {
                public string Name {get;set;}="";
                public event Action Ready {add{} remove{}}
                public int GetIndex()=>0;
                public T GetNode<T>(string path) where T:Node=>null!;
                public T? GetNodeOrNull<T>(string path) where T:Node=>null;
                public T GetParent<T>() where T:Node=>null!;
                public T? GetParentOrNull<T>() where T:Node=>null;
                public Node GetChild(int i)=>null!;
                public int GetChildCount()=>0;
                public Node[] GetChildren()=>[];
                public void AddChild(Node child){}
                public void MoveChild(Node child,int index){}
                public Tween CreateTween()=>null!;
                public bool HasMeta(string name)=>false;
                public void SetMeta(string name,Variant value){}
                public void RemoveMeta(string name){}
                public Variant GetMeta(string name)=>default;
            }
            public class CanvasItem:Node
            {
                public Color SelfModulate {get;set;}
                public bool Visible {get;set;}
                public int ZIndex {get;set;}
                public bool IsVisibleInTree()=>true;
                public void Hide(){}
                public Rect2 GetViewportRect()=>default;
            }
            public class Control:CanvasItem
            {
                public enum LayoutPreset { FullRect }
                public enum SizeFlags { ShrinkCenter }
                public SizeFlags SizeFlagsHorizontal {get;set;}
                public SizeFlags SizeFlagsVertical {get;set;}
                public bool ClipContents {get;set;}
                public Vector2 CustomMinimumSize {get;set;}
                public float OffsetLeft {get;set;}
                public float OffsetRight {get;set;}
                public float OffsetTop {get;set;}
                public float OffsetBottom {get;set;}
                public enum MouseFilterEnum { Ignore }
                public MouseFilterEnum MouseFilter {get;set;}
                public Vector2 Position {get;set;}
                public Vector2 Size {get;set;}
                public Vector2 Scale {get;set;}
                public Vector2 PivotOffset {get;set;}
                public float RotationDegrees {get;set;}
                public float Rotation=>0;
                public float AnchorLeft=>0;
                public float AnchorTop=>0;
                public event Action Resized {add{} remove{}}
                public void SetAnchorAndOffset(Side side,float anchor,float offset){}
                public void SetAnchorsAndOffsetsPreset(LayoutPreset preset){}
                public void AddThemeFontSizeOverride(string name,int size){}
                public void AddThemeColorOverride(string name,Color color){}
                public void AddThemeConstantOverride(string name,int value){}
            }
            public class ColorRect:Control { public Color Color {get;set;} }
            public class Texture2D {}
            public static class ResourceLoader { public static T Load<T>(string path)=>default!; }
            public class TextureRect:Control
            {
                public enum ExpandModeEnum { IgnoreSize }
                public enum StretchModeEnum { Scale, KeepAspectCentered, KeepAspectCovered }
                public ExpandModeEnum ExpandMode {get;set;}
                public StretchModeEnum StretchMode {get;set;}
                public Texture2D? Texture {get;set;}
            }
            public class NinePatchRect:Control {}
            public class Container:Control { public static class SignalName { public const string SortChildren="sort_children"; } }
            public class MarginContainer:Container {}
            public class VBoxContainer:Container {}
            public class HBoxContainer:Container {}
            public class Label:Control
            {
                public string Text {get;set;}="";
                public HorizontalAlignment HorizontalAlignment {get;set;}
                public VerticalAlignment VerticalAlignment {get;set;}
            }
            public class RichTextLabel:Control
            {
                public string Text {get;set;}="";
                public int GetTotalCharacterCount()=>0;
                public Variant[] CustomEffects=>[];
            }
            public static class FileAccess { public static byte[] GetFileAsBytes(string path)=>[]; }
            public class AudioStreamWav
            {
                public enum FormatEnum { Format16Bits }
                public FormatEnum Format {get;set;}
                public int MixRate {get;set;}
                public bool Stereo {get;set;}
                public byte[] Data {get;set;}=[];
            }
            public class AudioStreamPlayer:Node
            {
                public string Bus {get;set;}="";
                public float VolumeLinear {get;set;}
                public AudioStreamWav? Stream {get;set;}
                public void Stop(){}
                public void Play(){}
            }
        }
        namespace MegaCrit.Sts2.Core.Localization
        {
            public class LocString
            {
                public LocString(string table,string key){}
                public void Add(string key,object value){}
                public string GetFormattedText()=>"";
            }
            public class LocTable
            {
                public void MergeWith(Dictionary<string,string> table){}
                public LocString GetLocString(string key)=>null!;
            }
            public class LocManager
            {
                public static LocManager Instance=>null!;
                public string Language=>"";
                public LocTable GetTable(string table)=>null!;
            }
        }
        namespace MegaCrit.Sts2.Core.Map
        {
            public enum MapPointType { Ancient }
            public class MapPoint { public MapPointType PointType=>default; }
            public class RunMap { public MapPoint StartingMapPoint=>null!; }
        }
        namespace MegaCrit.Sts2.Core.Runs
        {
            public interface IRunState
            {
                int CurrentActIndex {get;}
                IReadOnlyList<Player> Players {get;}
                MapPoint? CurrentMapPoint {get;}
                object? CurrentRoom {get;}
                RunMap Map {get;}
                ActModel Act {get;}
            }
            public class Player { public IRunState RunState=>null!; }
        }
        namespace MegaCrit.Sts2.Core.Models
        {
            public class EventModel { public bool IsFinished=>false; }
            public class AncientEventModel:EventModel { public Player? Owner=>null; }
            public class ActModel { public AncientEventModel Ancient=>null!; }
        }
        namespace MegaCrit.Sts2.Core.Models.Events { public class Neow:AncientEventModel {} }
        namespace MegaCrit.Sts2.Core.Entities.Ancients
        {
            public enum AncientDialogueSpeaker { Ancient }
            public class AncientDialogueLine
            {
                public AncientDialogueLine(string key){}
                public AncientDialogueSpeaker Speaker {get;set;}
                public LocString LineText {get;set;}=null!;
                public LocString? NextButtonText {get;set;}
            }
        }
        namespace MegaCrit.Sts2.Core.Nodes.Events
        {
            public class NAncientBgContainer:Control {}
            public class NEventLayout:Control { public void SetTitle(string title){} }
            public class NAncientEventLayout:NEventLayout
            {
                public void SetDialogue(IReadOnlyList<AncientDialogueLine> lines){}
                public void OnSetupComplete(){}
            }
            public class NAncientDialogueLine:HBoxContainer
            {
                public void SetSpeakerIconVisible(bool visible){}
                public void PlaySfx(){}
            }
        }
        namespace MegaCrit.Sts2.Core.Nodes.Rooms { public class NEventRoom:Control { public NEventLayout? Layout=>null; } }
        namespace MegaCrit.Sts2.Core.Nodes.Screens.Map { public class NAncientMapPoint:Control { public static void Create(){} } }
        namespace MegaCrit.Sts2.Core.Nodes.HoverTips
        {
            public class NMapPointHistoryHoverTip:Control {}
            public class NHoverTipSet:Control { public static void CreateAndShowMapPointHistory(){} }
        }
        namespace MegaCrit.sts2.Core.Nodes.TopBar { public class NTopBarRoomIcon:Control {} }
        namespace MegaCrit.Sts2.Core.RichTextTags { public class RichTextAncientBanner { public float CenterCharacter {get;set;} } }
        namespace MegaCrit.Sts2.addons.mega_text { public class MegaLabel:Label { public void SetTextAutoSize(string text){} } }
        """;
}
