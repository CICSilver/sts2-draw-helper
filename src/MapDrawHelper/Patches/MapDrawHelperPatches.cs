using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MapDrawHelper.Core;
using MapDrawHelper.UI;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace MapDrawHelper.Patches;

internal sealed class DrawingHelperContext
{
    public LazyBrushEngine Engine { get; } = new();
    public LazyBrushGuideOverlay? Overlay { get; set; }
    public MapDrawHelperBar? UiBar { get; set; }
    public bool IsStrokeStabilized { get; private set; }

    public void BeginStroke(Vector2 position, float radius)
    {
        Engine.Radius = radius;
        Engine.BeginStroke(new Vec2(position.X, position.Y));
        IsStrokeStabilized = Engine.IsActive;
    }

    public void DisableForCurrentStroke()
    {
        IsStrokeStabilized = false;
        Engine.EndStroke();
    }

    public void EndStroke()
    {
        IsStrokeStabilized = false;
        Engine.EndStroke();
        Overlay?.Hide();
    }
}

internal static class HelperSessionState
{
    private static readonly FieldInfo? DrawingToolsField =
        typeof(NMapScreen).GetField("_drawingTools", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly FieldInfo? InputDrawingsField =
        typeof(NMapDrawingInput).GetField("_drawings", BindingFlags.Instance | BindingFlags.NonPublic);

    public static readonly ConditionalWeakTable<NMapDrawings, DrawingHelperContext> DrawingContexts = new();
    public static readonly ConditionalWeakTable<NMapScreen, MapDrawHelperBar> ScreenUiBars = new();

    public static DrawingHelperContext GetOrCreateContext(NMapDrawings drawings)
        => DrawingContexts.GetValue(drawings, static _ => new DrawingHelperContext());

    public static Control? GetDrawingTools(NMapScreen screen)
        => DrawingToolsField?.GetValue(screen) as Control;

    public static NMapDrawings? GetDrawings(NMapDrawingInput input)
        => InputDrawingsField?.GetValue(input) as NMapDrawings;

    public static void EndStrokeAndHide(NMapDrawings? drawings)
    {
        if (drawings is null)
        {
            return;
        }

        if (DrawingContexts.TryGetValue(drawings, out DrawingHelperContext? ctx))
        {
            ctx.EndStroke();
        }
    }

    public static void SyncAfterSettingsChange(NMapScreen screen)
    {
        NMapDrawings? drawings = screen.Drawings;
        if (drawings is null || !DrawingContexts.TryGetValue(drawings, out DrawingHelperContext? ctx))
        {
            return;
        }

        if (!ctx.IsStrokeStabilized)
        {
            return;
        }

        float radius = Plugin.Settings.Preset.GetRadius();
        ctx.Engine.Radius = radius;

        if (Plugin.Settings.ShowGuide && radius > 0.001f)
        {
            ctx.Overlay?.Update(
                new Vector2(ctx.Engine.PenPosition.X, ctx.Engine.PenPosition.Y),
                new Vector2(ctx.Engine.CursorPosition.X, ctx.Engine.CursorPosition.Y),
                radius);
        }
        else
        {
            ctx.Overlay?.Hide();
        }
    }

    public static bool IsPointInsideBar(NMapScreen? screen, NMapDrawings? drawings, Vector2 globalPosition)
    {
        if (screen is not null && ScreenUiBars.TryGetValue(screen, out MapDrawHelperBar? screenBar))
        {
            if (screenBar.IsGlobalPointInside(globalPosition))
            {
                return true;
            }
        }

        if (drawings is not null
            && DrawingContexts.TryGetValue(drawings, out DrawingHelperContext? ctx)
            && ctx.UiBar is not null)
        {
            return ctx.UiBar.IsGlobalPointInside(globalPosition);
        }

        return false;
    }

    public static bool IsTextInputFocused(Node node)
    {
        if (!GodotObject.IsInstanceValid(node))
        {
            return false;
        }

        Control? focused = node.GetViewport()?.GuiGetFocusOwner();
        return focused is LineEdit or TextEdit;
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Ready))]
internal static class NMapScreenReadyPatch
{
    private static void Postfix(NMapScreen __instance)
    {
        NMapDrawings? drawings = __instance.Drawings;
        if (drawings is null)
        {
            return;
        }

        DrawingHelperContext ctx = HelperSessionState.GetOrCreateContext(drawings);
        ctx.Overlay?.Dispose();
        ctx.Overlay = new LazyBrushGuideOverlay(drawings);

        Control? drawingTools = HelperSessionState.GetDrawingTools(__instance);
        var uiBar = new MapDrawHelperBar(
            __instance,
            drawingTools,
            Plugin.Settings,
            () => HelperSessionState.SyncAfterSettingsChange(__instance));

        ctx.UiBar = uiBar;
        HelperSessionState.ScreenUiBars.AddOrUpdate(__instance, uiBar);
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Process))]
internal static class NMapScreenProcessPatch
{
    private static void Postfix(NMapScreen __instance)
    {
        if (!__instance.Visible)
        {
            return;
        }

        if (HelperSessionState.ScreenUiBars.TryGetValue(__instance, out MapDrawHelperBar? uiBar))
        {
            uiBar.SyncWithDrawingTools();
        }
    }
}

