using System.Text.Json;
using TypeD.Helpers;
using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Interfaces;
using TypeD.Models.Providers.Interfaces;
using TypeDBasic2d.Models.Data;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeDBasic2d.Models;

internal sealed class AsepriteImportRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StorageName { get; set; }
    public string Prefix { get; set; }
    public string Namespace { get; set; }
    public bool Layers { get; set; }
    public string JsonPath { get; set; }
    public string ImagePath { get; set; }
    public List<AsepriteImportEntry> Entries { get; set; } = new();
    public override string ToString() => $"{Namespace}.{Prefix} ({(Layers ? "layers" : "components")})";
}

internal sealed class AsepriteImportEntry
{
    public string Tag { get; set; }
    public string Component { get; set; }
    public string ChildId { get; set; }
    public string Layer { get; set; }
}

internal sealed record AsepriteComponentPlan(string FullName, Component Existing, AnimationClip Clip,
    IReadOnlyList<(AsepriteImportEntry Entry, Component Child)> Sprites);

internal sealed class AsepriteImportPlan
{
    internal AsepriteImportRecord Record { get; init; }
    internal IReadOnlyList<AsepriteComponentPlan> Components { get; init; }
    internal string Summary { get; init; }
}

internal static class AsepriteImport
{
    private static readonly string[] SpriteProperties = { "Texture", "TileWidth", "TileHeight", "CurrentFrame" };

    internal static string RecordDirectory(Project project) => Path.Combine(project.ProjectTypeOPath, "editor", "aseprite");
    internal static string RecordPath(Project project, AsepriteImportRecord record)
    {
        if (!Guid.TryParseExact(record.Id, "N", out _))
            throw new InvalidDataException("Invalid Aseprite import identifier.");
        ValidateStorageName(record);
        return Path.Combine(RecordDirectory(project), (record.StorageName ?? record.Id) + ".json");
    }

    internal static AsepriteImportRecord ReadRecord(string path)
    {
        var record = JsonSerializer.Deserialize<AsepriteImportRecord>(File.ReadAllText(path))
            ?? throw new InvalidDataException($"Empty import record: {path}");
        if (!Guid.TryParseExact(record.Id, "N", out _) || record.Entries == null
            || record.Entries.Any(entry => entry == null || string.IsNullOrEmpty(entry.Tag)
                || string.IsNullOrEmpty(entry.Component) || string.IsNullOrEmpty(entry.ChildId) || string.IsNullOrEmpty(entry.Layer))
            || record.Entries.Select(entry => entry.Tag).Distinct(StringComparer.Ordinal).Count() != record.Entries.Count)
            throw new InvalidDataException($"Invalid Aseprite import record: {path}");
        ValidateStorageName(record);
        return record;
    }

    private static void ValidateStorageName(AsepriteImportRecord record)
    {
        if (record.StorageName != null && (string.IsNullOrWhiteSpace(record.StorageName)
            || CSharpIdentifier.Sanitize(record.StorageName) != record.StorageName))
            throw new InvalidDataException("Invalid Aseprite import storage name.");
    }

