using TypeOEngine.Typedeaf.Basic2d.Engine.Graphics;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces;
using TypeOEngine.Typedeaf.TypeOBasic2d.Collision;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeOBasic2d.Typedeaf.Basic2d.Entities.Drawables.Primitives
{
    /// <summary>
    /// A Drawable class for drawing a filled or unfilled rectangle
    /// </summary>
    public class DrawableRectangle : Drawable2d
    {
        [TypeOInject]
        private Collision2d Collision { get; set; }

        /// <summary>
        /// Gets or sets the color associated with the object.
        /// </summary>
        [TypeOProperty("Gets or sets the color associated with the object.", null, Group = "Rendering")]
        public Color Color { get; set; } = Color.White;

        /// <summary>
        /// Gets or sets if the rectangle should be filled or only drawn with a line around the border
        /// </summary>
        [TypeOProperty("Gets or sets if the rectangle should be filled or only drawn with a line around the border", null, Group = "Rendering")]
        public bool Filled { get; set; } = true;

        /// <inheritdoc/>
        public override CollisionShape GetCollisionShape()
        {
            if (Size.X == 0 || Size.Y == 0 || HasSingularCollisionTransform())
                return CollisionShape.Empty;
            var (topLeft, topRight, bottomRight, bottomLeft) = WorldCorners;
            return Collision.Polygon(new[] { topLeft, topRight, bottomRight, bottomLeft });
        }

        /// <inheritdoc/>
        public override void Draw(ICanvas canvas)
        {
            var scaledSize = Size * Scale;
            var position = Position - scaledSize * Origin;
            canvas.DrawRectangle(position, scaledSize, Filled, Color, Rotation, scaledSize * Origin, Parent as Entity2d);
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
