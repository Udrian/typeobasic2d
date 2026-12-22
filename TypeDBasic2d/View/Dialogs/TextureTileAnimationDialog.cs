using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeDBasic2d.Models.Data;
using TypeDCore.ViewModel.Panels;

namespace TypeDBasic2d.View.Dialogs;

internal sealed class TextureTileAnimationDialog : Window
{
    private readonly TimelinePanelViewModel _timeline;
    private readonly TimelineLayer _layer;
    private readonly TimelineLayerTarget _target;
    private readonly ILogModel _log;
    private readonly int _insertionFrame;
    private readonly int _timelineFps;
    private readonly NumericUpDown _width = Number("TileWidthInput", 1);
    private readonly NumericUpDown _height = Number("TileHeightInput", 1);
    private readonly NumericUpDown _start = Number("StartingTileInput", 0);
    private readonly NumericUpDown _count = Number("TileFrameCountInput", 1);
    private readonly NumericUpDown _fps = Number("TileFpsInput", 1);
    private readonly TextBlock _error = new() { Name = "TileAnimationError", Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _summary = new() { Name = "TileAnimationSummary", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _frame = new() { Name = "TilePreviewFrame", HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _confirm = new() { Name = "ConfirmTileAnimation", Content = "Confirm", IsEnabled = false };
    private readonly TilePreview _preview = new() { Name = "TileAnimationPreview", MinHeight = 120 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();
    private Bitmap _bitmap;
    private TextureTileSequence _sequence;
    private bool _closed;

    internal TextureTileAnimationDialog(Project project, TimelinePanelViewModel timeline, TimelineLayer layer,
        TimelineLayerTarget target, ILogModel log)
    {
        _timeline = timeline;
        _layer = layer;
        _target = target;
        _log = log;
        _insertionFrame = timeline.CurrentFrame;
        _timelineFps = timeline.FramesPerSecond;
        Title = $"Generate tile animation: {target.Name}";
        Width = 560;
        Height = 620;
        MinWidth = 440;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var fields = new Grid { ColumnDefinitions = new ColumnDefinitions("*,140"), RowSpacing = 4 };
        var inputs = new[] { _width, _height, _start, _count, _fps };
        var labels = new[] { "Tile width (pixels)", "Tile height (pixels)", "Starting tile (zero-based)", "Number of frames", "Tile FPS" };
        for (var index = 0; index < inputs.Length; index++)
        {
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = labels[index], VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, index);
            fields.Children.Add(label);
            Grid.SetRow(inputs[index], index);
            Grid.SetColumn(inputs[index], 1);
            fields.Children.Add(inputs[index]);
        }
        var cancel = new Button { Name = "CancelTileAnimation", Content = "Cancel" };
        cancel.Click += (_, _) => Close(false);
        _confirm.Click += (_, _) => Confirm();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _confirm }
        };
        var preview = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 4 };
        preview.Children.Add(new Border { Background = Brushes.Black, Child = _preview, ClipToBounds = true });
        Grid.SetRow(_frame, 1);
        preview.Children.Add(_frame);
        var content = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto,Auto"), RowSpacing = 8 };
        content.Children.Add(fields);
        Grid.SetRow(preview, 1);
        content.Children.Add(preview);
        Grid.SetRow(_summary, 2);
        content.Children.Add(_summary);
        Grid.SetRow(_error, 3);
        content.Children.Add(_error);
        Grid.SetRow(buttons, 4);
        content.Children.Add(buttons);
        Content = content;
        try
        {
            var path = target.Component.Properties.Single(property => property.Name == "Texture").Value as string;
            if (string.IsNullOrWhiteSpace(path))
                throw new InvalidOperationException("Assign a texture to this child before generating a tile animation.");
            using var stream = File.OpenRead(Path.Combine(project.ProjectContentPath, path));
            _bitmap = new Bitmap(stream);
            _preview.Bitmap = _bitmap;
            int Setting(string name) => target.Component.Properties.Single(property => property.Name == name).Value is int value
                ? value : throw new InvalidOperationException($"The child's {name} property is not an integer.");
            var width = Setting("TileWidth");
            var height = Setting("TileHeight");
            _width.Value = width > 0 ? width : _bitmap.PixelSize.Width;
            _height.Value = height > 0 ? height : _bitmap.PixelSize.Height;
            _start.Value = Setting("CurrentFrame");
            _count.Value = 1;
            _count.Maximum = 36001;
            _fps.Maximum = _timelineFps;
            _fps.Value = _timelineFps;
            foreach (var input in inputs)
                input.PropertyChanged += (_, change) =>
                {
                    if (change.Property == NumericUpDown.ValueProperty) UpdateConfiguration();
                };
            UpdateConfiguration();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Report(exception);
        }
        _timer.Tick += (_, _) => AdvancePreview(_clock.Elapsed.TotalSeconds);
        Opened += (_, _) => RestartPreview();
        Closed += (_, _) =>
        {
            _closed = true;
            StopPreview();
            _preview.Bitmap = null;
            _bitmap?.Dispose();
        };
    }

