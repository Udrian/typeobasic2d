using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TypeD.Code;
using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Data.PropertyDefinitions;
using TypeD.Models.Data.SaveContexts;
using TypeD.Models.Interfaces;
using TypeD.Models.Providers.Interfaces;
using TypeD.ViewModel;
using TypeDBasic2d.Components;
using TypeDBasic2d.Models;
using TypeDBasic2d.Models.Data;
using TypeDBasic2d.View.Dialogs;
using TypeDCore.Models.Data.PropertyDefinitions;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;
using TypeOEngine.Typedeaf.TK.Contents;

namespace TypeOBasic2dTest;

[Collection("EditorStaticResources")]
public class AsepriteImportTests
{
    private static string Example(bool array = false)
    {
        var frames = new JsonArray();
        var positions = new[] { (0, 0), (32, 0), (0, 0), (64, 0), (96, 0), (0, 32), (32, 32), (64, 32), (64, 32), (96, 32) };
        for (var index = 0; index < positions.Length; index++)
            frames.Add(new JsonObject
            {
                ["filename"] = $"alive_donut (Donut) {index}.aseprite",
                ["frame"] = new JsonObject { ["x"] = positions[index].Item1, ["y"] = positions[index].Item2, ["w"] = 32, ["h"] = 32 },
                ["rotated"] = false, ["trimmed"] = false,
                ["spriteSourceSize"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = 32, ["h"] = 32 },
                ["sourceSize"] = new JsonObject { ["w"] = 32, ["h"] = 32 },
                ["duration"] = index == 8 ? 300 : 100
            });
        JsonNode frameNode = frames;
        if (!array)
        {
            var map = new JsonObject();
            foreach (var frame in frames)
                map.Add(frame["filename"].GetValue<string>(), frame.DeepClone());
            frameNode = map;
        }
        return new JsonObject
        {
            ["frames"] = frameNode,
            ["meta"] = new JsonObject
            {
                ["image"] = "alive_donut.png",
                ["size"] = new JsonObject { ["w"] = 128, ["h"] = 64 },
                ["frameTags"] = new JsonArray
                {
                    new JsonObject { ["name"] = "Wiggle", ["from"] = 0, ["to"] = 1, ["direction"] = "forward" },
                    new JsonObject { ["name"] = "Alive", ["from"] = 2, ["to"] = 7, ["direction"] = "forward", ["repeat"] = "1" },
                    new JsonObject { ["name"] = "Idle", ["from"] = 8, ["to"] = 9, ["direction"] = "forward" }
                }
            }
        }.ToJsonString();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Example_PreservesJsonOrderTagRangesRepeatedTilesAndVariableDurations(bool array)
    {
        var sheet = AsepriteSheet.Parse(Example(array));
        Assert.Equal(10, sheet.SuggestedFps());
        Assert.Equal(new[] { "Wiggle", "Alive", "Idle" }, sheet.Tags.Select(tag => tag.Name));
        Assert.Equal(new[] { 0, 1 }, sheet.Tags[0].Frames);
        Assert.Equal(new[] { 2, 3, 4, 5, 6, 7 }, sheet.Tags[1].Frames);
        Assert.False(sheet.Tags[1].Loop);
        Assert.True(sheet.Tags[2].Loop);
        Assert.Equal(sheet.Frames[0].Region, sheet.Frames[2].Region);
        var idle = sheet.CreateLayer(sheet.Tags[2], "sprite", 10);
        Assert.Equal(new[] { 0, 3 }, idle.Keyframes.Select(key => key.Frame));
        Assert.Equal(new[] { 8, 9 }, idle.Keyframes.Select(key => key.TargetValues["sprite"]["CurrentFrame"].GetInt32()));
        Assert.Equal(4, sheet.DurationFrames(sheet.Tags[2], 10));
        Assert.All(idle.Keyframes, key => Assert.False(key.Interpolate));
    }

    [Theory]
    [InlineData("reverse", new[] { 2, 1, 0 })]
    [InlineData("pingpong", new[] { 0, 1, 2, 1 })]
    [InlineData("pingpong_reverse", new[] { 2, 1, 0, 1 })]
    public void Directions_AndFiniteRepeatsExpandInPlaybackOrder(string direction, int[] expected)
    {
        var document = JsonNode.Parse(Example());
        document["meta"]["frameTags"] = JsonNode.Parse($$"""[{"name":"Test","from":0,"to":2,"direction":"{{direction}}","repeat":2}]""");
        var sheet = AsepriteSheet.Parse(document.ToJsonString());
        Assert.Equal(expected.Concat(expected), sheet.Tags[0].Frames);
        Assert.False(sheet.Tags[0].Loop);
        document["meta"]["frameTags"] = new JsonArray();
        sheet = AsepriteSheet.Parse(document.ToJsonString());
        Assert.Equal(10, Assert.Single(sheet.Tags).Frames.Length);
    }

    [Fact]
    public void InvalidRangesGeometryAndUnrepresentableTimingAreRejected()
    {
        var document = JsonNode.Parse(Example(true));
        document["meta"]["frameTags"][0]["to"] = 10;
        Assert.Throws<InvalidDataException>(() => AsepriteSheet.Parse(document.ToJsonString()));
        document["meta"]["frameTags"][0]["to"] = 1;
        document["frames"][0]["frame"]["x"] = 128;
        Assert.Throws<InvalidDataException>(() => AsepriteSheet.Parse(document.ToJsonString()));
        document["frames"][0]["frame"]["x"] = 0;
        document["frames"][0]["duration"] = 1;
        var sheet = AsepriteSheet.Parse(document.ToJsonString());
        Assert.Throws<InvalidDataException>(() => sheet.CreateLayer(sheet.Tags[0], "sprite", sheet.SuggestedFps()));
        Assert.Throws<InvalidDataException>(() => AsepriteSheet.Parse("""{"frames":{},"meta":{"size":{"w":1,"h":1}}}"""));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportAndReimport_PersistBothLayoutsAndPreserveUserContent(bool layers)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(async () =>
        {
            using var harness = new ImportHarness();
            var sheet = AsepriteSheet.Parse(Example());
            var options = new AsepriteImportRecord
            {
                Prefix = "Donut", Namespace = "Game.Animations", Layers = layers, JsonPath = harness.Json
            };
            var plan = AsepriteImport.Prepare(harness.Project, harness.Resources, sheet, options, _ => null);
            Assert.Equal(layers ? 1 : 3, plan.Components.Count);
            Assert.Equal(layers ? new[] { 1, 5, 3 } : new[] { 1, 6, 3 }, layers
                ? sheet.Tags.Select(tag => sheet.DurationFrames(tag, 10) - 1)
                : plan.Components.Select(component => component.Clip.EndFrame));
            Assert.Equal(layers ? new[] { false, true, true } : new[] { false, false, false },
                plan.Components.SelectMany(component => component.Clip.Layers).Select(layer => layer.Disabled));
            var originalJson = File.ReadAllBytes(harness.Json);
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, plan, harness.Image);
            Assert.Equal(originalJson, File.ReadAllBytes(harness.Json));
            Assert.Equal("Game_Animations_Donut.json", Path.GetFileName(AsepriteImport.RecordPath(harness.Project, plan.Record)));
            var firstTexture = Path.Combine("Aseprite", "Game_Animations_Donut", "Game_Animations_Donut.png");
            Assert.True(File.Exists(Path.Combine(harness.Project.ProjectContentPath, firstTexture)));
            var firstJson = Path.Combine(harness.Project.ProjectContentPath, Path.ChangeExtension(firstTexture, ".json"));
            Assert.Equal(originalJson, File.ReadAllBytes(firstJson));
            var generatedFiles = Directory.EnumerateFiles(harness.Folder, "*.cs", SearchOption.AllDirectories);
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
                .Concat(new[] { typeof(AnimationClip), typeof(AnimationEntity), typeof(TKTexture) }
                    .Select(type => MetadataReference.CreateFromFile(type.Assembly.Location)));
            var compilation = CSharpCompilation.Create("ImportedAsepriteAnimations",
                generatedFiles.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path))),
                references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using (var output = new MemoryStream())
            {
                var result = compilation.Emit(output);
                Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
            }
            if (!layers)
            {
                var typeO = Assert.IsType<TypeO>(TypeO.Create<AnimationEntityTests.AnimationGame>("aseprite-timing"));
                ((AnimationEntityTests.AnimationGame)typeO.Context.Game).Verify = scene =>
                {
                    var finitePlan = plan.Components[1];
                    var animation = scene.Entities.Create<AnimationEntity>();
                    var drawable = animation.Drawables.Create<DrawableTexture>(finitePlan.Sprites[0].Entry.ChildId);
                    animation.Clip = finitePlan.Clip;
                    animation.PrepareAnimation();
                    animation.Update(0.5);
                    Assert.True(animation.IsPlaying);
                    Assert.Equal(7, drawable.CurrentFrame);
                    animation.Update(0.1);
                    Assert.False(animation.IsPlaying);
                    var idlePlan = plan.Components[2];
                    animation.Drawables.Create<DrawableTexture>(idlePlan.Sprites[0].Entry.ChildId);
                    animation.Clip = idlePlan.Clip;
                    animation.PrepareAnimation();
                    animation.Seek(0);
                    animation.Play();
                    animation.Update(0.4);
                    Assert.Equal(0, animation.CurrentFrame);
                };
                typeO.Start();
            }
            var saved = AsepriteImport.ReadRecord(AsepriteImport.RecordPath(harness.Project, plan.Record));
            Assert.Equal(3, saved.Entries.Count);
            var roots = plan.Components.Select(component => harness.Provider.Load(harness.Project, component.FullName)).ToArray();
            var root = roots[0];
            var sprite = root.Children.Single(child => child.ID == saved.Entries[0].ChildId);
            sprite.Properties.Single(property => property.Name == "Position").Value = new Vec2(12, 34);
            var unrelated = harness.Provider.CreateInstance(harness.Project,
                harness.Provider.GetBaseTypeComponents().Single(component => component.ClassName == "DrawableTexture"));
            unrelated.ID = "unrelated";
            harness.Components.AddExisting(harness.Project, root, unrelated);
            var originalClip = (AnimationClip)root.Properties.Single(property => property.Name == "Clip").Value;
            originalClip.Layers.Add(new AnimationLayer
            {
                Name = "User layer", Targets = new() { new() { TargetId = unrelated.ID, Properties = new() { "CurrentFrame" } } },
                Keyframes = new() { new() { Frame = 1, TargetValues = new() { [unrelated.ID] = new() { ["CurrentFrame"] = JsonSerializer.SerializeToElement(4) } } } }
            });
            originalClip.EndFrame = 12;
            originalClip.Loop = !originalClip.Loop;
            var userLoop = originalClip.Loop;
            var beforeTexture = sprite.Properties.Single(property => property.Name == "Texture").Value;
            Assert.Equal(firstTexture, beforeTexture);
            var changed = JsonNode.Parse(Example(true));
            changed["frames"][0]["duration"] = 200;
            File.WriteAllText(harness.Json, changed.ToJsonString());
            var updatedSheet = AsepriteSheet.Parse(changed.ToJsonString());
            var updated = AsepriteImport.Prepare(harness.Project, harness.Resources, updatedSheet, saved,
                name => roots.SingleOrDefault(component => component.FullName == name));
            Assert.Equal(saved.Entries.Select(entry => entry.ChildId), updated.Record.Entries.Select(entry => entry.ChildId));
            await AsepriteImport.Commit(harness.Project, harness.Resources, updatedSheet, updated, harness.Image);
            var restored = harness.Provider.Load(harness.Project, root.FullName);
            Assert.Equal(root.Children.Count, restored.Children.Count);
            Assert.Equal(new Vec2(12, 34), restored.Children.Single(child => child.ID == sprite.ID)
                .Properties.Single(property => property.Name == "Position").Value);
            var restoredClip = Assert.IsType<AnimationClip>(restored.Properties.Single(property => property.Name == "Clip").Value);
            Assert.Equal(userLoop, restoredClip.Loop);
            Assert.Equal(12, restoredClip.EndFrame);
            Assert.Contains(restoredClip.Layers, layer => layer.Name == "User layer");
            Assert.Equal(new[] { 0, 2 }, restoredClip.Layers[0].Keyframes.Select(key => key.Frame));
            Assert.NotEqual(beforeTexture, sprite.Properties.Single(property => property.Name == "Texture").Value);
            Assert.Equal(Path.Combine("Aseprite", "Game_Animations_Donut", "Game_Animations_Donut_2.png"),
                sprite.Properties.Single(property => property.Name == "Texture").Value);
            Assert.Equal(File.ReadAllBytes(harness.Json), File.ReadAllBytes(Path.Combine(harness.Project.ProjectContentPath,
                "Aseprite", "Game_Animations_Donut", "Game_Animations_Donut_2.json")));
            Assert.Equal(originalJson, File.ReadAllBytes(firstJson));
            Assert.True(File.Exists(Path.Combine(harness.Project.ProjectContentPath, (string)beforeTexture)));
            Assert.Contains("PrepareAnimation();", File.ReadAllText(Path.Combine(harness.Project.ProjectComponentCodePath,
                root.FullName.Replace('.', Path.DirectorySeparatorChar) + ".typed.cs")));
            var recordAfter = AsepriteImport.ReadRecord(AsepriteImport.RecordPath(harness.Project, updated.Record));
            var repeated = AsepriteImport.Prepare(harness.Project, harness.Resources, updatedSheet, recordAfter, _ => null);
            Assert.All(repeated.Components, component => Assert.NotNull(component.Existing));
            var current = repeated.Components[0].Existing;
            var currentClip = (AnimationClip)current.Properties.Single(property => property.Name == "Clip").Value;
            currentClip.Layers[0].Keyframes[0].Locked = true;
            Assert.Throws<InvalidDataException>(() => AsepriteImport.Prepare(harness.Project, harness.Resources,
                updatedSheet, recordAfter, name => name == current.FullName ? current : null));
            currentClip.Layers[0].Keyframes[0].Locked = false;
            changed["meta"]["frameTags"][2]["name"] = "New Idle";
            File.WriteAllText(harness.Json, changed.ToJsonString());
            var changedTags = AsepriteSheet.Parse(changed.ToJsonString());
            var tagPlan = AsepriteImport.Prepare(harness.Project, harness.Resources, changedTags, recordAfter, _ => null);
            Assert.Equal(4, tagPlan.Record.Entries.Count);
            Assert.Contains("retained, not deleted", tagPlan.Summary);
            var newTag = tagPlan.Record.Entries.Single(entry => entry.Tag == "New Idle");
            Assert.DoesNotContain(newTag.ChildId, recordAfter.Entries.Select(entry => entry.ChildId));
            Assert.Equal(layers, tagPlan.Components.SelectMany(component => component.Clip.Layers)
                .Single(layer => layer.Name == "New Idle").Disabled);
            await AsepriteImport.Commit(harness.Project, harness.Resources, changedTags, tagPlan, harness.Image);
            var removedTag = recordAfter.Entries.Single(entry => entry.Tag == "Idle");
            Assert.Contains(harness.Provider.Load(harness.Project, removedTag.Component).Children,
                child => child.ID == removedTag.ChildId);
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ImportNames_DistinguishSeparateImportsAndDoNotOverwriteExistingPaths()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(async () =>
        {
            using var harness = new ImportHarness();
            var sheet = AsepriteSheet.Parse(Example());
            AsepriteImportPlan Prepare() => AsepriteImport.Prepare(harness.Project, harness.Resources, sheet,
                new AsepriteImportRecord
                {
                    Prefix = "Donut", Namespace = "Game.Animations", Layers = true, JsonPath = harness.Json
                }, _ => null);
            var first = Prepare();
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, first, harness.Image);
            var second = Prepare();
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, second, harness.Image);
            Assert.Equal("Game_Animations_Donut_2.json", Path.GetFileName(AsepriteImport.RecordPath(harness.Project, second.Record)));
            Assert.Equal(first.Record.Id, AsepriteImport.ReadRecord(AsepriteImport.RecordPath(harness.Project, first.Record)).Id);
            Assert.Equal(second.Record.Id, AsepriteImport.ReadRecord(AsepriteImport.RecordPath(harness.Project, second.Record)).Id);
            var directory = Path.Combine(harness.Project.ProjectContentPath, "Aseprite", "Game_Animations_Donut_2");
            var occupiedJson = Path.Combine(directory, "Game_Animations_Donut_2_2.json");
            File.WriteAllText(occupiedJson, "Keep this existing JSON.");
            var occupied = Path.Combine(directory, "Game_Animations_Donut_2_3.png");
            Directory.CreateDirectory(occupied);
            var updated = AsepriteImport.Prepare(harness.Project, harness.Resources, sheet, second.Record, _ => null);
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, updated, harness.Image);
            var root = harness.Provider.Load(harness.Project, second.Components[0].FullName);
            Assert.All(root.Children, child => Assert.Equal(
                Path.Combine("Aseprite", "Game_Animations_Donut_2", "Game_Animations_Donut_2_4.png"),
                child.Properties.Single(property => property.Name == "Texture").Value));
            Assert.True(Directory.Exists(occupied));
            Assert.Equal("Keep this existing JSON.", File.ReadAllText(occupiedJson));
            Assert.Equal(File.ReadAllBytes(harness.Json), File.ReadAllBytes(Path.Combine(directory, "Game_Animations_Donut_2_4.json")));
            Assert.True(File.Exists(Path.Combine(directory, "Game_Animations_Donut_2.png")));
            Assert.Equal(2, Directory.GetFiles(AsepriteImport.RecordDirectory(harness.Project), "*.json").Length);
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task LegacyImport_ReimportMigratesMappingWithoutChangingIdentityOrDeletingOldImages()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(async () =>
        {
            using var harness = new ImportHarness();
            var sheet = AsepriteSheet.Parse(Example());
            var plan = AsepriteImport.Prepare(harness.Project, harness.Resources, sheet,
                new AsepriteImportRecord
                {
                    Prefix = "Donut", Namespace = "Game.Animations", Layers = true, JsonPath = harness.Json
                }, _ => null);
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, plan, harness.Image);
            var recordPath = AsepriteImport.RecordPath(harness.Project, plan.Record);
            var legacyJson = JsonNode.Parse(File.ReadAllText(recordPath)).AsObject();
            legacyJson.Remove(nameof(AsepriteImportRecord.StorageName));
            var legacyRecordPath = Path.Combine(AsepriteImport.RecordDirectory(harness.Project), plan.Record.Id + ".json");
            File.WriteAllText(legacyRecordPath, legacyJson.ToJsonString());
            File.Delete(recordPath);
            var root = harness.Provider.Load(harness.Project, plan.Components[0].FullName);
            var sprite = root.Children.First();
            var texture = sprite.Properties.Single(property => property.Name == "Texture");
            var legacyTexture = Path.Combine("Aseprite", plan.Record.Id, Guid.NewGuid().ToString("N") + ".png");
            var legacyTexturePath = Path.Combine(harness.Project.ProjectContentPath, legacyTexture);
            Directory.CreateDirectory(Path.GetDirectoryName(legacyTexturePath));
            File.Copy(Path.Combine(harness.Project.ProjectContentPath, (string)texture.Value), legacyTexturePath);
            texture.Value = legacyTexture;
            var originalImage = File.ReadAllBytes(legacyTexturePath);
            var legacy = AsepriteImport.ReadRecord(legacyRecordPath);
            Assert.Equal(legacyRecordPath, AsepriteImport.RecordPath(harness.Project, legacy));
            var updated = AsepriteImport.Prepare(harness.Project, harness.Resources, sheet, legacy, _ => root);
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, updated, harness.Image);
            Assert.False(File.Exists(legacyRecordPath));
            var migratedPath = Assert.Single(Directory.GetFiles(AsepriteImport.RecordDirectory(harness.Project), "*.json"));
            Assert.Equal("Game_Animations_Donut_2.json", Path.GetFileName(migratedPath));
            var migrated = AsepriteImport.ReadRecord(migratedPath);
            Assert.Equal(legacy.Id, migrated.Id);
            Assert.Equal(legacy.Entries.Select(entry => entry.ChildId), migrated.Entries.Select(entry => entry.ChildId));
            Assert.Equal(originalImage, File.ReadAllBytes(legacyTexturePath));
            Assert.All(root.Children, child => Assert.Equal(
                Path.Combine("Aseprite", "Game_Animations_Donut_2", "Game_Animations_Donut_2.png"),
                child.Properties.Single(property => property.Name == "Texture").Value));
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ImportedDefinitionBeforeBuild_PreservesInstanceIdsAndRepairsPreviouslySavedMissingIds()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(async () =>
        {
            using var harness = new ImportHarness();
            var sheet = AsepriteSheet.Parse(Example());
            var plan = AsepriteImport.Prepare(harness.Project, harness.Resources, sheet,
                new AsepriteImportRecord
                {
                    Prefix = "Donut", Namespace = "Game.Animations", Layers = true, JsonPath = harness.Json
                }, _ => null);
            await AsepriteImport.Commit(harness.Project, harness.Resources, sheet, plan, harness.Image);
            var importedName = plan.Components[0].FullName;
            harness.Resources.Get<IHookModel>().AddHook<ExtractPropertiesHook>(hook =>
            {
                if (hook.Component.FullName == importedName)
                    hook.Properties.Clear();
            });
            var definition = harness.Provider.Load(harness.Project, importedName);
            Assert.Empty(definition.Properties);
            var owner = harness.Provider.Create(harness.Project, "Owner", "Game",
                harness.Provider.GetBaseTypeComponents().Single(component => component.ClassName == "AnimationEntity")).Component;
            harness.Components.Add(harness.Project, owner, definition);
            var instanceId = Assert.Single(owner.Children).ID;
            Assert.True(Guid.TryParse(instanceId, out _));
            await harness.Resources.Get<ISaveModel>().Save(harness.Project);
            var restored = harness.Provider.Load(harness.Project, owner.FullName);
            Assert.Equal(instanceId, Assert.Single(restored.Children).ID);
            Assert.Equal(plan.Record.Entries.Select(entry => entry.ChildId),
                restored.Children[0].Children.Select(child => child.ID));
            var path = harness.Provider.GetPath(harness.Project, owner);
            var legacy = JsonNode.Parse(File.ReadAllText(path));
            legacy["Children"][0]["ID"] = "";
            File.WriteAllText(path, legacy.ToJsonString());
            var repaired = harness.Provider.Load(harness.Project, owner.FullName);
            var repairedId = Assert.Single(repaired.Children).ID;
            Assert.True(Guid.TryParse(repairedId, out _));
            Assert.Contains(harness.Logs, message => message.Contains("missing child identifier", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(repaired, harness.Resources.Get<ISaveModel>().GetSaveContext<ComponentSaveContext>().Components);
            await harness.Resources.Get<ISaveModel>().Save(harness.Project);
            Assert.Equal(repairedId, Assert.Single(harness.Provider.Load(harness.Project, owner.FullName).Children).ID);
            Assert.Contains(repairedId, File.ReadAllText(Path.Combine(harness.Project.ProjectComponentCodePath,
                owner.FullName.Replace('.', Path.DirectorySeparatorChar) + ".typed.cs")));
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task MissingSourceJson_FailsBeforeCreatingImportContentOrComponents()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(async () =>
        {
            using var harness = new ImportHarness();
            var sheet = AsepriteSheet.Parse(Example());
            var plan = AsepriteImport.Prepare(harness.Project, harness.Resources, sheet,
                new AsepriteImportRecord
                {
                    Prefix = "Donut", Namespace = "Game.Animations", Layers = true, JsonPath = harness.Json
                }, _ => null);
            File.Delete(harness.Json);
            await Assert.ThrowsAsync<FileNotFoundException>(() =>
                AsepriteImport.Commit(harness.Project, harness.Resources, sheet, plan, harness.Image));
            Assert.Empty(harness.Provider.ListAll(harness.Project));
            Assert.False(Directory.Exists(Path.Combine(harness.Project.ProjectContentPath, "Aseprite")));
            Assert.False(Directory.Exists(AsepriteImport.RecordDirectory(harness.Project)));
            return true;
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("..\\outside")]
    [InlineData("outside/file")]
    public void ReadRecord_RejectsUnsafeStorageNames(string storageName)
    {
        var path = Path.Combine(Path.GetTempPath(), "typeo-aseprite-record-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(new AsepriteImportRecord { StorageName = storageName }));
            Assert.Throws<InvalidDataException>(() => AsepriteImport.ReadRecord(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task Normalization_UnrotatesAndUntrimsWithoutChangingOriginalImage()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(() =>
        {
            using var harness = new ImportHarness();
            var json = """
                {"frames":[{"frame":{"x":0,"y":0,"w":1,"h":2},"rotated":true,"trimmed":true,
                "spriteSourceSize":{"x":1,"y":1,"w":2,"h":1},"sourceSize":{"w":4,"h":3},"duration":100}],
                "meta":{"size":{"w":1,"h":2},"frameTags":[]}}
                """;
            var source = Path.Combine(harness.Folder, "rotated.png");
            using (var bitmap = new WriteableBitmap(new PixelSize(1, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
            {
                using (var buffer = bitmap.Lock())
                {
                    Marshal.WriteInt32(buffer.Address, unchecked((int)0xffff0000));
                    Marshal.WriteInt32(buffer.Address, buffer.RowBytes, unchecked((int)0xff0000ff));
                }
                bitmap.Save(source, PngBitmapEncoderOptions.Default);
            }
            var original = File.ReadAllBytes(source);
            var output = Path.Combine(harness.Folder, "normalized.png");
            var sheet = AsepriteSheet.Parse(json);
            using (var bitmap = new Bitmap(source)) sheet.SaveTexture(bitmap, output);
            using var normalized = new Bitmap(output);
            Assert.Equal(new PixelSize(4, 3), normalized.PixelSize);
            var pixels = new byte[4 * 3 * 4];
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { normalized.CopyPixels(new PixelRect(0, 0, 4, 3), handle.AddrOfPinnedObject(), pixels.Length, 16); }
            finally { handle.Free(); }
            Assert.Equal(0, pixels[3]);
            Assert.Equal(255, pixels[(1 * 4 + 1) * 4 + 3]);
            Assert.Equal(255, pixels[(1 * 4 + 2) * 4 + 3]);
            Assert.NotEqual(pixels[(1 * 4 + 1) * 4], pixels[(1 * 4 + 2) * 4]);
            using (var originalBitmap = new Bitmap(source))
            {
                var sourcePixels = new byte[8];
                var sourceHandle = GCHandle.Alloc(sourcePixels, GCHandleType.Pinned);
                try { originalBitmap.CopyPixels(new PixelRect(0, 0, 1, 2), sourceHandle.AddrOfPinnedObject(), 8, 4); }
                finally { sourceHandle.Free(); }
                Assert.Equal(sourcePixels[..4], pixels[((1 * 4 + 1) * 4)..((1 * 4 + 2) * 4)]);
                Assert.Equal(sourcePixels[4..], pixels[((1 * 4 + 2) * 4)..((1 * 4 + 3) * 4)]);
            }
            Assert.Equal(original, File.ReadAllBytes(source));
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Wizard_OffersBothLayoutsReviewsAndCancelsWithoutCreatingComponents()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(() =>
        {
            using var harness = new ImportHarness();
            var jsonPath = Path.Combine(harness.Folder, "donut.json");
            File.WriteAllText(jsonPath, Example());
            var dialog = new AsepriteImportDialog(harness.Project, harness.Resources, _ => null);
            dialog.Show();
            T Find<T>(string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            Find<TextBox>("AsepriteJsonPath").Text = jsonPath;
            Find<TextBox>("AsepriteImagePath").Text = harness.Image;
            var layout = Find<ComboBox>("AsepriteLayout");
            Assert.Equal(2, layout.ItemCount);
            layout.SelectedIndex = 1;
            Find<Button>("AsepriteReview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("3 tag(s)", Find<TextBlock>("AsepriteImportSummary").Text);
            Assert.Contains("Layers share", Find<TextBlock>("AsepriteImportSummary").Text);
            Assert.Empty(harness.Provider.ListAll(harness.Project));
            Find<Button>("AsepriteBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            layout.SelectedIndex = 0;
            Find<Button>("AsepriteReview").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("Sprite_Wiggle", Find<TextBlock>("AsepriteImportSummary").Text);
            Find<Button>("AsepriteCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(harness.Provider.ListAll(harness.Project));
            Assert.False(Directory.Exists(AsepriteImport.RecordDirectory(harness.Project)));
        }, CancellationToken.None);
    }

    private sealed class ImportHarness : IDisposable
    {
        internal string Folder { get; } = Path.Combine(Path.GetTempPath(), "typeo-aseprite-test-" + Guid.NewGuid().ToString("N"));
        internal string Image => Path.Combine(Folder, "source.png");
        internal string Json => Path.Combine(Folder, "source.json");
        internal Project Project { get; }
        internal IResourceModel Resources { get; }
        internal IComponentProvider Provider { get; }
        internal IComponentModel Components { get; }
        internal List<string> Logs { get; } = new();
        private readonly IResourceModel _previous = ViewModelBase.ResourceModel;

        internal ImportHarness()
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Json, Example(), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            var dto = Activator.CreateInstance(typeof(Project).Assembly.GetType("TypeD.Models.DTO.ProjectDTO", true));
            dto.GetType().GetProperty("ProjectName").SetValue(dto, "Game");
            Project = (Project)Activator.CreateInstance(typeof(Project), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { Folder, dto }, null);
            using (var image = new WriteableBitmap(new PixelSize(128, 64), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul))
                image.Save(Image, PngBitmapEncoderOptions.Default);
            T Model<T>(string name) => (T)Activator.CreateInstance(typeof(Project).Assembly.GetType("TypeD.Models." + name, true));
            Provider = Model<IComponentProvider>("Providers.ComponentProvider");
            Components = Model<IComponentModel>("ComponentModel");
            var hooks = Model<IHookModel>("HookModel");
            var saves = Model<ISaveModel>("SaveModel");
            var properties = Model<IPropertyModel>("PropertyModel");
            var formats = Model<IFormatVersionModel>("FormatVersionModel");
            var ui = Proxy<IUINotifyModel>((_, _) => null);
            var projectModel = Proxy<IProjectModel>((method, args) =>
            {
                if (method.Name is nameof(IProjectModel.InitCode) or nameof(IProjectModel.InitAndSaveCode))
                {
                    var code = (Codalyzer)args[1];
                    typeof(Codalyzer).GetProperty(nameof(Codalyzer.Project)).SetValue(code, args[0]);
                    typeof(Codalyzer).GetProperty(nameof(Codalyzer.Resources)).SetValue(code, Resources);
                    code.Init();
                }
                if (method.Name is nameof(IProjectModel.SaveCode) or nameof(IProjectModel.InitAndSaveCode))
                {
                    var code = (Codalyzer)args[^1];
                    var context = saves.GetSaveContext<CodeSaveContext>();
                    context.Codes.RemoveAll(existing => existing.FilePath() == code.FilePath());
                    context.Codes.Add(code);
                    saves.AddSave<CodeSaveContext>();
                }
                return null;
            });
            var services = new Dictionary<Type, object>
            {
                [typeof(IComponentProvider)] = Provider, [typeof(IComponentModel)] = Components,
                [typeof(IHookModel)] = hooks, [typeof(ISaveModel)] = saves, [typeof(IPropertyModel)] = properties,
                [typeof(IFormatVersionModel)] = formats, [typeof(IUINotifyModel)] = ui, [typeof(IProjectModel)] = projectModel,
                [typeof(ILogModel)] = Proxy<ILogModel>((method, args) =>
                {
                    if (method.Name == nameof(ILogModel.Log)) Logs.Add((string)args[0]);
                    return null;
                })
            };
            Resources = Proxy<IResourceModel>((method, _) => services[method.GetGenericArguments()[0]]);
            foreach (var service in services.Values)
                service.GetType().GetMethod("Init")?.Invoke(service, new object[] { Resources });
            foreach (var definition in new IPropertyDefinition[]
            {
                new StringPropertyDefinition(), new Int32PropertyDefinition(), new BooleanPropertyDefinition(),
                new Vec2PropertyDefinition(), new AnimationClipPropertyDefinition(),
                new ContentPropertyDefinition(Proxy<IContentProvider>((method, _) =>
                    method.Name == nameof(IContentProvider.GetAssociation)
                        ? new ContentTypeAssociation("png", typeof(TypeD.Models.Data.Content), typeof(Texture), typeof(TKTexture))
                        : null))
            }) properties.Register(definition);
            hooks.AddHook<ExtractPropertiesHook>(hook =>
            {
                var animation = Components.IsOfType(hook.Component, typeof(AnimationEntity));
                var definitions = animation ? new[]
                {
                    new Property { Name = "Clip", Type = typeof(AnimationClip), Value = new AnimationClip() },
                    new Property { Name = "AutoPlay", Type = typeof(bool), Value = true }
                } : new[]
                {
                    new Property { Name = "Texture", Type = typeof(Texture) },
                    new Property { Name = "TileWidth", Type = typeof(int), Value = 0 },
                    new Property { Name = "TileHeight", Type = typeof(int), Value = 0 },
                    new Property { Name = "CurrentFrame", Type = typeof(int), Value = 0 }
                };
                hook.Properties.AddRange(definitions);
                hook.Properties.AddRange(new[]
                {
                    new Property { Name = "ID", Type = typeof(string), Value = "", ReadOnly = true },
                    new Property { Name = "Name", Type = typeof(string), Value = "" },
                    new Property { Name = "Position", Type = typeof(Vec2), Value = Vec2.Zero }
                });
            });
            Provider.AddBaseTypeComponent(Basic2dComponent.AnimationEntityComponent());
            Provider.AddBaseTypeComponent(Basic2dComponent.DrawableTextureComponent());
            typeof(ViewModelBase).GetProperty(nameof(ViewModelBase.ResourceModel)).SetValue(null, Resources);
        }

        public void Dispose()
        {
            typeof(ViewModelBase).GetProperty(nameof(ViewModelBase.ResourceModel)).SetValue(null, _previous);
            Directory.Delete(Folder, recursive: true);
        }
    }

    private static T Proxy<T>(Func<MethodInfo, object[], object> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, AnimationComponentTests.CallbackProxy>();
        ((AnimationComponentTests.CallbackProxy)(object)proxy).Callback = handler;
        return proxy;
    }
}
