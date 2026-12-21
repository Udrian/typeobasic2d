using System.Reflection;
using System.Text.Json;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Engine.Interfaces;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Entities.Interfaces;
using TypeOEngine.Typedeaf.Core.Interfaces;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Entities;

/// <summary>Plays layered frame-based poses of direct child objects.</summary>
public class AnimationEntity : Entity2d, IUpdatable, IAnimationPlayer
{
    private sealed record Pose(int Frame, bool Interpolate, object Value);
    private sealed record Track(TypeOObject Target, PropertyInfo Property, Pose[] Poses);
    private sealed record Layer(bool Disabled, bool Blend, double Weight, Track[] Tracks);
    [TypeOInject]
    private Context AnimationContext { get; set; }
    private AnimationClip _clip = new();
    private Layer[] _layers = Array.Empty<Layer>();
    private Dictionary<(TypeOObject Target, PropertyInfo Property), object> _baseValues = new();
    private double _position;
    private bool _preview;
    private bool _prepared;
    private bool _started;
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
            _clip = value.Copy();
            _position = Math.Min(_position, _clip.EndFrame);
            _prepared = false;
            TryPrepareAnimation();
        }
    }

    /// <summary>Gets or sets whether runtime playback starts automatically.</summary>
    [TypeOProperty("Start animation playback automatically.", true, Group = "Animation")]
    public bool AutoPlay { get; set; } = true;
    /// <summary>Gets or sets whether runtime updates are paused.</summary>
    public bool Pause { get; set; }
    /// <summary>Gets whether the animation is playing.</summary>
    public bool IsPlaying { get; private set; }
    /// <summary>Gets the current whole-frame position.</summary>
    public int CurrentFrame => (int)_position;

    /// <inheritdoc/>
    protected override void Initialize()
    {
        base.Initialize();
        IsPlaying = AutoPlay;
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
            layers.Add(new Layer(layer.Disabled, layer.Blend, layer.Weight, tracks.ToArray()));
        }
        foreach (var entry in _baseValues.Where(entry => !baseValues.ContainsKey(entry.Key)))
            if (entry.Key.Target.Initialized) entry.Key.Property.SetValue(entry.Key.Target, entry.Value);
        _baseValues = baseValues;
        _layers = layers.ToArray();
        _prepared = true;
        if (!_started)
        {
            IsPlaying = AutoPlay;
            _started = true;
        }
        ApplyFrame();
    }

    /// <summary>Seeks to a whole frame and applies its pose. PrepareAnimation must have been called first.</summary>
    public void Seek(int frame)
    {
        _position = Math.Clamp(frame, 0, Clip.EndFrame);
        ApplyFrame();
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
        if (CurrentFrame == Clip.EndFrame) Seek(0);
        IsPlaying = true;
    }

    /// <summary>Stops playback without resetting time.</summary>
    public void Stop() => IsPlaying = false;

    /// <inheritdoc/>
    public virtual void Update(double dt)
    {
        if (!double.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (Pause || !IsPlaying || _preview || !_prepared) return;
        _position += dt * Clip.FramesPerSecond;
        if (Clip.Loop) _position %= Clip.EndFrame + 1;
        else if (_position >= Clip.EndFrame)
        {
            _position = Clip.EndFrame;
            IsPlaying = false;
        }
        ApplyFrame();
    }

    private void RestoreBaseValues()
    {
        foreach (var entry in _baseValues)
            if (entry.Key.Target.Initialized) entry.Key.Property.SetValue(entry.Key.Target, entry.Value);
        _baseValues.Clear();
    }

    private void ApplyFrame()
    {
        if (!_prepared) return;
        var values = new Dictionary<(TypeOObject Target, PropertyInfo Property), object>(_baseValues);
        var applied = new HashSet<(TypeOObject Target, PropertyInfo Property)>();
        foreach (var layer in _layers)
        {
            if (layer.Disabled) continue;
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