    private static NumericUpDown Number(string name, int minimum) => new()
    {
        Name = name, Minimum = minimum, Maximum = int.MaxValue, Increment = 1, FormatString = "0"
    };

    private static int Integer(NumericUpDown input)
    {
        if (input.Value is not { } value || value != decimal.Truncate(value))
            throw new ArgumentException("Enter a whole number in every field.");
        return checked((int)value);
    }

    private void UpdateConfiguration()
    {
        _confirm.IsEnabled = false;
        _sequence = null;
        try
        {
            var sequence = new TextureTileSequence(Integer(_width), Integer(_height), Integer(_start), Integer(_count), Integer(_fps));
            var end = sequence.Validate(_bitmap.PixelSize, _timelineFps, _insertionFrame);
            var poses = DestinationPoses();
            sequence.CreateFrames(poses, _bitmap.PixelSize, _timelineFps, _insertionFrame);
            _sequence = sequence;
            _error.Text = "";
            _summary.Text = $"Insert at timeline frame {_insertionFrame} through {end} " +
                $"({sequence.DurationFrames(_timelineFps) / (double)_timelineFps:0.###} s). Timeline stays at {_timelineFps} FPS.\n" +
                "Unlocked keys are merged; other children and interpolation are preserved. Timing uses whole timeline frames.";
            _confirm.IsEnabled = true;
            RestartPreview();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            _error.Text = exception.Message;
            _summary.Text = "";
            _frame.Text = "";
            _preview.Source = default;
            _preview.InvalidateVisual();
            StopPreview();
        }
    }

    private IReadOnlyList<TypeOEngine.Typedeaf.Core.Entities.Drawables.AnimationKeyframe> DestinationPoses()
    {
        if (!ReferenceEquals(_timeline.SelectedLayer, _layer) || !_timeline.Layers.Contains(_layer)
            || !_layer.Targets.Contains(_target) || _target.Component.Removed
            || _timeline.FramesPerSecond != _timelineFps)
            throw new InvalidOperationException("The timeline or child changed. Close this dialog and try again.");
        var animation = _target.Component.ParentComponent;
        var clip = animation?.Properties.FirstOrDefault(property => property.Name == "Clip");
        if (clip == null || animation.Removed || animation.IsPropertyReadOnly(clip))
            throw new InvalidOperationException("The animation is read-only or is no longer available.");
        return _timeline.ExportClip().Layers[_timeline.Layers.IndexOf(_layer)].Keyframes;
    }

    private void RestartPreview()
    {
        _clock.Restart();
        AdvancePreview(0);
        if (_sequence != null && IsVisible) _timer.Start();
    }

    internal void AdvancePreview(double elapsedSeconds)
    {
        if (_closed || _sequence == null) return;
        var offset = (int)(elapsedSeconds * _timelineFps % _sequence.DurationFrames(_timelineFps));
        var frame = _sequence.FrameAtOffset(offset, _timelineFps);
        _preview.Source = _sequence.SourceRectangle(frame, _bitmap.PixelSize);
        _preview.InvalidateVisual();
        _frame.Text = $"Tile {frame} | {frame - _sequence.StartingFrame + 1} / {_sequence.FrameCount}";
    }

    internal void StopPreview()
    {
        _timer.Stop();
        _clock.Stop();
    }

    private void Confirm()
    {
        try
        {
            if (_sequence == null) throw new InvalidOperationException("Correct the tile animation settings before confirming.");
            var frames = _sequence.CreateFrames(DestinationPoses(), _bitmap.PixelSize, _timelineFps, _insertionFrame);
            var end = _sequence.Validate(_bitmap.PixelSize, _timelineFps, _insertionFrame);
            _timeline.MergeTargetKeyframes(_layer, _target, frames, Math.Max(1, end));
            Close(true);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.Text.Json.JsonException or NotSupportedException)
        {
            Report(exception);
        }
    }

    private void Report(Exception exception)
    {
        _error.Text = exception.Message;
        _log.Log($"Tile animation generation failed: {exception}");
        _confirm.IsEnabled = false;
    }

    private sealed class TilePreview : Control
    {
        internal Bitmap Bitmap { get; set; }
        internal Rect Source { get; set; }
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if (Bitmap == null || Source.Width <= 0 || Source.Height <= 0) return;
            var scale = Math.Min(Bounds.Width / Source.Width, Bounds.Height / Source.Height);
            var size = new Size(Source.Width * scale, Source.Height * scale);
            context.DrawImage(Bitmap, Source, new Rect(new Point((Bounds.Width - size.Width) / 2, (Bounds.Height - size.Height) / 2), size));
        }
    }
}