    internal static AsepriteImportPlan Prepare(Project project, IResourceModel resources, AsepriteSheet sheet,
        AsepriteImportRecord options, Func<string, Component> resolveOpen)
    {
        if (string.IsNullOrWhiteSpace(options.Prefix) || CSharpIdentifier.Sanitize(options.Prefix) != options.Prefix
            || string.IsNullOrWhiteSpace(options.Namespace)
            || options.Namespace.Split('.').Any(part => string.IsNullOrWhiteSpace(part) || CSharpIdentifier.Sanitize(part) != part))
            throw new InvalidDataException("Enter a valid C# name prefix and namespace.");
        RecordPath(project, options);
        var record = JsonSerializer.Deserialize<AsepriteImportRecord>(JsonSerializer.Serialize(options));
        var provider = resources.Get<IComponentProvider>();
        var existingNames = provider.ListAll(project).Select(component => component.FullName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plans = new List<AsepriteComponentPlan>();
        var suggestedFps = sheet.SuggestedFps();
        var groups = record.Layers
            ? new[] { sheet.Tags.AsEnumerable() }
            : sheet.Tags.Select(tag => new[] { tag }.AsEnumerable());
        foreach (var group in groups)
        {
            var tags = group.ToArray();
            var entries = tags.Select(tag => record.Entries.SingleOrDefault(entry => entry.Tag == tag.Name)).ToArray();
            var savedName = entries.FirstOrDefault(entry => entry != null)?.Component
                ?? (record.Layers ? record.Entries.FirstOrDefault()?.Component : null);
            var className = record.Layers ? record.Prefix : record.Prefix + "_" + CSharpIdentifier.Sanitize(tags[0].Name);
            var fullName = savedName ?? record.Namespace + "." + className;
            Component existing = null;
            if (savedName != null)
            {
                existing = resolveOpen(savedName) ?? provider.Load(project, savedName)
                    ?? throw new InvalidDataException($"Imported component '{savedName}' is missing. Restore it or create a new import.");
                if (existing.ReadOnly || existing.Removed || existing.ParentComponent != null
                    || !resources.Get<IComponentModel>().IsOfType(existing, typeof(AnimationEntity)))
                    throw new InvalidDataException($"Imported component '{savedName}' is not an editable AnimationEntity definition.");
            }
            else
            {
                var suffix = 2;
                while (existingNames.Contains(fullName))
                    fullName = record.Namespace + "." + className + "_" + suffix++;
                if (provider.Load(project, fullName) != null)
                    throw new InvalidDataException($"Component '{fullName}' already exists.");
                existingNames.Add(fullName);
            }
            var clipProperty = existing == null ? null : Editable(existing, "Clip");
            var clip = clipProperty?.Value switch
            {
                AnimationClip value => value.Copy(),
                null => new AnimationClip { FramesPerSecond = suggestedFps, EndFrame = 1 },
                _ => throw new InvalidDataException($"'{fullName}' has an invalid Clip value.")
            };
            if (existing == null) clip.Loop = tags[0].Loop;
            var sprites = new List<(AsepriteImportEntry, Component)>();
            var importedLayers = new HashSet<AnimationLayer>();
            var importedEnd = 1;
            for (var index = 0; index < tags.Length; index++)
            {
                var tag = tags[index];
                var entry = entries[index];
                Component child;
                AnimationLayer previous = null;
                if (entry != null)
                {
                    if (entry.Component != fullName)
                        throw new InvalidDataException("The saved import layout is inconsistent. Create a new import.");
                    child = existing.Children.SingleOrDefault(child => child.ID == entry.ChildId)
                        ?? throw new InvalidDataException($"The imported drawable for '{tag.Name}' is missing.");
                    if (child.Removed || !resources.Get<IComponentModel>().IsOfType(child, typeof(DrawableTexture)))
                        throw new InvalidDataException($"The imported drawable for '{tag.Name}' is not an available DrawableTexture.");
                    var matching = clip.Layers.Where(layer => layer.Name == entry.Layer
                        && layer.Targets.Any(target => target.TargetId == entry.ChildId)).ToArray();
                    if (matching.Length != 1)
                        throw new InvalidDataException($"The imported layer '{entry.Layer}' was renamed, removed or duplicated. Restore its name before updating.");
                    previous = matching[0];
                    if (previous.Keyframes.Any(key => key.Locked))
                        throw new InvalidDataException($"Unlock imported layer '{entry.Layer}' before updating.");
                    if (previous.Targets.Any(target => target.TargetId != entry.ChildId
                        || target.Properties.Any(name => !SpriteProperties.Contains(name)))
                        || previous.Keyframes.Any(key => key.TargetValues.Any(target => target.Key != entry.ChildId
                            || target.Value.Keys.Any(name => !SpriteProperties.Contains(name)))))
                        throw new InvalidDataException($"Move custom animation tracks out of imported layer '{entry.Layer}' before updating. Other layers are preserved.");
                }
                else
                {
                    var drawable = provider.GetBaseTypeComponents().Single(component => component.FullName == typeof(DrawableTexture).FullName);
                    child = provider.CreateInstance(project, drawable);
                    child.ID = Guid.NewGuid().ToString();
                    child.Name = tag.Name;
                    entry = new AsepriteImportEntry { Tag = tag.Name, Component = fullName, ChildId = child.ID, Layer = tag.Name };
                    if (clip.Layers.Any(layer => layer.Name == entry.Layer))
                        throw new InvalidDataException($"An unrelated layer named '{entry.Layer}' already exists in '{fullName}'. Rename it before importing.");
                    record.Entries.Add(entry);
                }
                foreach (var name in SpriteProperties) Editable(child, name);
                var layer = sheet.CreateLayer(tag, entry.ChildId, clip.FramesPerSecond);
                layer.Name = entry.Layer;
                if (previous != null)
                {
                    layer.Disabled = previous.Disabled;
                    layer.Blend = previous.Blend;
                    layer.Weight = previous.Weight;
                    clip.Layers[clip.Layers.IndexOf(previous)] = layer;
                }
                else
                {
                    layer.Disabled = record.Layers && clip.Layers.Count != 0;
                    clip.Layers.Add(layer);
                }
                importedLayers.Add(layer);
                // Non-looping playback completes on EndFrame; looping playback wraps after it.
                importedEnd = Math.Max(importedEnd, sheet.DurationFrames(tag, clip.FramesPerSecond) - (clip.Loop ? 1 : 0));
                sprites.Add((entry, child));
            }
            var retainedEnd = clip.Layers.Any(layer => !importedLayers.Contains(layer)) ? clip.EndFrame : 1;
            clip.EndFrame = Math.Max(importedEnd, retainedEnd);
            clip.Validate();
            plans.Add(new AsepriteComponentPlan(fullName, existing, clip, sprites));
        }
        var retained = record.Entries.Count(entry => !sheet.Tags.Any(tag => tag.Name == entry.Tag));
        return new AsepriteImportPlan
        {
            Record = record, Components = plans,
            Summary = string.Join("\n", plans.Select(plan =>
                $"{(plan.Existing == null ? "Create" : "Update")} {plan.FullName}: {plan.Sprites.Count} tag(s), " +
                $"{plan.Clip.FramesPerSecond} FPS, " +
                $"{(plan.Clip.EndFrame + (plan.Clip.Loop ? 1d : 0)) / plan.Clip.FramesPerSecond:0.###} s, " +
                $"loop {(plan.Clip.Loop ? "on" : "off")}"))
                + "\n" + string.Join("\n", sheet.Tags.Select(tag =>
                    $"  {tag.Name}: {tag.Frames.Length} frame(s), {tag.Frames.Sum(index => (long)sheet.Frames[index].Duration)} ms"))
                + $"\n\n{sheet.Frames.Length} source frames; normalized tiles {sheet.TileWidth} x {sheet.TileHeight}."
                + "\nTiming is rounded to the nearest timeline frame; frames too short to represent are rejected."
                + (record.Layers ? "\nLayers share the longest duration and one loop setting. Shorter tags hold their final pose. New imports enable only the first layer; added tags start disabled." : "")
                + "\nImported sprite keys and texture slicing are replaced. Transforms, other settings, children, graphs and unrelated layers are preserved."
                + (retained > 0 ? $"\n{retained} removed/renamed tag(s) are retained, not deleted." : "")
        };
    }

    internal static async Task Commit(Project project, IResourceModel resources, AsepriteSheet sheet,
        AsepriteImportPlan plan, string imagePath)
    {
        var provider = resources.Get<IComponentProvider>();
        var components = resources.Get<IComponentModel>();
        var projectModel = resources.Get<IProjectModel>();
        var hooks = resources.Get<IHookModel>();
        var previousRecordPath = RecordPath(project, plan.Record);
        using var sourceJson = File.OpenRead(plan.Record.JsonPath);
        string texture;
        using (var bitmap = new Avalonia.Media.Imaging.Bitmap(imagePath))
        {
            if (bitmap.PixelSize != sheet.ImageSize)
                throw new InvalidDataException($"The image is {bitmap.PixelSize}; JSON declares {sheet.ImageSize}.");
            if (plan.Record.StorageName == null)
            {
                var name = plan.Record.Namespace.Replace('.', '_') + "_" + plan.Record.Prefix;
                var candidate = name;
                for (var suffix = 2; Path.Exists(Path.Combine(RecordDirectory(project), candidate + ".json"))
                    || Path.Exists(Path.Combine(project.ProjectContentPath, "Aseprite", candidate)); suffix++)
                    candidate = name + "_" + suffix;
                plan.Record.StorageName = candidate;
            }
            var directory = Path.Combine(project.ProjectContentPath, "Aseprite", plan.Record.StorageName);
            Directory.CreateDirectory(directory);
            var fileName = plan.Record.StorageName;
            for (var suffix = 2; Path.Exists(Path.Combine(directory, fileName + ".png"))
                || Path.Exists(Path.Combine(directory, fileName + ".json")); suffix++)
                fileName = plan.Record.StorageName + "_" + suffix;
            texture = Path.Combine("Aseprite", plan.Record.StorageName, fileName + ".png");
            var texturePath = Path.Combine(project.ProjectContentPath, texture);
            using (var output = new FileStream(Path.Combine(directory, fileName + ".json"), FileMode.CreateNew, FileAccess.Write))
                sourceJson.CopyTo(output);
            sheet.SaveTexture(bitmap, texturePath);
        }
        foreach (var item in plan.Components)
        {
            var root = item.Existing;
            if (root == null)
            {
                var separator = item.FullName.LastIndexOf('.');
                var animation = provider.GetBaseTypeComponents().Single(component => component.FullName == typeof(AnimationEntity).FullName);
                root = provider.Create(project, item.FullName[(separator + 1)..], item.FullName[..separator], animation).Component;
            }
            foreach (var (entry, child) in item.Sprites)
            {
                var tag = sheet.Tags.Single(tag => tag.Name == entry.Tag);
                var values = new object[] { texture, sheet.TileWidth, sheet.TileHeight, tag.Frames[0] };
                for (var index = 0; index < SpriteProperties.Length; index++)
                {
                    var property = Editable(child, SpriteProperties[index]);
                    property.Value = values[index];
                    if (child.ParentComponent != null)
                        hooks.Shoot(new PropertyChangedHook { Component = child, Property = property });
                }
                if (child.ParentComponent == null) components.AddExisting(project, root, child);
            }
            var clip = Editable(root, "Clip");
            clip.Value = item.Clip;
            hooks.Shoot(new PropertyChangedHook { Component = root, Property = clip });
            provider.Save(project, root);
            projectModel.SaveCode(root.Template.Code);
        }
        await resources.Get<ISaveModel>().Save(project);
        Directory.CreateDirectory(RecordDirectory(project));
        var recordPath = RecordPath(project, plan.Record);
        var temporary = recordPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(plan.Record, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, recordPath, overwrite: true);
        if (previousRecordPath != recordPath && File.Exists(previousRecordPath))
            File.Delete(previousRecordPath);
        projectModel.BuildComponentTree(project);
    }

    private static Property Editable(Component component, string name)
    {
        var property = component.Properties.SingleOrDefault(property => property.Name == name)
            ?? throw new InvalidDataException($"'{component.FullName}' has no {name} property. Rebuild its component properties.");
        if (component.Removed || component.IsPropertyReadOnly(property))
            throw new InvalidDataException($"'{component.Name}.{name}' is read-only or removed.");
        return property;
    }
}