[HarmonyPatch(typeof(NMapScreen), "OnVisibilityChanged")]
internal static class NMapScreenVisibilityPatch
{
    private static void Postfix(NMapScreen __instance)
    {
        if (HelperSessionState.ScreenUiBars.TryGetValue(__instance, out MapDrawHelperBar? uiBar))
        {
            uiBar.SyncWithDrawingTools();
        }

        if (!__instance.Visible)
        {
            HelperSessionState.EndStrokeAndHide(__instance.Drawings);
        }
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen.Close))]
internal static class NMapScreenClosePatch
{
    private static void Postfix(NMapScreen __instance)
    {
        HelperSessionState.EndStrokeAndHide(__instance.Drawings);
        if (HelperSessionState.ScreenUiBars.TryGetValue(__instance, out MapDrawHelperBar? uiBar))
        {
            uiBar.SyncWithDrawingTools();
        }
    }
}

[HarmonyPatch(typeof(NMapScreen), nameof(NMapScreen._Input))]
internal static class NMapScreenInputPatch
{
    private static void Postfix(NMapScreen __instance, InputEvent inputEvent)
    {
        if (!__instance.IsOpen
            || !__instance.IsVisibleInTree()
            || (NCapstoneContainer.Instance?.InUse ?? false))
        {
            return;
        }

        if (inputEvent is not InputEventKey { Pressed: true, Echo: false } keyEvent)
        {
            return;
        }

        if (HelperSessionState.IsTextInputFocused(__instance))
        {
            return;
        }

        StabilizerPreset current = Plugin.Settings.Preset;
        StabilizerPreset next = keyEvent.Keycode switch
        {
            Key.Bracketleft => current.StepDown(),
            Key.Bracketright => current.StepUp(),
            _ => current
        };

        if (next == current)
        {
            return;
        }

        Plugin.Settings.Preset = next;
        Plugin.Settings.Save();

        if (HelperSessionState.ScreenUiBars.TryGetValue(__instance, out MapDrawHelperBar? uiBar))
        {
            uiBar.RefreshVisualState();
        }

        HelperSessionState.SyncAfterSettingsChange(__instance);
    }
}

