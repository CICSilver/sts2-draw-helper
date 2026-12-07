namespace MapDrawHelper.Core;

public readonly record struct LazyBrushStep(
    bool ShouldEmit,
    Vec2 EmittedPoint,
    Vec2 PenPosition,
    Vec2 CursorPosition,
    bool IsTaut);

/// <summary>
/// Geometric lazy-brush (virtual string/rope) stabilizer.
/// </summary>
public sealed class LazyBrushEngine
{
    private const float Epsilon = 1e-4f;
    private float _radius = 20f;
    private float _minEmitDistance = 3.5f;

    public float Radius
    {
        get => _radius;
        set => _radius = float.IsFinite(value) ? MathF.Max(0f, value) : _radius;
    }

    public float MinEmitDistance
    {
        get => _minEmitDistance;
        set => _minEmitDistance = float.IsFinite(value) ? MathF.Max(0f, value) : _minEmitDistance;
    }

    public bool IsActive { get; private set; }
    public Vec2 PenPosition { get; private set; }
    public Vec2 CursorPosition { get; private set; }
    public Vec2 LastEmittedPosition { get; private set; }

    public LazyBrushEngine(float radius = 20f, float minEmitDistance = 3.5f)
    {
        Radius = radius;
        MinEmitDistance = minEmitDistance;
    }

    public void BeginStroke(Vec2 startPosition)
    {
        if (!startPosition.IsFinite())
        {
            IsActive = false;
            return;
        }

        IsActive = true;
        PenPosition = startPosition;
        CursorPosition = startPosition;
        LastEmittedPosition = startPosition;
    }

    public LazyBrushStep UpdateCursor(Vec2 rawCursorPosition)
    {
        if (!IsActive || !rawCursorPosition.IsFinite())
        {
            return new LazyBrushStep(
                ShouldEmit: false,
                EmittedPoint: PenPosition,
                PenPosition: PenPosition,
                CursorPosition: CursorPosition,
                IsTaut: false);
        }

        CursorPosition = rawCursorPosition;

        if (_radius <= 0.001f)
        {
            PenPosition = rawCursorPosition;
            float moved = PenPosition.DistanceTo(LastEmittedPosition);
            if (moved > Epsilon && moved >= _minEmitDistance)
            {
                LastEmittedPosition = PenPosition;
                return new LazyBrushStep(
                    ShouldEmit: true,
                    EmittedPoint: PenPosition,
                    PenPosition: PenPosition,
                    CursorPosition: CursorPosition,
                    IsTaut: true);
            }

            return new LazyBrushStep(
                ShouldEmit: false,
                EmittedPoint: PenPosition,
                PenPosition: PenPosition,
                CursorPosition: CursorPosition,
                IsTaut: false);
        }

        Vec2 delta = rawCursorPosition - PenPosition;
        float dist = delta.Length();

        // Deadzone: cursor is inside or on the rope radius; keep pen completely still.
        if (dist <= _radius + Epsilon)
        {
            return new LazyBrushStep(
                ShouldEmit: false,
                EmittedPoint: PenPosition,
                PenPosition: PenPosition,
                CursorPosition: rawCursorPosition,
                IsTaut: false);
        }

        // Rope is taut: pull pen along the unit direction from pen to cursor.
        Vec2 dir = delta / dist;
        Vec2 newPen = rawCursorPosition - dir * _radius;
        PenPosition = newPen;

        if (PenPosition.DistanceTo(LastEmittedPosition) >= _minEmitDistance)
        {
            LastEmittedPosition = PenPosition;
            return new LazyBrushStep(
                ShouldEmit: true,
                EmittedPoint: PenPosition,
                PenPosition: PenPosition,
                CursorPosition: rawCursorPosition,
                IsTaut: true);
        }

        return new LazyBrushStep(
            ShouldEmit: false,
            EmittedPoint: PenPosition,
            PenPosition: PenPosition,
            CursorPosition: rawCursorPosition,
            IsTaut: true);
    }

    public void EndStroke()
    {
        // Intentionally do not snap PenPosition to CursorPosition to avoid end-of-stroke tails.
        IsActive = false;
    }
}
