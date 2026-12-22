using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Entities;

namespace TypeOEngine.Typedeaf.TypeOBasic2d
{
    namespace Entities.Drawables
    {
        /// <summary>
        /// Represents an option for configuring a <see cref="DrawableTexture"/> object, including its associated texture.
        /// </summary>
        /// <remarks>This class provides a way to specify a <see cref="Texture"/> that can be applied to
        /// a <see cref="DrawableTexture"/> during its creation. It extends the functionality of
        /// <see cref="Drawable2dOption{T}"/> to include texture-specific configuration.</remarks>
        public class DrawableTextureOption : Drawable2dOption<DrawableTexture>
        {
            /// <summary>
            /// Gets or sets the texture associated with the object.
            /// </summary>
            public Texture Texture { get; set; }

            /// <summary>Gets or sets the sprite-sheet tile width in pixels. Zero disables slicing.</summary>
            public int? TileWidth { get; set; }

            /// <summary>Gets or sets the sprite-sheet tile height in pixels. Zero disables slicing.</summary>
            public int? TileHeight { get; set; }

            /// <summary>Gets or sets the zero-based sprite-sheet frame.</summary>
            public int? CurrentFrame { get; set; }

            /// <summary>
            /// Gets or sets the size of the texture display area.
            /// </summary>
            public Vec2? Size { get; set; }

            /// <summary>
            /// Gets or sets how the texture is rendered within the Size bounds.
            /// </summary>
            public SizeMode? SizeMode { get; set; }

            /// <summary>
            /// Gets or sets how the texture is flipped.
            /// </summary>
            public Flipped? Flipped { get; set; }

            /// <summary>
            /// Creates and initializes a <see cref="DrawableTexture"/> object.
            /// </summary>
            /// <remarks>If the <see cref="Texture"/> property is not <see langword="null"/>, it will
            /// be assigned to the <paramref name="obj"/> instance. Tiling, frame, Size, SizeMode, and Flipped options are also applied if provided.</remarks>
            /// <param name="obj">The <see cref="DrawableTexture"/> instance to be initialized.</param>
            /// <returns><see langword="true"/> if the object was successfully created and initialized; otherwise,
            /// <see langword="false"/>.</returns>
            public override bool Create(DrawableTexture obj)
            {
                if(!base.Create(obj)) return false;

                if(Texture != null)
                    obj.Texture = Texture;
                if(TileWidth.HasValue)
                    obj.TileWidth = TileWidth.Value;
                if(TileHeight.HasValue)
                    obj.TileHeight = TileHeight.Value;
                if(CurrentFrame.HasValue)
                    obj.CurrentFrame = CurrentFrame.Value;
                if(Size.HasValue)
                    obj.Size = Size.Value;
                if(SizeMode.HasValue)
                    obj.SizeMode = SizeMode.Value;
                if(Flipped.HasValue)
                    obj.Flipped = Flipped.Value;

                return true;
            }
        }
    }
}
