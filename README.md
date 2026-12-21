# typeobasic2d

## Animation entity

Create an entity type based on **AnimationEntity**, which inherits **Entity2d**.
Add the drawables to animate as its children, then select the entity or a drawable
child and open **View > Panels > Timeline**. Assign drawable layers and record
frame poses, optionally interpolating toward the next pose.

The entity provides normal Entity2d transforms; its drawable children use the
normal scene draw stack. Timeline layers control their visibility and order.
Animation data is saved in **Clip** with undo/redo and generated runtime playback.
See the [Timeline workflow](../typeocore/README.md#editor-timeline) for details.