using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

/// <summary>An intersection between a pair of direct 2D entity drawables.</summary>
public sealed record CollisionEntityIntersection(
    Drawable2d FirstDrawable,
    Drawable2d SecondDrawable,
    CollisionResult Result);

