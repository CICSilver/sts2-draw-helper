using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;

namespace MapDrawHelper.UI;

/// <summary>
/// Pure-composition visual guide overlay attached directly as a child of NMapDrawings (not drawViewport).
/// </summary>
public sealed class LazyBrushGuideOverlay : IDisposable
{
    private const int RingSegments = 40;
    private const int DotSegments = 12;
    private const float PenDotRadius = 3.2f;

    private readonly Node2D _root;
    private readonly Line2D _ringLine;
    private readonly Line2D _ropeLine;
    private readonly Line2D _penDotLine;
    private float _cachedRadius = -1f;
    private bool _disposed;

    public LazyBrushGuideOverlay(NMapDrawings owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        _root = new Node2D
        {
            Name = "MapDrawHelper_GuideRoot",
            ZIndex = 100,
            Visible = false
        };

        _ringLine = new Line2D
        {
            Name = "MapDrawHelper_Ring",
            Width = 1.5f,
            DefaultColor = new Color(1.0f, 0.94f, 0.72f, 0.42f),
            Antialiased = true,
            Closed = true
        };

        _ropeLine = new Line2D
        {
            Name = "MapDrawHelper_Rope",
            Width = 2.0f,
            DefaultColor = new Color(1.0f, 0.86f, 0.42f, 0.85f),
            Antialiased = true
        };

        _penDotLine = new Line2D
        {
            Name = "MapDrawHelper_PenDot",
            Width = 2.4f,
            DefaultColor = new Color(1.0f, 0.96f, 0.80f, 0.92f),
            Antialiased = true,
            Closed = true,
            Points = BuildCirclePoints(PenDotRadius, DotSegments)
        };

        _root.AddChild(_ringLine);
        _root.AddChild(_ropeLine);
        _root.AddChild(_penDotLine);
        owner.AddChild(_root);

        owner.TreeExiting += OnOwnerTreeExiting;
    }

    public void Update(Vector2 penPos, Vector2 cursorPos, float radius)
    {
        if (_disposed || !GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        if (radius <= 0.001f || !float.IsFinite(radius))
        {
            Hide();
            return;
        }

        if (MathF.Abs(radius - _cachedRadius) > 0.01f)
        {
            _ringLine.Points = BuildCirclePoints(radius, RingSegments);
            _cachedRadius = radius;
        }

        _ringLine.Position = penPos;
        _penDotLine.Position = penPos;
        _ropeLine.Points = [penPos, cursorPos];
        _root.Visible = true;
    }

    public void Hide()
    {
        if (_disposed || !GodotObject.IsInstanceValid(_root))
        {
            return;
        }

        _root.Visible = false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (GodotObject.IsInstanceValid(_root))
        {
            _root.QueueFree();
        }
    }

    private void OnOwnerTreeExiting()
    {
        Dispose();
    }

    private static Vector2[] BuildCirclePoints(float radius, int segments)
    {
        var points = new Vector2[segments];
        float step = MathF.Tau / segments;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * step;
            points[i] = new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
        }

        return points;
    }
}
