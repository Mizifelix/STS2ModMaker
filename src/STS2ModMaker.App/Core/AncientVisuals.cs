using System.Text.Json;

namespace Maker.Core;

internal static class AncientVisuals
{
    public static string Generate(Project p)
    {
        static string Quote(string value) => JsonSerializer.Serialize(value);
        var scenes = new List<string>();
        for(int chapter=1;chapter<=3;chapter++)
        {
            var scene=p.AncientScenes.SingleOrDefault(s=>s.Act==chapter);
            if(scene==null)
            {
                if(AncientRuntime.Pool(p,chapter).Take(3).Count()<3)continue;
                scene=new AncientScene {Act=chapter};
            }
            string name = scene.Name.Trim();
            if (scene.ReplaceOriginal && name.Length == 0)
                name = $"第{"一二三"[scene.Act - 1]}章先古";
            string path = $"res://{p.Id}/art/AncientScene{scene.Act}";
            string File(string data, string suffix) => data.Length == 0 ? "" : path + suffix;
            var values = new[]
            {
                name, scene.Subtitle.Trim(),
                File(scene.Background, "Background.ctex"), File(scene.Portrait, "Portrait.ctex"),
                File(scene.Avatar.Length==0?scene.Portrait:scene.Avatar, "Avatar.ctex"), scene.Dialogue.Trim(), scene.Farewell.Trim(),
                File(scene.Voice, "Voice.wav"), File(scene.FarewellVoice, "FarewellVoice.wav"),
                File(scene.DialogueBox, "DialogueBox.ctex"), scene.BoxColor, scene.TextColor
            };
            string placement=FormattableString.Invariant($"{scene.BoxX:R}, {scene.BoxY:R}, {scene.BoxScale:R}");
            placement+=FormattableString.Invariant($", {scene.BoxWidth}, {scene.BoxHeight}, {scene.TextPadX}, {scene.TextPadY}, {scene.FontSize}, {scene.AvatarSize}, {scene.AvatarGap}");
            placement+=FormattableString.Invariant($", {scene.AvatarX:R}, {scene.AvatarY:R}, {(scene.ShowTitle?"true":"false")}, {scene.TitleX:R}, {scene.TitleY:R}, {scene.TitleScale:R}");
            scenes.Add($"        [{scene.Act}] = new({(scene.ReplaceOriginal ? "true" : "false")}, {scene.Volume}, {(scene.ShowAvatar ? "true" : "false")}, {scene.BoxOpacity}, {placement}, {string.Join(", ", values.Select(Quote))}),");
        }
        if (scenes.Count == 0) return "";

        return $$"""
            using System;
            using System.Collections.Generic;
            using Godot;
            using HarmonyLib;
            using MegaCrit.Sts2.Core.Entities.Ancients;
            using MegaCrit.Sts2.Core.Localization;
            using MegaCrit.Sts2.Core.Map;
            using MegaCrit.Sts2.Core.Models;
            using MegaCrit.Sts2.Core.Models.Events;
            using MegaCrit.Sts2.Core.Nodes.Events;
            using MegaCrit.Sts2.Core.Nodes.HoverTips;
            using MegaCrit.Sts2.Core.Nodes.Rooms;
            using MegaCrit.Sts2.Core.Nodes.Screens;
            using MegaCrit.Sts2.Core.Nodes.Screens.Map;
            using MegaCrit.sts2.Core.Nodes.TopBar;
            using MegaCrit.Sts2.Core.RichTextTags;
            using MegaCrit.Sts2.Core.Runs;
            using MegaCrit.Sts2.addons.mega_text;

            namespace Mod_{{p.Id}};

            [HarmonyPatch]
            internal static class WorkshopAncientVisuals
            {
                private sealed record Scene(bool Replace, int Volume, bool ShowAvatar, int BoxOpacity,
                    double BoxX, double BoxY, double BoxScale, int BoxWidth, int BoxHeight, int TextPadX, int TextPadY, int FontSize,
                    int AvatarSize, int AvatarGap, double AvatarX, double AvatarY,
                    bool ShowTitle, double TitleX, double TitleY, double TitleScale, string Name, string Subtitle,
                    string Background, string Portrait, string Avatar, string Dialogue, string Farewell,
                    string Voice, string FarewellVoice, string DialogueBox, string BoxColor, string TextColor);

                private static readonly Dictionary<int, Scene> Scenes = new()
                {
            {{string.Join("\n", scenes)}}
                };

                private static Scene? Find(EventModel model)
                {
                    if (model is not AncientEventModel ancient || ancient.GetType().Assembly != typeof(AncientEventModel).Assembly ||
                        ancient.Owner is not {} owner || owner.RunState.Players.Count != 1) return null;
                    return Scenes.GetValueOrDefault(owner.RunState.CurrentActIndex + 1);
                }

                [HarmonyPatch(typeof(NAncientEventLayout), "ShowNameBanner"), HarmonyPrefix]
                private static bool ShowTitle(AncientEventModel ____ancientEvent) =>
                    Find(____ancientEvent) is not { Replace: true, ShowTitle: false };

                [HarmonyPatch(typeof(NAncientEventLayout), "InitializeVisuals"), HarmonyPostfix]
                private static void Apply(NAncientEventLayout __instance, AncientEventModel ____ancientEvent,
                    NAncientBgContainer ____ancientBgContainer, Control? ____ancientNameBanner)
                {
                    var ancient = ____ancientEvent;
                    if (Find(ancient) is not {} design) return;
                    int act = ancient.Owner!.RunState.CurrentActIndex + 1;
                    if (____ancientNameBanner != null)
                    {
                        if (design.Replace && !design.ShowTitle) ____ancientNameBanner.Visible = false;
                        if (design.Replace && design.ShowTitle)
                        {
                            const string origin = "{{p.Id}}_TitleOrigin";
                            var header = ____ancientNameBanner;
                            if (!header.HasMeta(origin)) header.SetMeta(origin, header.Position);
                            header.PivotOffset = header.Size * 0.5f;
                            header.Position = header.GetMeta(origin).AsVector2() + header.GetViewportRect().Size *
                                new Vector2((float)design.TitleX, (float)design.TitleY) * 0.01f;
                            header.Scale = Vector2.One * (float)(design.TitleScale / 100.0);
                        }
                        if (design.Name.Length > 0)
                        {
                            var title = ____ancientNameBanner.GetNode<RichTextLabel>("%Title");
                            title.Text = "[ancient_banner]" + design.Name.Replace("[", "[lb]") + "[/ancient_banner]";
                            foreach (var effect in title.CustomEffects)
                                if (effect.AsGodotObject() is RichTextAncientBanner banner)
                                    banner.CenterCharacter = title.GetTotalCharacterCount() * 0.5f;
                        }
                        if (design.Replace)
                        {
                            var label = ____ancientNameBanner.GetNode<MegaLabel>("%Epithet");
                            // %Title is a child of %Epithet. Clear the text, never hide its parent.
                            if (design.Subtitle.Length != 0) label.SetTextAutoSize(design.Subtitle);
                            else label.Text = "";
                        }
                    }
                    if (!design.Replace && design.Background.Length == 0 && design.Portrait.Length == 0) return;

                    // Preserve the native reward buttons, controller focus handling and hitboxes.
                    var original = ____ancientBgContainer;
                    void Layer(Control node, int index, bool isPortrait = false)
                    {
                        node.MouseFilter = Control.MouseFilterEnum.Ignore;
                        __instance.AddChild(node);
                        __instance.MoveChild(node, index);
                        if (!isPortrait)
                            node.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                        else
                        {
                            node.SetAnchorAndOffset(Side.Right, 0.86f, 0f);
                            node.SetAnchorAndOffset(Side.Bottom, 0.73f, 0f);
                            node.SetAnchorAndOffset(Side.Left, 0.14f, 0f);
                            node.SetAnchorAndOffset(Side.Top, 0.03f, 0f);
                        }
                        if (node is TextureRect image) WorkshopAncientAnimation.Bind(image, act, isPortrait);
                    }

                    // Only the explicit original-art mode may keep one of Neow's layers.
                    if (!design.Replace && ancient is Neow && (design.Background.Length == 0 || design.Portrait.Length == 0))
                    {
                        var scene = original.GetChild(0);
                        var actor = scene.GetNode<CanvasItem>("SpineSprite");
                        if (design.Portrait.Length != 0) actor.Hide();
                        else
                            foreach (var child in scene.GetChildren())
                                if (child is CanvasItem layer && layer != actor) layer.Hide();
                    }
                    else
                    {
                        original.Hide();
                        if (design.Background.Length == 0)
                            Layer(new ColorRect { Name = "WorkshopAncientBackdrop", Color = new Color("0c131e") },
                                original.GetIndex());
                    }
                    if (design.Background.Length != 0)
                        Layer(new TextureRect
                        {
                            Name = "WorkshopAncientBackground",
                            Texture = ResourceLoader.Load<Texture2D>(design.Background),
                            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                            StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered
                        }, original.GetIndex());
                    if (design.Portrait.Length != 0)
                        Layer(new TextureRect
                        {
                            Name = "WorkshopAncientPortrait",
                            Texture = ResourceLoader.Load<Texture2D>(design.Portrait),
                            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
                        }, original.GetIndex() + 1, true);
                }

                private const string MapCaption = "{{p.Id}}_RoomTitle";

                // The room badge is a separate control from the dialogue and map.
                // Revert only the sizing override before the game draws a different room.
                [HarmonyPatch(typeof(NTopBarRoomIcon), "UpdateIcon"), HarmonyPrefix]
                private static void ResetBadge(TextureRect ____roomIcon)
                {
                    if (____roomIcon == null || !____roomIcon.HasMeta(MapCaption)) return;
                    var modes = ____roomIcon.GetMeta(MapCaption).AsVector2I();
                    ____roomIcon.ExpandMode = (TextureRect.ExpandModeEnum)modes.X;
                    ____roomIcon.StretchMode = (TextureRect.StretchModeEnum)modes.Y;
                    ____roomIcon.RemoveMeta(MapCaption);
                }

                [HarmonyPatch(typeof(NTopBarRoomIcon), "UpdateIcon"), HarmonyPostfix]
                private static void RoomBadge(IRunState ____runState, TextureRect ____roomIcon, TextureRect ____roomIconOutline)
                {
                    var state = ____runState;
                    if (state.CurrentRoom == null || state.Players.Count != 1 ||
                        state.CurrentMapPoint?.PointType != MapPointType.Ancient ||
                        state.Act.Ancient.GetType().Assembly != typeof(AncientEventModel).Assembly ||
                        Scenes.GetValueOrDefault(state.CurrentActIndex + 1) is not { Replace: true } design) return;
                    var icon = ____roomIcon;
                    var art = design.Avatar.Length == 0 ? design.Portrait : design.Avatar;
                    icon.SetMeta(MapCaption, new Vector2I((int)icon.ExpandMode, (int)icon.StretchMode));
                    var size = icon.Size;
                    icon.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
                    icon.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
                    icon.Texture = art.Length == 0 ? null : ResourceLoader.Load<Texture2D>(art);
                    icon.Size = size;
                    icon.Visible = art.Length != 0;
                    ____roomIconOutline.Texture = null;
                    ____roomIconOutline.Hide();
                }

                // Map points are created from the act's canonical ancient (there is no event owner yet).
                // Attach the identity only to this live starting node, never to a model or history entry.
                [HarmonyPatch(typeof(NAncientMapPoint), nameof(NAncientMapPoint.Create)), HarmonyPostfix]
                private static void MapIdentity(NAncientMapPoint __result, MapPoint point, AncientEventModel ancient,
                    IRunState runState)
                {
                    if (runState.Players.Count != 1 || point != runState.Map.StartingMapPoint ||
                        ancient.GetType().Assembly != typeof(AncientEventModel).Assembly ||
                        Scenes.GetValueOrDefault(runState.CurrentActIndex + 1) is not { Replace: true } design) return;
                    var node = __result;
                    node.SetMeta(MapCaption, design.Subtitle.Length == 0 ? design.Name : design.Name + " · " + design.Subtitle);
                    node.Ready += () =>
                    {
                        var icon = node.GetNode<TextureRect>("Icon");
                        var outline = icon.GetNode<TextureRect>("Outline");
                        outline.Hide();
                        outline.Texture = null;
                        var size = icon.Size;
                        icon.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
                        icon.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
                        string art = design.Avatar.Length != 0 ? design.Avatar : design.Portrait;
                        icon.Texture = art.Length != 0 ? ResourceLoader.Load<Texture2D>(art) : null;
                        icon.Size = size;
                        if (art.Length != 0) return;
                        var mark = new Label
                        {
                            Name = "WorkshopAncientMarker",
                            Text = System.Globalization.StringInfo.GetNextTextElement(design.Name),
                            MouseFilter = Control.MouseFilterEnum.Ignore,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        icon.AddChild(mark);
                        mark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                        mark.AddThemeFontSizeOverride("font_size", 60);
                        mark.AddThemeColorOverride("font_color", new Color("ffe09b"));
                        mark.AddThemeColorOverride("font_outline_color", new Color("102135"));
                        mark.AddThemeConstantOverride("outline_size", 12);
                    };
                }

                [HarmonyPatch(typeof(NHoverTipSet), nameof(NHoverTipSet.CreateAndShowMapPointHistory)), HarmonyPostfix]
                private static void MapTooltip(Control owner, NMapPointHistoryHoverTip historyHoverTip)
                {
                    if (owner is not NAncientMapPoint || !owner.HasMeta(MapCaption)) return;
                    var text = new LocString("run_history", "MAP_POINT_HISTORY.room_stats");
                    text.Add("MapPointType", new LocString("static_hover_tips", "ROOM_ANCIENT.title"));
                    text.Add("ModelTitle", owner.GetMeta(MapCaption).AsString().Replace("[", "[lb]"));
                    historyHoverTip.GetNode<RichTextLabel>("%RoomStats").Text = text.GetFormattedText();
                }

                [HarmonyPatch(typeof(NEventRoom), "SetTitle"), HarmonyPrefix]
                private static bool Title(NEventRoom __instance, EventModel ____event)
                {
                    if (Find(____event) is not { Replace: true } design) return true;
                    __instance.Layout!.SetTitle(design.Name);
                    return false;
                }

                [HarmonyPatch(typeof(NEventRoom), "SetDescription"), HarmonyPrefix]
                private static bool Description(EventModel ____event) => Find(____event) is not { Replace: true };

                // The native lines are cached shared model data. Substitute a new local collection,
                // never rewriting visit counters, the shared dialogue set or any native localisation key.
                [HarmonyPatch(typeof(NAncientEventLayout), nameof(NAncientEventLayout.SetDialogue)), HarmonyPrefix]
                private static void Dialogue(AncientEventModel ____ancientEvent, ref IReadOnlyList<AncientDialogueLine> lines)
                {
                    if (Find(____ancientEvent) is not { Replace: true } design) return;
                    string[] text = ____ancientEvent.IsFinished
                        ? (design.Farewell.Length == 0 ? [] : [design.Farewell])
                        : design.Dialogue.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                    var custom = new AncientDialogueLine[text.Length];
                    lines = custom;
                    if (text.Length == 0) return;
                    const string key = "{{p.Id}}.workshop.ancient.literal";
                    var table = LocManager.Instance.GetTable("ancients");
                    table.MergeWith(new Dictionary<string, string> { [key] = "{WorkshopLine}" });
                    LocString Literal(string s)
                    {
                        var line = table.GetLocString(key);
                        line.Add("WorkshopLine", s.Replace("[", "[lb]"));
                        return line;
                    }
                    for (int n = 0; n < text.Length; n++)
                        custom[n] = new AncientDialogueLine("")
                        {
                            Speaker = AncientDialogueSpeaker.Ancient,
                            LineText = Literal(text[n]),
                            NextButtonText = n + 1 == text.Length ? null :
                                Literal(LocManager.Instance.Language == "zhs" ? "继续" : "Continue")
                        };
                }

                // The parent sort resets the child's rect and scale. Read its fresh native
                // position only on that signal; deferred/repeated updates reuse that origin.
                private static void ApplyDialogueTransform(VBoxContainer box, Scene design)
                {
                    const string key = "{{p.Id}}_Dialogue";
                    const string originKey = key + "Origin";
                    var content = box.GetParentOrNull<VBoxContainer>();
                    var holder = content?.GetParentOrNull<Control>();
                    if (holder != null) holder.ClipContents = false;
                    void Place(bool sorted)
                    {
                        if (!GodotObject.IsInstanceValid(box)) return;
                        if (sorted && box.IsVisibleInTree()) box.SetMeta(originKey, box.Position);
                        var origin = box.GetMeta(originKey).AsVector2();
                        var layout = box.GetMeta(key).AsVector4();
                        var stage = box.GetViewportRect().Size;
                        box.PivotOffset = box.Size * 0.5f;
                        box.Position = origin + stage * new Vector2(layout.X, layout.Y) * 0.01f;
                        box.Scale = Vector2.One * layout.Z;
                    }
                    if (!box.HasMeta(originKey))
                    {
                        box.SetMeta(originKey, box.Position);
                        if (content != null)
                            content.Connect(Container.SignalName.SortChildren, Callable.From(() => Place(true)));
                    }
                    box.SetMeta(key, new Vector4((float)design.BoxX, (float)design.BoxY, (float)(design.BoxScale / 100.0), 0f));
                    Callable.From(() => Place(false)).CallDeferred();
                }

                [HarmonyPatch(typeof(NAncientEventLayout), nameof(NAncientEventLayout.SetDialogue)), HarmonyPostfix]
                private static void StyleDialogue(AncientEventModel ____ancientEvent, VBoxContainer ____dialogueContainer)
                {
                    if (Find(____ancientEvent) is not { Replace: true } design || ____dialogueContainer.GetChildCount() == 0) return;
                    string path = design.Avatar.Length == 0 ? design.Portrait : design.Avatar;
                    var texture = !design.ShowAvatar || path.Length == 0 ? null : ResourceLoader.Load<Texture2D>(path);
                    var image = design.DialogueBox.Length == 0 ? null : ResourceLoader.Load<Texture2D>(design.DialogueBox);
                    var tint = new Color(image == null ? new Color(design.BoxColor) : Colors.White, design.BoxOpacity / 100f);
                    bool tail = texture != null && image == null && design.BoxOpacity == 100;
                    foreach (NAncientDialogueLine line in ____dialogueContainer.GetChildren())
                    {
                        // Do not let VBox fill stretch the row to the width of the options.
                        line.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
                        line.CustomMinimumSize = new Vector2(0, design.BoxHeight);
                        line.AddThemeConstantOverride("separation", design.AvatarGap);
                        var avatar = line.GetNode<Control>("%AncientIcon");
                        avatar.CustomMinimumSize = new Vector2(design.AvatarSize, design.AvatarSize);
                        avatar.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                        avatar.ZIndex = 2;
                        var icon = avatar.GetNode<TextureRect>("Icon");
                        var outline = icon.GetNode<TextureRect>("Outline");
                        outline.Hide();
                        outline.Texture = null;
                        icon.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
                        icon.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
                        icon.Texture = texture;
                        icon.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                        icon.OffsetLeft = (float)design.AvatarX;
                        icon.OffsetRight = (float)design.AvatarX;
                        icon.OffsetTop = (float)design.AvatarY;
                        icon.OffsetBottom = (float)design.AvatarY;
                        icon.Visible = texture != null;
                        if (texture == null) avatar.Hide();

                        var dialogueBoxMargin = line.GetNode<MarginContainer>("%DialogueContainer");
                        dialogueBoxMargin.CustomMinimumSize = new Vector2(design.BoxWidth, design.BoxHeight);
                        dialogueBoxMargin.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                        // %Text is a sibling layer, so the native fade/click handling stays intact
                        // even when the bubble itself is fully transparent.
                        var bubble = line.GetNode<NinePatchRect>("%Bubble");
                        bubble.SelfModulate = tint;
                        bubble.GetNode<NinePatchRect>("Shadow").Visible = tail;
                        if (image != null)
                        {
                            // Fill the actual bubble, even for long lines or a non-4:1 skin.
                            bubble.SelfModulate = Colors.Transparent;
                            var picture = bubble.GetNodeOrNull<TextureRect>("WorkshopDialogueArt");
                            if (picture == null)
                            {
                                picture = new TextureRect
                                {
                                    Name = "WorkshopDialogueArt",
                                    MouseFilter = Control.MouseFilterEnum.Ignore,
                                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                                    StretchMode = TextureRect.StretchModeEnum.Scale
                                };
                                bubble.AddChild(picture);
                                picture.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                            }
                            picture.Texture = image;
                            picture.SelfModulate = tint;
                        }
                        var left = line.GetNode<TextureRect>("%DialogueTailLeft");
                        left.Visible = tail;
                        left.SelfModulate = tint;
                        left.GetNode<TextureRect>("Shadow").Visible = tail;
                        line.GetNode<TextureRect>("%DialogueTailRight").Hide();
                        var margins = line.GetNode<MarginContainer>("%TextContainer");
                        margins.AddThemeConstantOverride("margin_left", tail ? Math.Max(40, design.TextPadX + 16) : design.TextPadX);
                        margins.AddThemeConstantOverride("margin_right", design.TextPadX);
                        margins.AddThemeConstantOverride("margin_top", design.TextPadY);
                        margins.AddThemeConstantOverride("margin_bottom", design.TextPadY);
                        var text = line.GetNode<RichTextLabel>("%Text");
                        text.CustomMinimumSize = new Vector2(Math.Max(80, design.BoxWidth - design.TextPadX * 2), 28);
                        foreach (var font in new[] { "normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size", "mono_font_size" })
                            text.AddThemeFontSizeOverride(font, design.FontSize);
                        text.AddThemeColorOverride("default_color", new Color(design.TextColor));
                        if (!tail) text.AddThemeColorOverride("font_shadow_color", Colors.Transparent);
                    }
                    ApplyDialogueTransform(____dialogueContainer, design);
                }

                // The native layout requests the speaker icon again for every newly revealed line.
                [HarmonyPatch(typeof(NAncientDialogueLine), nameof(NAncientDialogueLine.SetSpeakerIconVisible)), HarmonyPrefix]
                private static bool ShowSpeaker(AncientEventModel ____ancient) =>
                    Find(____ancient) is not { Replace: true } design ||
                    (design.ShowAvatar && (design.Avatar.Length != 0 || design.Portrait.Length != 0));

                // An empty native SFX path still plays a fallback sound. Suppress only our own lines.
                [HarmonyPatch(typeof(NAncientDialogueLine), nameof(NAncientDialogueLine.PlaySfx)), HarmonyPrefix]
                private static bool SuppressFallback(AncientEventModel ____ancient) => Find(____ancient) is not { Replace: true };

                [HarmonyPatch(typeof(NAncientEventLayout), nameof(NAncientEventLayout.OnSetupComplete)), HarmonyPostfix]
                private static void Opening(NAncientEventLayout __instance, AncientEventModel ____ancientEvent)
                {
                    if (!____ancientEvent.IsFinished && Find(____ancientEvent) is { Replace: true } design)
                        Speak(__instance, design.Voice, design.Volume);
                }

                [HarmonyPatch(typeof(NEventRoom), "RefreshEventState"), HarmonyPostfix]
                private static void Farewell(NEventRoom __instance, EventModel eventModel)
                {
                    if (!eventModel.IsFinished || Find(eventModel) is not { Replace: true } design ||
                        __instance.Layout is not NAncientEventLayout layout) return;
                    // RefreshEventState has already cleared the opening lines and installed Proceed.
                    layout.SetDialogue(Array.Empty<AncientDialogueLine>());
                    layout.OnSetupComplete();
                    Speak(layout, design.FarewellVoice, design.Volume);
                }

                private static void Speak(NAncientEventLayout layout, string path, int volume)
                {
                    const string name = "WorkshopAncientVoice";
                    var player = layout.GetNodeOrNull<AudioStreamPlayer>(name);
                    player?.Stop();
                    if (path.Length == 0 || volume == 0) return;
                    if (player == null)
                    {
                        player = new AudioStreamPlayer { Name = name, Bus = "SFX" };
                        layout.AddChild(player);
                    }
                    // PCM16, normalised to a standard 44-byte RIFF header by the workbench.
                    byte[] data = Godot.FileAccess.GetFileAsBytes(path);
                    player.Stream = new AudioStreamWav
                    {
                        Format = AudioStreamWav.FormatEnum.Format16Bits,
                        MixRate = BitConverter.ToInt32(data, 24),
                        Stereo = BitConverter.ToInt16(data, 22) == 2,
                        Data = data[44..]
                    };
                    player.VolumeLinear = volume / 100f;
                    player.Play();
                }
            }
            """;
    }
}
