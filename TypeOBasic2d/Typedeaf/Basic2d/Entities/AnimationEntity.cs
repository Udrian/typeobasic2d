using System.Reflection;
using System.Text.Json;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Engine.Events;
using TypeOEngine.Typedeaf.Core.Engine.Interfaces;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Entities.Interfaces;
using TypeOEngine.Typedeaf.Core.Interfaces;
using TypeOEngine.Typedeaf.TypeOBasic2d.Engine.Events;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Entities;

/// <summary>Plays layered frame-based poses of direct child objects.</summary>
public class AnimationEntity : Entity2d, IUpdatable, IAnimationPlayer
{
    private sealed record Pose(int Frame, bool Interpolate, object Value);
    private sealed record Track(TypeOObject Target, PropertyInfo Property, Pose[] Poses);
    private sealed record Layer(string Name, bool Disabled, bool Blend, double Weight, Track[] Tracks);
    [TypeOInject]
    private Context AnimationContext { get; set; }
    private AnimationClip _clip = new();
    private Layer[] _layers = Array.Empty<Layer>();
    private Dictionary<(TypeOObject Target, PropertyInfo Property), object> _baseValues = new();
    private double _position;
    private bool _preview;
    private bool _prepared;
    private bool _started;
    private bool _pause;
    private bool _startPending;
    private long PlaybackRevision;
    private HashSet<string> _includedLayers;
    private bool? _loopOverride;
    private readonly Dictionary<(Type Type, string Path), Content> _content = new();

    /// <summary>Gets or sets the saved animation; null resets it to an empty clip. Call PrepareAnimation after assigning it and creating children.</summary>
    [TypeOProperty("Drawable layers and poses edited in the Timeline panel.", Group = "Animation")]
    public AnimationClip Clip
    {
        get => _clip;
        set
        {
            value ??= new AnimationClip();
            value.Validate();
            PlaybackRevision++;
            _clip = value.Copy();
            _includedLayers = null;
            _loopOverride = null;
            _position = Math.Min(_position, _clip.EndFrame);
            _prepared = false;
            TryPrepareAnimation();
        }
    }

    /// <summary>Gets or sets whether runtime playback starts automatically.</summary>
    [TypeOProperty("Start animation playback automatically.", true, Group = "Animation")]
    public bool AutoPlay { get; set; } = true;
    /// <summary>Gets or sets whether runtime updates are paused.</summary>
    public bool Pause
    {
        get => _pause;
        set
        {
            if (_pause == value) return;
            PlaybackRevision++;
            _pause = value;
            if (IsPlaying) Emit(value ? OnAnimationPause : OnAnimationResume);
        }
    }
    /// <summary>Gets whether the animation is playing.</summary>
    public bool IsPlaying { get; private set; }
    /// <summary>Gets the current whole-frame position.</summary>
    public int CurrentFrame => (int)_position;

    /// <summary>Emitted after playback starts; automatic playback notifies on its first runtime update.</summary>
    [TypeOEvent]
    public EventSignal<AnimationFrameEvent> OnAnimationStart { get; private set; }
    /// <summary>Emitted when Stop ends active playback, retaining the current frame.</summary>
    [TypeOEvent]
    public EventSignal<AnimationFrameEvent> OnAnimationStop { get; private set; }
    /// <summary>Emitted when active playback is paused through the existing Pause property or input.</summary>
    [TypeOEvent]
    public EventSignal<AnimationFrameEvent> OnAnimationPause { get; private set; }
    /// <summary>Emitted when paused playback is unpaused.</summary>
    [TypeOEvent]
    public EventSignal<AnimationFrameEvent> OnAnimationResume { get; private set; }
    /// <summary>Emitted after a runtime update wraps playback, reporting the resulting frame.</summary>
    [TypeOEvent]
    public EventSignal<AnimationFrameEvent> OnAnimationLoop { get; private set; }
    /// <summary>Emitted when non-looping playback reaches its final frame, rather than when explicitly stopped.</summary>
    [TypeOEvent]
    public EventSignal<AnimationFrameEvent> OnAnimationComplete { get; private set; }

