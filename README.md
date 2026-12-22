# typeobasic2d

## Texture sprite sheets

On **DrawableTexture**, set **TileWidth** and **TileHeight** in the **Tiling**
property group to the tile dimensions in pixels. **CurrentFrame** selects a tile:
frame 0 is the top-left tile, followed by tiles left-to-right, then top-to-bottom.
Only complete tiles are used; frame numbers past the end display the last tile.
Tile dimensions and frame numbers must be nonnegative, and an enabled tile must
fit inside the texture.

Leaving either tile dimension at 0 preserves full-texture rendering. With slicing
enabled, the natural display size is one tile; explicit **Size**, **SizeMode**,
origin, scale, rotation, flipping, and color blending still apply. The three
properties can be edited in the Properties panel or keyframed in the Timeline.
They are also available through **DrawableTextureOption** when creating drawables.

### Generate a tile animation

Add a **DrawableTexture** child to a Timeline layer, then right-click it under
**Layer children** and select **Generate tile animation...**. Set the tile width
and height, zero-based starting tile, number of frames, and tile FPS. The dialog
loops a live preview without changing the animation until **Confirm** is pressed.

The sequence starts at the timeline playhead. The timeline's FPS is preserved;
tile FPS cannot exceed it, and timing is quantized to whole timeline frames.
Confirm merges the tile dimensions and frame values into unlocked poses as one
undoable edit, automatically selecting those properties and extending the end
frame if necessary. Other children, unrelated values, and existing interpolation
are preserved; hold keys are added when needed for stepped sprite playback.
A locked key anywhere in the generated range prevents the operation without
changing anything. **Cancel** leaves the animation unchanged.

## Animation entity

Create an entity type based on **AnimationEntity**, which inherits **Entity2d**.
Add the drawables to animate as its children, then select the entity or a drawable
child and open **View > Panels > Timeline**. Assign drawable layers and record
frame poses, optionally interpolating toward the next pose.

The entity provides normal Entity2d transforms; its drawable children use the
normal scene draw stack. Timeline layers control their visibility and order.
Animation data is saved in **Clip** with undo/redo and generated runtime playback.
See the [Timeline workflow](../typeocore/README.md#editor-timeline) for details.