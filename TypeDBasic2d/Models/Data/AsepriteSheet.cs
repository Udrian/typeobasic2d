using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;

namespace TypeDBasic2d.Models.Data;

internal sealed record AsepriteFrame(PixelRect Region, PixelRect Sprite, PixelSize Size, int Duration, bool Rotated);
internal sealed record AsepriteTag(string Name, int[] Frames, bool Loop);

internal sealed class AsepriteSheet
{
    internal PixelSize ImageSize { get; private init; }
    internal string ImageName { get; private init; }
    internal AsepriteFrame[] Frames { get; private init; }
    internal AsepriteTag[] Tags { get; private init; }
    internal int TileWidth => Frames.Max(frame => frame.Size.Width);
    internal int TileHeight => Frames.Max(frame => frame.Size.Height);
    internal int Columns => Math.Max(1, Math.Min(Frames.Length, 4096 / TileWidth));
    internal PixelSize OutputSize => new(checked(Columns * TileWidth),
        checked((Frames.Length + Columns - 1) / Columns * TileHeight));

    internal static AsepriteSheet Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var meta = Required(root, "meta", JsonValueKind.Object);
        var size = Size(Required(meta, "size", JsonValueKind.Object));
        var framesElement = Required(root, "frames");
        var elements = framesElement.ValueKind switch
        {
            JsonValueKind.Object => framesElement.EnumerateObject().Select(entry => entry.Value).ToArray(),
            JsonValueKind.Array => framesElement.EnumerateArray().ToArray(),
            _ => throw new InvalidDataException("Aseprite frames must be an object or array.")
        };
        if (elements.Length == 0 || elements.Length > 36001)
            throw new InvalidDataException("The sheet must contain between 1 and 36001 frames.");
        var frames = elements.Select(element =>
        {
            var region = Rect(Required(element, "frame", JsonValueKind.Object));
            var sprite = Rect(Required(element, "spriteSourceSize", JsonValueKind.Object));
            var sourceSize = Size(Required(element, "sourceSize", JsonValueKind.Object));
            var rotated = Required(element, "rotated").GetBoolean();
            var duration = Integer(element, "duration", 1);
            if ((long)region.X + region.Width > size.Width || (long)region.Y + region.Height > size.Height
                || (long)sprite.X + sprite.Width > sourceSize.Width || (long)sprite.Y + sprite.Height > sourceSize.Height
                || sprite.Width != (rotated ? region.Height : region.Width)
                || sprite.Height != (rotated ? region.Width : region.Height))
                throw new InvalidDataException("A frame rectangle is outside its image/source size or has inconsistent rotated dimensions.");
            return new AsepriteFrame(region, sprite, sourceSize, duration, rotated);
        }).ToArray();
        var tags = new List<AsepriteTag>();
        if (meta.TryGetProperty("frameTags", out var tagElements))
        {
            if (tagElements.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("meta.frameTags must be an array.");
            foreach (var tag in tagElements.EnumerateArray())
            {
                var name = Required(tag, "name", JsonValueKind.String).GetString();
                if (string.IsNullOrWhiteSpace(name) || tags.Any(existing => existing.Name == name))
                    throw new InvalidDataException("Frame tags must have nonempty, unique names.");
                var from = Integer(tag, "from", 0);
                var to = Integer(tag, "to", 0);
                if (to < from || to >= frames.Length)
                    throw new InvalidDataException($"Tag '{name}' has an invalid frame range.");
                var range = Enumerable.Range(from, to - from + 1).ToArray();
                var direction = Required(tag, "direction", JsonValueKind.String).GetString();
                var sequence = direction switch
                {
                    "forward" => range,
                    "reverse" => range.Reverse().ToArray(),
                    "pingpong" => range.Concat(range.Skip(1).SkipLast(1).Reverse()).ToArray(),
                    "pingpong_reverse" => range.Reverse().Concat(range.Skip(1).SkipLast(1)).ToArray(),
                    _ => throw new InvalidDataException($"Tag '{name}' uses unsupported direction '{direction}'.")
                };
                var repeat = 0;
                if (tag.TryGetProperty("repeat", out var repeatElement)
                    && (!int.TryParse(repeatElement.ToString(), out repeat) || repeat < 0))
                    throw new InvalidDataException($"Tag '{name}' has an invalid repeat count.");
                if (repeat > 1)
                {
                    if ((long)sequence.Length * repeat > 36001)
                        throw new InvalidDataException($"Tag '{name}' repeats too many frames.");
                    sequence = Enumerable.Range(0, repeat).SelectMany(_ => sequence).ToArray();
                }
                tags.Add(new AsepriteTag(name, sequence, repeat == 0));
            }
        }
        if (tags.Count == 0)
            tags.Add(new AsepriteTag("Animation", Enumerable.Range(0, frames.Length).ToArray(), true));
        var result = new AsepriteSheet
        {
            ImageName = meta.TryGetProperty("image", out var image) && image.ValueKind == JsonValueKind.String ? image.GetString() : "",
            ImageSize = size, Frames = frames, Tags = tags.ToArray()
        };
        if (result.TileWidth > 4096 || result.TileHeight > 4096
            || result.OutputSize.Height > 16384 || (long)result.OutputSize.Width * result.OutputSize.Height > 16777216)
            throw new InvalidDataException("The normalized sprite sheet exceeds the import limit (4096-pixel tiles, 16384-pixel height, 16 megapixels).");
        return result;
    }

