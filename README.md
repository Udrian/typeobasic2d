# typeobasic2d

## 2D collision geometry

`Basic2dModule` registers the `Collision2d` service in
`TypeOEngine.Typedeaf.TypeOBasic2d.Collision`. Inject it into a `TypeOObject` to
create points, finite lines, circles, triangles, axis-aligned boxes or simple
(including concave) polygons and test them in world coordinates. Shapes are
closed: touching counts as an intersection.

```csharp
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

[TypeOInject]
private Collision2d Collision { get; set; }

// Use after the owning TypeOObject has been initialized:
var circle = Collision.Circle(new Vec2(10, 10), 5);
var line = Collision.Line(new Vec2(0, 10), new Vec2(20, 10));
var result = Collision.FindIntersection(circle, line);
// result.Intersects is true; result.Points contains the boundary crossings.
```

For initialized `Drawable2d` objects, use `Collision.Intersects(first, second)`
or `Collision.FindIntersection(first, second)` directly. Pass a world-space
`Vec2` instead of the second drawable to test a point. Each query obtains fresh
shape snapshots; callers are responsible for converting screen positions to
world coordinates.

For initialized `Entity2d` objects, `Collision.Intersects(first, second)` checks
their direct `Drawable2d` children. `Collision.FindIntersections(first, second)`
returns each intersecting drawable pair and that pair's `CollisionResult`.
Nested entities are not traversed. A self-query checks each distinct drawable
pair once and excludes self-pairs.
Pass an entity and a world-space `Vec2` to `Collision.Intersects` or
`Collision.FindIntersections` to query its direct drawables against a point;
each hit identifies the drawable and its `CollisionResult`. Convert mouse screen
coordinates to world coordinates in the caller before passing the point.

`Intersects` also reports containment, which can have no boundary crossings.
`Segments` contains shared straight boundary portions, and
`CoincidentBoundaries` indicates nonzero circles with exactly matching centers and radii;
distinct concentric or contained circles have no boundary crossings. Points are
deduplicated using a `1e-8` world-unit tolerance. Lines with equal endpoints and
circles with zero radius act as points. Segment queries also count separations
within this tolerance: returned points may represent near contact, and parallel
overlaps may be projected onto one segment rather than exactly shared.
Shape factories return `CollisionShape.Empty` and log a warning through the
owning context for invalid inputs. Null intersection arguments also log a warning
and return a non-intersecting result. Polygon vertices must be finite, distinct,
non-self-intersecting and enclose a nonzero area.
`Drawable2d.GetCollisionShape()` is virtual and returns a snapshot
in world coordinates. Its default implementation returns `CollisionShape.Empty`,
which never intersects. Rectangle, triangle, polygon and circle drawables
override it with their transformed solid geometry, regardless of `Filled`,
visibility or parent clipping. A texture drawable uses the alpha channel of its
current texture pixels, preserving transparent holes and disconnected opaque
regions. Pixels with nonzero alpha count as solid; tint/color alpha is not applied
to the collision mask. The current sprite-sheet tile and horizontal/vertical
flipping are honored. `Clip` mode clips the mask to the visible size,
`Stretch` maps its pixels to the stretched size, and `None`/`Auto` use the
texture's natural size. Texture pixel edges are transformed with the drawable and
its parents. A circle drawable uses the renderer's inscribed
64-sided polygon rather than an analytic circle; non-uniform parent transforms
therefore produce a transformed polygon approximating an ellipse. These
drawables require a context with `Basic2dModule` loaded for service injection
during initialization. Zero-area geometry returns an empty shape; malformed
polygon geometry returns an empty shape and logs a warning. Call the method
again after transforms or points change. Entity queries inspect only direct
drawables. Mouse queries accept world coordinates; convert screen coordinates in
the caller. Texture collision queries read the current texture pixels when each
shape snapshot is created. Intersection points are the crossings of opaque-region
boundaries; fully contained shapes can intersect without boundary crossings.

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

### Import an Aseprite animation

Right-click in the **Component Browser** or **Component Explorer** and choose
**Import Aseprite animation...** (also available in the command palette). Select
the exported JSON file and sprite-sheet image, a component name prefix and
namespace, then choose either:

- **One AnimationEntity component per tag**, with its own texture drawable,
  duration and loop setting.
- **One AnimationEntity with a layer and drawable per tag**. Only the first new
  layer is enabled initially; select other layers through the Timeline or Graph.
  Layers share the longest tag duration and one loop setting, initially taken
  from the first tag. Shorter tags hold their final pose.

Review the generated components before choosing **Import and save**. Cancel
does not create components or copy images. Both JSON hash and array exports are
accepted in export order. Untagged sheets become one animation. Forward, reverse
and both ping-pong directions are supported. Finite tag repeats are expanded;
absent/zero repeats loop. Millisecond durations use an exact timeline rate when
possible (up to 240 FPS), otherwise cumulative boundaries are rounded to the
nearest frame. Durations too short or long for the timeline are rejected.

