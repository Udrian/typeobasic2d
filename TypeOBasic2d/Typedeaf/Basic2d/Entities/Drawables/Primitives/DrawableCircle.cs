using TypeOEngine.Typedeaf.Basic2d.Engine.Graphics;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;
using TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

namespace TypeOBasic2d.Typedeaf.Basic2d.Entities.Drawables.Primitives
{
    /// <summary>
    /// A drawable class for drawing a filled or unfilled circle.
    /// </summary>
    public class DrawableCircle : Drawable2d
    {
        [TypeOInject]
        private Collision2d Collision { get; set; }

        /// <summary>
        /// Gets or sets the color associated with the object.
        /// </summary>
        [TypeOProperty("Gets or sets the color associated with the object.", null, Group = "Rendering")]
        public Color Color { get; set; } = Color.White;

        /// <summary>
        /// Gets or sets whether the circle should be filled or only drawn with a line around the border.
        /// </summary>
        [TypeOProperty("Gets or sets whether the circle should be filled or only drawn with a line around the border.", null, Group = "Rendering")]
        public bool Filled { get; set; } = true;

        /// <inheritdoc/>
        public override CollisionShape GetCollisionShape()
        {
            var bounds = BoundingBox;
            var radius = Math.Min(Math.Abs(bounds.Size.X), Math.Abs(bounds.Size.Y)) / 2;
            if (radius == 0 || HasSingularParentCollisionTransform())
                return CollisionShape.Empty;

            var center = bounds.Pos + bounds.Size / 2;
            var points = new Vec2[Canvas2d.CircleSegments];
            for (var i = 0; i < points.Length; i++)
                points[i] = center + Canvas2d.CirclePoint(radius, i);
            if (Parent is Entity2d parent)
            {
                var matrix = parent.ChildrenModelMatrix;
                for (var i = 0; i < points.Length; i++)
                    points[i] = Entity2d.TransformPoint(points[i], matrix);
            }
            return Collision.Polygon(points);
        }

        /// <inheritdoc/>
        public override void Draw(ICanvas canvas)
        {
            canvas.DrawCircle(BoundingBox, Filled, Color, Parent as Entity2d);
        }

        /// <inheritdoc/>
        protected override void Cleanup()
        {
        }

        /// <inheritdoc/>
        protected override void Initialize()
        {
        }
    }
}
