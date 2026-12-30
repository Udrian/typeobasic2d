using TypeOEngine.Typedeaf.Basic2d.Engine.Graphics;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces;
using TypeOEngine.Typedeaf.Core.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

namespace TypeOEngine.Typedeaf.TypeOBasic2d
{
    namespace Entities.Drawables
    {
        /// <summary>
        /// Represents a drawable 2D texture that can be rendered on a canvas with configurable properties such as
        /// scale, rotation, color, and flipping.
        /// </summary>
        /// <remarks>This class extends <see cref="Drawable2d"/> and provides additional functionality for
        /// rendering textures. The texture can be customized using properties such as scale, rotation, color, and flipping.
        /// The <see cref="Draw(ICanvas)"/> method is used to render the texture on the specified canvas.</remarks>
        public class DrawableTexture : Drawable2d
        {
            private int _tileWidth;
            private int _tileHeight;
            private int _currentFrame;

            [TypeOInject(Optional = true)]
            private Collision2d Collision { get; set; }

            /// <summary>
            /// Gets or sets the texture associated with the object.
            /// </summary>
            [TypeOProperty("Gets or sets the texture associated with the object.", Group = "Rendering")]
            public Texture Texture { get; set; }

            /// <summary>Gets or sets the tile width in pixels. Zero disables sprite-sheet slicing.</summary>
            [TypeOProperty("Tile width in pixels. Set both tile dimensions above zero to use a sprite sheet.", Group = "Tiling")]
            public int TileWidth
            {
                get => _tileWidth;
                set
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(value);
                    _tileWidth = value;
                }
            }

            /// <summary>Gets or sets the tile height in pixels. Zero disables sprite-sheet slicing.</summary>
            [TypeOProperty("Tile height in pixels. Set both tile dimensions above zero to use a sprite sheet.", Group = "Tiling")]
            public int TileHeight
            {
                get => _tileHeight;
                set
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(value);
                    _tileHeight = value;
                }
            }

            /// <summary>Gets or sets the zero-based frame, ordered left-to-right then top-to-bottom. Display clamps to the last full tile.</summary>
            [TypeOProperty("Zero-based sprite-sheet frame, ordered left-to-right then top-to-bottom. Display clamps to the last full tile.", Group = "Tiling")]
            public int CurrentFrame
            {
                get => _currentFrame;
                set
                {
                    ArgumentOutOfRangeException.ThrowIfNegative(value);
                    _currentFrame = value;
                }
            }

            /// <summary>
            /// Gets or sets the color associated with the object.
            /// </summary>
            [TypeOProperty("Gets or sets the color associated with the object.", null, Group = "Rendering")]
            public Color Color { get; set; }

            /// <summary>
            /// Gets or sets how the color is blended with the texture.
            /// </summary>
            [TypeOProperty("Gets or sets how the color is blended with the texture. Default and Normal tint the texture with the color.", Group = "Rendering")]
            public PolygonColorBlend Blend { get; set; } = PolygonColorBlend.Normal;

            /// <summary>
            /// Gets or sets the flipped state of the object.
            /// </summary>
            [TypeOProperty("Gets or sets the flipped state of the object.", Group = "Rendering")]
            public Flipped Flipped { get; set; }

            /// <summary>
            /// Gets or sets the display area. Zero uses the selected tile's natural size, or the full texture when slicing is disabled.
            /// </summary>
            public override Vec2 Size 
            { 
                get { return base.Size == Vec2.Zero ? (GetTextureRegion()?.Size ?? (Texture?.Size ?? Vec2.Zero)) : base.Size; }
                set { base.Size = value; }
            }

            /// <summary>
            /// Gets or sets how the texture is rendered within the Size bounds. Auto uses the tile's natural size, or the full texture when slicing is disabled.
            /// </summary>
            [TypeOProperty("Gets or sets how the texture is rendered within the Size bounds. Auto uses the tile's natural size, or the full texture when slicing is disabled.", Group = "Rendering")]
            public SizeMode SizeMode { get; set; }

            /// <summary>
            /// Represents a drawable texture with properties for scaling, rotation, color, and flipping.
            /// </summary>
            /// <remarks>This constructor initializes the drawable texture with default values from the base Drawable2d class,
            /// plus color set to white and flipping set to None.</remarks>
            public DrawableTexture() : base()
            {
                Color = Color.White;
                Flipped = Flipped.None;
                SizeMode = SizeMode.Clip;
            }

