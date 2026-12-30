using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

/// <summary>An intersection between a world-space point and one direct 2D entity drawable.</summary>
public sealed record CollisionEntityPointIntersection(Drawable2d Drawable, CollisionResult Result);