    internal int SuggestedFps()
    {
        static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);
        var divisor = Frames.Aggregate(1000, (value, frame) => Gcd(value, frame.Duration));
        var exact = 1000 / divisor;
        var minimum = (int)Math.Ceiling(2000d / Tags.Min(tag => tag.Frames.Sum(index => (long)Frames[index].Duration)));
        return Math.Min(240, exact * Math.Max(1, (int)Math.Ceiling(minimum / (double)exact)));
    }

    internal int DurationFrames(AsepriteTag tag, int fps)
    {
        var ticks = tag.Frames.Sum(index => (long)Frames[index].Duration) * fps / 1000d;
        if (fps < 1 || fps > 240 || ticks > 36001 || ticks < 1.5)
            throw new InvalidDataException($"Tag '{tag.Name}' does not fit the timeline's 2-36001 frame duration at {fps} FPS.");
        var previous = 0;
        long milliseconds = 0;
        foreach (var index in tag.Frames)
        {
            milliseconds += Frames[index].Duration;
            var next = checked((int)Math.Round(milliseconds * fps / 1000d, MidpointRounding.AwayFromZero));
            if (next <= previous)
                throw new InvalidDataException($"Tag '{tag.Name}' has frames shorter than one timeline tick at {fps} FPS.");
            previous = next;
        }
        return previous;
    }

    internal AnimationLayer CreateLayer(AsepriteTag tag, string targetId, int fps)
    {
        DurationFrames(tag, fps);
        var layer = new AnimationLayer
        {
            Name = tag.Name,
            Targets = new() { new() { TargetId = targetId, Properties = new() { "TileWidth", "TileHeight", "CurrentFrame" } } }
        };
        long milliseconds = 0;
        foreach (var index in tag.Frames)
        {
            layer.Keyframes.Add(new AnimationKeyframe
            {
                Frame = (int)Math.Round(milliseconds * fps / 1000d, MidpointRounding.AwayFromZero),
                TargetValues = new() { [targetId] = new()
                {
                    ["TileWidth"] = JsonSerializer.SerializeToElement(TileWidth),
                    ["TileHeight"] = JsonSerializer.SerializeToElement(TileHeight),
                    ["CurrentFrame"] = JsonSerializer.SerializeToElement(index)
                } }
            });
            milliseconds += Frames[index].Duration;
        }
        return layer;
    }

    internal void SaveTexture(Bitmap image, string path)
    {
        if (image.PixelSize != ImageSize)
            throw new InvalidDataException($"The image is {image.PixelSize}; JSON declares {ImageSize}.");
        using var output = new RenderTargetBitmap(OutputSize, new Vector(96, 96));
        using (var context = output.CreateDrawingContext())
        {
            for (var index = 0; index < Frames.Length; index++)
            {
                var frame = Frames[index];
                var x = index % Columns * TileWidth + frame.Sprite.X;
                var y = index / Columns * TileHeight + frame.Sprite.Y;
                var source = new Rect(frame.Region.X, frame.Region.Y, frame.Region.Width, frame.Region.Height);
                if (frame.Rotated)
                {
                    using var transform = context.PushTransform(Matrix.CreateRotation(-Math.PI / 2)
                        * Matrix.CreateTranslation(x, y + frame.Region.Width));
                    context.DrawImage(image, source, new Rect(0, 0, frame.Region.Width, frame.Region.Height));
                }
                else context.DrawImage(image, source, new Rect(x, y, frame.Region.Width, frame.Region.Height));
            }
        }
        output.Save(path, PngBitmapEncoderOptions.Default);
    }

    private static JsonElement Required(JsonElement element, string name, JsonValueKind? kind = null)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value)
            || (kind.HasValue && value.ValueKind != kind.Value))
            throw new InvalidDataException($"Missing or invalid Aseprite field '{name}'.");
        return value;
    }

    private static int Integer(JsonElement element, string name, int minimum)
    {
        var value = Required(element, name);
        if (!value.TryGetInt32(out var number) || number < minimum)
            throw new InvalidDataException($"Aseprite field '{name}' must be an integer of at least {minimum}.");
        return number;
    }

    private static PixelSize Size(JsonElement element) => new(Integer(element, "w", 1), Integer(element, "h", 1));
    private static PixelRect Rect(JsonElement element) => new(Integer(element, "x", 0), Integer(element, "y", 0),
        Integer(element, "w", 1), Integer(element, "h", 1));
}