            /// <inheritdoc/>
            public override CollisionShape GetCollisionShape()
            {
                if (Texture == null || Collision == null || HasSingularCollisionTransform())
                    return CollisionShape.Empty;
                if (TileWidth > 0 && TileHeight > 0 &&
                    (Texture.Size.X / TileWidth == 0 || Texture.Size.Y / TileHeight == 0))
                    return CollisionShape.Empty;

                var region = GetTextureRegion();
                var textureSize = region?.Size ?? Texture.Size;
                var width = (int)textureSize.X;
                var height = (int)textureSize.Y;
                if (width <= 0 || height <= 0)
                    return CollisionShape.Empty;

                var displaySize = Size;
                var isStretch = SizeMode == SizeMode.Stretch && displaySize != Vec2.Zero;
                var isClip = SizeMode == SizeMode.Clip && displaySize != Vec2.Zero;
                if (isClip && (displaySize.X <= 0 || displaySize.Y <= 0))
                    return CollisionShape.Empty;
                var renderedSize = isStretch || isClip ? displaySize : textureSize;
                var pixelScale = isStretch
                    ? new Vec2(displaySize.X / width, displaySize.Y / height)
                    : Vec2.One;
                var visibleWidth = isClip ? Math.Min(Math.Abs(displaySize.X), width) : width;
                var visibleHeight = isClip ? Math.Min(Math.Abs(displaySize.Y), height) : height;
                if (visibleWidth <= 0 || visibleHeight <= 0)
                    return CollisionShape.Empty;

                var pixels = new byte[checked(width * height)];
                var sourceX = (int)(region?.Pos.X ?? 0);
                var sourceY = (int)(region?.Pos.Y ?? 0);
                for (var y = 0; y < height; y++)
                {
                    for (var x = 0; x < width; x++)
                    {
                        var textureX = sourceX + (Flipped is Flipped.Horizontal or Flipped.Both ? width - 1 - x : x);
                        var textureY = sourceY + (Flipped is Flipped.Vertical or Flipped.Both ? height - 1 - y : y);
                        pixels[y * width + x] = Texture.PixelAt(textureX, textureY).A == 0 ? (byte)0 : (byte)1;
                    }
                }

                var correction = (Size - renderedSize) * Origin;
                var origin = LocalToWorld(correction);
                var xAxis = LocalToWorld(correction + new Vec2(pixelScale.X, 0)) - origin;
                var yAxis = LocalToWorld(correction + new Vec2(0, pixelScale.Y)) - origin;
                return Collision.PixelMask(width, height, visibleWidth, visibleHeight, pixels, origin, xAxis, yAxis);
            }

            /// <summary>
            /// Performs initialization tasks required for the component.
            /// </summary>
            /// <remarks>This method is called to set up the component before it is used. Override
            /// this method to include any custom initialization logic specific to the derived class. Ensure that any
            /// required resources are properly initialized within this method.</remarks>
            protected override void Initialize() { }

            /// <summary>
            /// Releases resources or performs cleanup operations specific to the derived class.
            /// </summary>
            /// <remarks>This method is called to allow the derived class to release unmanaged
            /// resources, reset state, or perform other cleanup tasks. Override this method to implement custom
            /// cleanup logic.</remarks>
            protected override void Cleanup()
            {
                //Texture?.Cleanup();
            }

            internal Rectangle? GetTextureRegion()
            {
                if (Texture == null || TileWidth == 0 || TileHeight == 0) return null;

                var columns = Texture.Size.X / TileWidth;
                var rows = Texture.Size.Y / TileHeight;
                if (columns == 0 || rows == 0)
                    throw new InvalidOperationException($"Tile size {TileWidth}x{TileHeight} does not fit texture size {Texture.Size.X}x{Texture.Size.Y}.");

                var frame = Math.Min((long)CurrentFrame, (long)columns * rows - 1);
                return new Rectangle(frame % columns * TileWidth, frame / columns * TileHeight, TileWidth, TileHeight);
            }

            /// <summary>
            /// Draws the current entity on the specified canvas using the configured texture, position, scale,
            /// rotation, color, and other properties.
            /// </summary>
            /// <remarks>This method renders the entity's texture on the provided canvas, applying
            /// transformations such as scaling, rotation, flipping, and origin offset. If the <see cref="Texture"/> property is
            /// <see langword="null"/>, the method does not perform any drawing.</remarks>
            /// <param name="canvas">The canvas on which the entity will be drawn. Cannot be <see langword="null"/>.</param>
            public override void Draw(ICanvas canvas)
            {
                if (Texture == null) return;

                var textureRegion = GetTextureRegion();
                var textureSize = textureRegion?.Size ?? Texture.Size;
                var displaySize = Size;
                var drawScale = Scale;
                var actualSize = textureSize * drawScale;

                if (SizeMode == SizeMode.Stretch && displaySize != Vec2.Zero)
                {
                    var stretchScale = displaySize / textureSize;
                    drawScale = stretchScale * Scale;
                    actualSize = displaySize * Scale;
                }

                var originSize = SizeMode == SizeMode.Clip && displaySize != Vec2.Zero
                    ? displaySize * drawScale
                    : actualSize;
                var originOffset = originSize * Origin;

                // When SizeMode is Clip and Size is set, use the bounding box as the clipping region
                Rectangle? sourceRect = null;
                if (SizeMode == SizeMode.Clip && displaySize != Vec2.Zero)
                {
                    sourceRect = new Rectangle(Position - originOffset, displaySize * drawScale);
                }

                canvas.DrawImage(
                    Texture,
                    Position - originOffset,
                    scale: drawScale,
                    rotation: Rotation,
                    origin: originOffset,
                    color: Color,
                    flipped: Flipped,
                    source: sourceRect,
                    anchor: Parent as Entity2d,
                    blendMode: (int)Blend,
                    textureRegion: textureRegion
                );
            }
        }
    }
}
