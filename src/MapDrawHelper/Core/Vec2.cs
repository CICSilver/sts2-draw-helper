namespace MapDrawHelper.Core;

/// <summary>
/// Pure C# immutable 2D float vector decoupled from GodotSharp for headless testing.
/// </summary>
public readonly record struct Vec2(float X, float Y)
{
    public static readonly Vec2 Zero = new(0f, 0f);

    public float LengthSquared() => X * X + Y * Y;

    public float Length() => MathF.Sqrt(LengthSquared());

    public float DistanceTo(Vec2 other) => (this - other).Length();

    public bool IsFinite() => float.IsFinite(X) && float.IsFinite(Y);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);

    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);

    public static Vec2 operator *(Vec2 v, float scalar) => new(v.X * scalar, v.Y * scalar);

    public static Vec2 operator *(float scalar, Vec2 v) => new(v.X * scalar, v.Y * scalar);

    public static Vec2 operator /(Vec2 v, float scalar) => new(v.X / scalar, v.Y / scalar);
}
