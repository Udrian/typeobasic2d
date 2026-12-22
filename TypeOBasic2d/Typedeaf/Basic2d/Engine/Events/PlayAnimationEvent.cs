using TypeOEngine.Typedeaf.Core.Engine.Events;
using TypeOEngine.Typedeaf.Core.Attributes;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Engine.Events;

/// <summary>Starts an animation with playback settings independent of its saved clip.</summary>
public sealed class PlayAnimationEvent : TypeOEvent
{
    /// <summary>Gets or sets the layer names to play, including disabled layers. Empty preserves the saved setup.</summary>
    [TypeOProperty("Layer names to include. Empty preserves the saved enabled/disabled setup.", Group = "Playback")]
    public List<string> Layers { get; set; } = new();
    /// <summary>Gets or sets the first frame to play, defaulting to zero.</summary>
    [TypeOProperty("Frame to start playing from.", 0, Group = "Playback")]
    public int StartFrame { get; set; }
    /// <summary>Gets or sets whether this playback loops, defaulting to false.</summary>
    [TypeOProperty("Loop this playback.", false, Group = "Playback")]
    public bool Loop { get; set; }
}