[HarmonyPatch(typeof(NMouseModeMapDrawingInput), "ProcessMouseDrawingEvent")]
internal static class MouseDrawingInputGuardPatch
{
    private static bool Prefix(NMouseModeMapDrawingInput __instance, InputEvent inputEvent)
    {
        if (inputEvent is not InputEventMouseButton { Pressed: true } mouseButton)
        {
            return true;
        }

        NMapDrawings? drawings = HelperSessionState.GetDrawings(__instance);
        if (HelperSessionState.IsPointInsideBar(NMapScreen.Instance, drawings, mouseButton.GlobalPosition))
        {
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(NMapScreen), "ProcessMouseDrawingEvent")]
internal static class MapScreenMouseDrawingGuardPatch
{
    private static bool Prefix(NMapScreen __instance, InputEvent inputEvent)
    {
        if (inputEvent is not InputEventMouseButton { Pressed: true } mouseButton)
        {
            return true;
        }

        if (HelperSessionState.IsPointInsideBar(__instance, __instance.Drawings, mouseButton.GlobalPosition))
        {
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.BeginLineLocal))]
internal static class NMapDrawingsBeginLinePatch
{
    private static bool Prefix(NMapDrawings __instance, Vector2 position, DrawingMode? overrideDrawingMode)
    {
        try
        {
            DrawingHelperContext ctx = HelperSessionState.GetOrCreateContext(__instance);
            DrawingMode mode = overrideDrawingMode ?? __instance.GetLocalDrawingMode(useOverride: false);
            bool shouldStabilize = mode == DrawingMode.Drawing
                && Plugin.Settings.Preset != StabilizerPreset.Off
                && !Input.IsKeyPressed(Key.Alt);

            if (shouldStabilize)
            {
                float radius = Plugin.Settings.Preset.GetRadius();
                ctx.BeginStroke(position, radius);
                if (Plugin.Settings.ShowGuide)
                {
                    ctx.Overlay?.Update(position, position, radius);
                }
                else
                {
                    ctx.Overlay?.Hide();
                }
            }
            else
            {
                ctx.DisableForCurrentStroke();
                ctx.Overlay?.Hide();
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[MapDrawHelper] BeginLineLocal prefix failed, falling back to vanilla: {ex}");
            HelperSessionState.EndStrokeAndHide(__instance);
        }

        return true;
    }
}

[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.UpdateCurrentLinePositionLocal))]
internal static class NMapDrawingsUpdateLinePatch
{
    private static bool Prefix(NMapDrawings __instance, ref Vector2 position)
    {
        try
        {
            if (!HelperSessionState.DrawingContexts.TryGetValue(__instance, out DrawingHelperContext? ctx)
                || !ctx.IsStrokeStabilized)
            {
                return true;
            }

            float radius = Plugin.Settings.Preset.GetRadius();
            ctx.Engine.Radius = radius;

            LazyBrushStep step = ctx.Engine.UpdateCursor(new Vec2(position.X, position.Y));
            var penPos = new Vector2(step.PenPosition.X, step.PenPosition.Y);
            var cursorPos = new Vector2(step.CursorPosition.X, step.CursorPosition.Y);

            if (Plugin.Settings.ShowGuide && radius > 0.001f)
            {
                ctx.Overlay?.Update(penPos, cursorPos, radius);
            }
            else
            {
                ctx.Overlay?.Hide();
            }

            if (!step.ShouldEmit)
            {
                return false;
            }

            position = new Vector2(step.EmittedPoint.X, step.EmittedPoint.Y);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error($"[MapDrawHelper] UpdateCurrentLinePositionLocal prefix failed, falling back to vanilla: {ex}");
            HelperSessionState.EndStrokeAndHide(__instance);
            return true;
        }
    }
}

[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.StopLineLocal))]
internal static class NMapDrawingsStopLinePatch
{
    private static void Postfix(NMapDrawings __instance)
        => HelperSessionState.EndStrokeAndHide(__instance);
}

[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.ClearDrawnLinesLocal))]
internal static class NMapDrawingsClearLocalPatch
{
    private static void Postfix(NMapDrawings __instance)
        => HelperSessionState.EndStrokeAndHide(__instance);
}

[HarmonyPatch(typeof(NMapDrawings), nameof(NMapDrawings.ClearAllLines))]
internal static class NMapDrawingsClearAllPatch
{
    private static void Postfix(NMapDrawings __instance)
        => HelperSessionState.EndStrokeAndHide(__instance);
}
