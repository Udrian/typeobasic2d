using System.Text.Json;
using Avalonia;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;

namespace TypeDBasic2d.Models.Data;

internal sealed record TextureTileSequence(int TileWidth, int TileHeight, int StartingFrame, int FrameCount, int FramesPerSecond)
{
    internal int DurationFrames(int timelineFps) =>
        checked((int)(((long)FrameCount * timelineFps + FramesPerSecond - 1) / FramesPerSecond));

    internal int Validate(PixelSize imageSize, int timelineFps, int insertionFrame)
    {
        if (TileWidth < 1 || TileHeight < 1 || TileWidth > imageSize.Width || TileHeight > imageSize.Height)
            throw new ArgumentException("Enter positive tile dimensions that fit inside the texture.");
        var tiles = (long)(imageSize.Width / TileWidth) * (imageSize.Height / TileHeight);
        if (StartingFrame < 0 || FrameCount < 1 || (long)StartingFrame + FrameCount > tiles)
            throw new ArgumentException($"The sheet contains {tiles} full tiles. Choose a starting tile and count within that range.");
        if (FramesPerSecond < 1 || FramesPerSecond > timelineFps)
            throw new ArgumentException($"Tile FPS must be from 1 to the timeline's {timelineFps} FPS.");
        var end = insertionFrame + ((long)FrameCount * timelineFps + FramesPerSecond - 1) / FramesPerSecond - 1;
        if (insertionFrame < 0 || end > 36000)
            throw new ArgumentException("The generated sequence must fit within timeline frames 0 to 36000.");
        return (int)end;
    }

    internal int FrameAtOffset(int offset, int timelineFps) =>
        StartingFrame + (int)Math.Min(FrameCount - 1, (long)offset * FramesPerSecond / timelineFps);

    internal Rect SourceRectangle(int frame, PixelSize imageSize) =>
        new(frame % (imageSize.Width / TileWidth) * TileWidth,
            frame / (imageSize.Width / TileWidth) * TileHeight, TileWidth, TileHeight);

    internal SortedDictionary<int, Dictionary<string, JsonElement>> CreateFrames(
        IReadOnlyList<AnimationKeyframe> poses, PixelSize imageSize, int timelineFps, int insertionFrame)
    {
        var end = Validate(imageSize, timelineFps, insertionFrame);
        var frames = new SortedDictionary<int, Dictionary<string, JsonElement>>();
        Dictionary<string, JsonElement> Values(int offset) => new(StringComparer.Ordinal)
        {
            ["TileWidth"] = JsonSerializer.SerializeToElement(TileWidth),
            ["TileHeight"] = JsonSerializer.SerializeToElement(TileHeight),
            ["CurrentFrame"] = JsonSerializer.SerializeToElement(FrameAtOffset(offset, timelineFps))
        };
        for (var index = 0; index < FrameCount; index++)
        {
            var offset = (int)(((long)index * timelineFps + FramesPerSecond - 1) / FramesPerSecond);
            frames.Add(insertionFrame + offset, Values(offset));
        }
        foreach (var pose in poses.Where(pose => pose.Frame >= insertionFrame && pose.Frame <= end))
        {
            if (pose.Locked)
                throw new InvalidOperationException($"Keyframe {pose.Frame} is locked. Unlock it before generating this sequence.");
            frames[pose.Frame] = Values(pose.Frame - insertionFrame);
        }
        // A hold key preserves sprite timing without changing a shared pose's interpolation for other children.
        var boundaries = frames.Keys.Append(end + 1).ToArray();
        var existing = poses.ToDictionary(pose => pose.Frame);
        for (var index = 1; index < boundaries.Length; index++)
        {
            var previous = boundaries[index - 1];
            var boundary = boundaries[index];
            if (boundary - previous > 1 && existing.TryGetValue(previous, out var pose) && pose.Interpolate)
                frames[boundary - 1] = Values(boundary - 1 - insertionFrame);
        }
        return frames;
    }
}
