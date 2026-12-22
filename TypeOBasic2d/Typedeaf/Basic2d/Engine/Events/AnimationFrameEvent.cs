using TypeOEngine.Typedeaf.Core.Engine.Events;
using TypeOEngine.Typedeaf.Core.Attributes;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Engine.Events;

/// <summary>Identifies an animation frame for seeking or a playback lifecycle notification.</summary>
public sealed class AnimationFrameEvent : TypeOEvent
{
    /// <summary>Gets or sets the whole-frame position.</summary>
    [TypeOProperty("Frame to seek to.", 0)]
    public int Frame { get; set; }
}