Packed, trimmed and rotated sprites are expanded into uniform tiles, padded to
the largest original source size. The normalized PNG is stored in project
content under **Aseprite**, alongside an unchanged copy of the supplied JSON;
original files are untouched. Generated folders, PNGs, source JSON copies
and import-mapping JSON files use the namespace and component prefix, for example
**Aseprite/Game_Animations_Donut/Game_Animations_Donut.png** and
**TypeO/editor/aseprite/Game_Animations_Donut.json**. Numeric suffixes distinguish
imports with the same name and retain a separate PNG/JSON pair for each reimport.
The source JSON keeps its original atlas coordinates; it is not rewritten for
the normalized PNG.
Imports are limited to 4096-pixel tiles, a 16384-pixel sheet height and 16 megapixels.

To reimport, select the saved import in the wizard and choose the updated source
files. Import mappings are stored under **TypeO/editor/aseprite**; keep these
files with the project. Existing component names, drawable IDs, transforms,
graphs, layer display/blend settings, unrelated children and layers are
preserved. Imported sprite keys, texture paths and tile settings are replaced.
Locked imported keys prevent updating. Move custom animation tracks to a
separate layer before updating an imported layer. Removed or renamed tags are
retained rather than deleted, and new tags are added. Keep imported layer names
and drawable IDs intact so they can be matched on subsequent imports.

An existing import retains its layout and component naming; create a new import
to choose a different layout. Previous generated PNGs and source JSON copies are
kept because existing component instances may still reference the images.
Older ID-named imports are still recognized. Their mapping JSON adopts a readable
name on reimport; previously generated images remain at their original paths.

## Animation entity

Create an entity type based on **AnimationEntity**, which inherits **Entity2d**.
Add the drawables to animate as its children, then select the entity or a drawable
child and open **View > Panels > Timeline**. Assign drawable layers and record
frame poses, optionally interpolating toward the next pose.

The entity provides normal Entity2d transforms; its drawable children use the
normal scene draw stack. Children must belong to at least one enabled Timeline
layer to render; unassigned children and descendants of disabled animation
branches are hidden. Layer visibility does not overwrite **Hidden**, and drawable
**DrawOrder** still controls stacking.
Select a Timeline layer and choose **Set active**, or right-click it and choose
**Set active layer**, to disable all other layers and enable that one.
Selection alone does not change visibility. The same action is available on an
AnimationEntity in the Component Explorer under **Set active layer > layer name**.
Both actions save the Clip change and support undo/redo.
Animation data is saved in **Clip** with undo/redo and generated runtime playback.
See the [Timeline workflow](../typeocore/README.md#editor-timeline) for details.

### Animation Graph events

AnimationEntity exposes **Play**, **Stop**, and **Seek** inputs in the Graph panel,
alongside the existing **Pause** and **Unpause** inputs.
Connect **Global > GameStarted** (or another event) to **Play**, then click the
diamond payload connector on that connection to configure its playback values.
Edit the payload directly and press **Apply**. The popup uses the normal
property editors; **Layers** offers searchable names from the receiving
AnimationEntity's clip, including disabled layers. Select or autocomplete a name
and press **+** (or Enter) to add it; use **X** to remove a selected layer.
Duplicate selections are prevented. An empty selection uses the clip's saved
enabled/disabled setup. Values are saved per connection
and support undo/redo. **Reset to defaults** restores the payload defaults.
Each trigger creates the graph-configured payload independently of the incoming
event's values; connections without saved values use the payload defaults.

**Play** accepts `PlayAnimationEvent` from
`TypeOEngine.Typedeaf.TypeOBasic2d.Engine.Events`:

- `Layers`: a string list of exact, case-sensitive layer names. Empty plays the
  saved enabled/disabled setup. Otherwise only named layers play, including
  layers disabled in the Timeline; matching duplicate names selects all of them.
- `StartFrame`: the starting frame, default **0**, within the clip's frame range.
- `Loop`: whether this playback loops, default **false**, independent of Clip.Loop.

Playback overrides do not modify the saved clip. Invalid layer names or start
frames reject the request without changing playback. Replacing the clip clears
the overrides. The existing Pause state is respected until Unpause is received.
Stop retains the current pose and frame. Seek accepts `AnimationFrameEvent.Frame`
and clamps to the clip range without starting or stopping playback.

Outputs are **OnAnimationStart**, **OnAnimationStop**, **OnAnimationPause**,
**OnAnimationResume**, **OnAnimationLoop**, and **OnAnimationComplete**. All carry
`AnimationFrameEvent`, with the current `Frame` and the animation as `Sender`.
Stop fires for an explicit stop; Complete fires instead for natural non-looping
completion. Loop fires once per update that wraps, reporting the resulting frame.
Automatic playback emits Start on its first runtime update, after Graph
subscriptions are connected. Timeline preview uses the saved layers and does not
emit playback lifecycle events.
When **Play.Layers** overrides the saved enabled layers, the same override
controls which children are visible; Timeline preview still uses the saved setup.