    /// <inheritdoc/>
    protected override void Initialize()
    {
        base.Initialize();
        IsPlaying = AutoPlay;
        _startPending = IsPlaying;
    }

    /// <inheritdoc/>
    protected override void Cleanup()
    {
        RestoreBaseValues();
        foreach (var content in _content.Values)
            ContentLoader.UnloadContent(content);
        _content.Clear();
        _layers = Array.Empty<Layer>();
        _prepared = false;
        IsPlaying = false;
        _startPending = false;
        _includedLayers = null;
        _loopOverride = null;
        base.Cleanup();
    }

    private void TryPrepareAnimation()
    {
        if (Drawables != null && Clip.Layers.SelectMany(layer => layer.Targets)
            .All(target => Children().Any(child => child.ID == target.TargetId)))
            PrepareAnimation();
    }

    private List<TypeOObject> Children() => AnimationContext.ListAllTypeOObjects()
        .Where(child => child is IHasParent parent && ReferenceEquals(parent.Parent, this)).ToList();

    /// <summary>Resolves children and preloads content on the initialization/render thread, never the update worker.</summary>
    public void PrepareAnimation()
    {
        Clip.Validate();
        if (Drawables == null) throw new InvalidOperationException("Initialize AnimationEntity before preparing its animation.");
        var children = Children().ToDictionary(child => child.ID, StringComparer.Ordinal);
        var layers = new List<Layer>();
        var baseValues = new Dictionary<(TypeOObject Target, PropertyInfo Property), object>();
        foreach (var layer in Clip.Layers)
        {
            var tracks = new List<Track>();
            foreach (var target in layer.Targets)
            {
                if (!children.TryGetValue(target.TargetId, out var child))
                    throw new InvalidOperationException($"Animation layer '{layer.Name}' references missing child '{target.TargetId}'.");
                foreach (var name in target.Properties)
                {
                    var property = child.GetType().GetProperty(name);
                    if (property?.SetMethod?.IsPublic != true || property.GetIndexParameters().Length != 0
                        || TypeOPropertyAttribute.Find(property) == null
                        || name is nameof(ID) or nameof(Name) or nameof(Clip))
                        throw new InvalidOperationException($"Property '{name}' is not animatable on '{child.GetType().FullName}'.");
                    var poses = new List<Pose>();
                    foreach (var frame in layer.Keyframes.OrderBy(frame => frame.Frame))
                    {
                        if (frame.TargetValues.TryGetValue(target.TargetId, out var values) && values.TryGetValue(name, out var value))
                            poses.Add(new Pose(frame.Frame, frame.Interpolate, ReadValue(property.PropertyType, value)));
                    }
                    if (poses.Count == 0) continue;
                    var key = (child, property);
                    if (!baseValues.ContainsKey(key))
                        baseValues.Add(key, _baseValues.TryGetValue(key, out var original) ? original : property.GetValue(child));
                    tracks.Add(new Track(child, property, poses.ToArray()));
                }
            }
            layers.Add(new Layer(layer.Name, layer.Disabled, layer.Blend, layer.Weight, tracks.ToArray()));
        }
        foreach (var entry in _baseValues.Where(entry => !baseValues.ContainsKey(entry.Key)))
            if (entry.Key.Target.Initialized) entry.Key.Property.SetValue(entry.Key.Target, entry.Value);
        _baseValues = baseValues;
        _layers = layers.ToArray();
        _prepared = true;
        if (!_started)
        {
            IsPlaying = AutoPlay;
            _startPending = IsPlaying;
            _started = true;
        }
        ApplyFrame();
    }

    /// <summary>Seeks to a whole frame and applies its pose. PrepareAnimation must have been called first.</summary>
    public void Seek(int frame)
    {
        PlaybackRevision++;
        _position = Math.Clamp(frame, 0, Clip.EndFrame);
        ApplyFrame();
    }

    /// <summary>Graph input that seeks without starting or stopping playback; out-of-range frames are clamped.</summary>
    [TypeOEventHandler("Seek")]
    public void SeekAnimation(AnimationFrameEvent evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        Seek(evt.Frame);
    }

    /// <summary>Places the animation under editor time control, or releases it without changing runtime settings.</summary>
    public void SetPreviewFrame(int? frame)
    {
        _preview = frame.HasValue;
        if (frame.HasValue)
        {
            if (!_prepared) PrepareAnimation();
            Seek(frame.Value);
        }
        else ApplyFrame();
    }

    /// <inheritdoc/>
    public void SetPreviewBaseValue(TypeOObject child, string propertyName, object value)
    {
        var key = _baseValues.Keys.FirstOrDefault(key => ReferenceEquals(key.Target, child) && key.Property.Name == propertyName);
        if (key.Target != null)
            _baseValues[key] = value;
    }

    /// <summary>Starts playback, restarting at zero if at the end.</summary>
    public void Play()
    {
        var start = !IsPlaying || _startPending;
        if (CurrentFrame == Clip.EndFrame)
        {
            _position = 0;
            start = true;
        }
        if (start) StartPlayback();
    }

    /// <summary>Graph input that starts a new playback without modifying the saved clip.</summary>
    [TypeOEventHandler("Play")]
    public void PlayAnimation(PlayAnimationEvent evt)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ArgumentNullException.ThrowIfNull(evt.Layers);
        if (evt.StartFrame < 0 || evt.StartFrame > Clip.EndFrame)
            throw new ArgumentOutOfRangeException(nameof(evt), $"Start frame must be from 0 to {Clip.EndFrame}.");
        var included = evt.Layers.Count == 0 ? null : new HashSet<string>(evt.Layers, StringComparer.Ordinal);
        if (included != null && included.Any(name => string.IsNullOrWhiteSpace(name)
            || !Clip.Layers.Any(layer => layer.Name == name)))
            throw new ArgumentException("Every selected animation layer must match a saved layer name.", nameof(evt));
        _includedLayers = included;
        _loopOverride = evt.Loop;
        _position = evt.StartFrame;
        StartPlayback();
    }

    private void StartPlayback()
    {
        var revision = ++PlaybackRevision;
        _started = true;
        IsPlaying = true;
        _startPending = !_prepared;
        ApplyFrame();
        if (!_startPending)
        {
            Emit(OnAnimationStart);
            if (PlaybackRevision == revision && IsPlaying && !Pause && !_preview && Initialized)
                EmitMarkers(Clip.EventsAt(CurrentFrame, layer => IsLayerEnabled(layer.Name, layer.Disabled)));
        }
    }

    /// <summary>Stops playback without resetting time.</summary>
    [TypeOEventHandler]
    public void Stop()
    {
        _started = true;
        if (!IsPlaying) return;
        PlaybackRevision++;
        IsPlaying = false;
        _startPending = false;
        Emit(OnAnimationStop);
    }

    private void Emit(EventSignal<AnimationFrameEvent> signal)
    {
        if (Initialized && !_preview) signal.Emit(new AnimationFrameEvent { Frame = CurrentFrame });
    }

    private bool EmitMarkers(IEnumerable<AnimationEvent> markers, bool applyMarkerFrame = false)
    {
        var revision = PlaybackRevision;
        foreach (var marker in markers)
        {
            if (!Initialized) return false;
            if (applyMarkerFrame)
            {
                _position = marker.Frame;
                ApplyFrame();
            }
            Events.GetOrCreateLocalSignal<TypeOEvent>(marker.Name).Emit(new TypeOEvent());
            if (PlaybackRevision != revision || !IsPlaying || Pause || _preview || !Initialized) return false;
        }
        return true;
    }

    /// <inheritdoc/>
    public void EmitPreviewEvents(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (!_preview || !Initialized) return;
        foreach (var name in names)
            Events.GetOrCreateLocalSignal<TypeOEvent>(name).Emit(new TypeOEvent());
    }

    /// <inheritdoc/>
    public virtual void Update(double dt)
    {
        if (!double.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (Pause || !IsPlaying || _preview || !_prepared) return;
        if (_startPending)
        {
            _startPending = false;
            var revision = PlaybackRevision;
            Emit(OnAnimationStart);
            if (PlaybackRevision != revision || Pause || !IsPlaying || _preview || !_prepared || !Initialized) return;
            if (!EmitMarkers(Clip.EventsAt(CurrentFrame, layer => IsLayerEnabled(layer.Name, layer.Disabled)))) return;
        }
        var clip = Clip;
        var previous = _position;
        var distance = dt * Clip.FramesPerSecond;
        if (!double.IsFinite(distance) || !double.IsFinite(previous + distance))
            throw new ArgumentOutOfRangeException(nameof(dt));
        _position += distance;
        var loop = _loopOverride ?? Clip.Loop;
        var wrapped = loop && _position >= Clip.EndFrame + 1;
        var completed = !loop && _position >= Clip.EndFrame;
        if (loop) _position %= Clip.EndFrame + 1;
        else if (_position >= Clip.EndFrame)
        {
            _position = Clip.EndFrame;
        }
        var destination = _position;
        if (!EmitMarkers(clip.EventsCrossed(previous, distance, loop, layer => IsLayerEnabled(layer.Name, layer.Disabled)), true)) return;
        if (Pause || !IsPlaying || _preview || !_prepared || !Initialized || !ReferenceEquals(clip, Clip)) return;
        _position = destination;
        ApplyFrame();
        if (completed) IsPlaying = false;
        if (wrapped) Emit(OnAnimationLoop);
        else if (completed) Emit(OnAnimationComplete);
    }

    private void RestoreBaseValues()
    {
        foreach (var entry in _baseValues)
            if (entry.Key.Target.Initialized) entry.Key.Property.SetValue(entry.Key.Target, entry.Value);
        _baseValues.Clear();
    }

    /// <inheritdoc/>
    public bool IsChildVisible(TypeOObject child)
    {
        ArgumentNullException.ThrowIfNull(child);
        return Clip.Layers.Any(layer => IsLayerEnabled(layer.Name, layer.Disabled)
            && layer.Targets.Any(target => target.TargetId == child.ID));
    }

    private bool IsLayerEnabled(string name, bool disabled) =>
        (_preview || _includedLayers == null) ? !disabled : _includedLayers.Contains(name);

    private void ApplyFrame()
    {
        if (!_prepared) return;
        var values = new Dictionary<(TypeOObject Target, PropertyInfo Property), object>(_baseValues);
        var applied = new HashSet<(TypeOObject Target, PropertyInfo Property)>();
        foreach (var layer in _layers)
        {
            if (!IsLayerEnabled(layer.Name, layer.Disabled)) continue;
            foreach (var track in layer.Tracks)
            {
                if (!track.Target.Initialized) continue;
                var index = Array.FindLastIndex(track.Poses, pose => pose.Frame <= CurrentFrame);
                if (index < 0) continue;
                var pose = track.Poses[index];
                var next = index + 1 < track.Poses.Length ? track.Poses[index + 1] : null;
                var value = pose.Value;
                if (pose.Interpolate && next != null)
                    value = AnimationInterpolation.InterpolateValue(value, next.Value,
                        (CurrentFrame - pose.Frame) / (double)(next.Frame - pose.Frame));
                var key = (track.Target, track.Property);
                values[key] = layer.Blend && applied.Contains(key)
                    ? AnimationInterpolation.BlendValue(values[key], value, layer.Weight) : value;
                applied.Add(key);
            }
        }
        foreach (var entry in values)
            if (entry.Key.Target.Initialized) entry.Key.Property.SetValue(entry.Key.Target, entry.Value);
    }

    private object ReadValue(Type type, JsonElement value)
    {
        if (!typeof(Content).IsAssignableFrom(type))
            return value.Deserialize(type, AnimationClip.SerializationOptions);
        if (value.ValueKind == JsonValueKind.Null) return null;
        var path = value.GetString();
        if (string.IsNullOrWhiteSpace(path)) throw new InvalidOperationException("Animation content paths cannot be empty.");
        if (_content.TryGetValue((type, path), out var existing)) return existing;
        var method = typeof(ContentLoader).GetMethod(nameof(ContentLoader.LoadContent)).MakeGenericMethod(type);
        var content = (Content)method.Invoke(ContentLoader, new object[] { path })
            ?? throw new InvalidOperationException($"Could not load animation content '{path}'.");
        _content.Add((type, path), content);
        return content;
    }

}
