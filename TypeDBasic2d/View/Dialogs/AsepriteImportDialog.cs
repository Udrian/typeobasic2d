using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using TypeD.Helpers;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeDBasic2d.Models;
using TypeDBasic2d.Models.Data;

namespace TypeDBasic2d.View.Dialogs;

internal sealed class AsepriteImportDialog : Window
{
    private readonly Project _project;
    private readonly IResourceModel _resources;
    private readonly Func<string, Component> _resolveOpen;
    private readonly ComboBox _imports = new() { Name = "AsepriteImportTarget", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _layout = new()
    {
        Name = "AsepriteLayout", SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch,
        ItemsSource = new[] { "One AnimationEntity component per tag", "One AnimationEntity with a layer and drawable per tag" }
    };
    private readonly TextBox _json = new() { Name = "AsepriteJsonPath", PlaceholderText = "Choose an Aseprite JSON export" };
    private readonly TextBox _image = new() { Name = "AsepriteImagePath", PlaceholderText = "Choose its sprite-sheet image" };
    private readonly TextBox _prefix = new() { Name = "AsepriteNamePrefix" };
    private readonly TextBox _namespace = new() { Name = "AsepriteNamespace" };
    private readonly TextBlock _error = new() { Name = "AsepriteImportError", Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _review = new() { Name = "AsepriteImportSummary", TextWrapping = TextWrapping.Wrap };
    private readonly Button _next = new() { Name = "AsepriteReview", Content = "Review import" };
    private readonly Button _back = new() { Name = "AsepriteBack", Content = "Back", IsVisible = false };
    private readonly Button _cancel = new() { Name = "AsepriteCancel", Content = "Cancel" };
    private readonly StackPanel _fields = new() { Spacing = 6 };
    private AsepriteSheet _sheet;
    private AsepriteImportRecord _options;
    private string _reviewedJson;
    private DateTime _imageWriteTime;
    private long _imageLength;
    private bool _reviewing;
    private bool _busy;

    internal AsepriteImportDialog(Project project, IResourceModel resources, Func<string, Component> resolveOpen,
        string selectedComponent = null)
    {
        _project = project;
        _resources = resources;
        _resolveOpen = resolveOpen;
        Title = "Import Aseprite animation";
        Width = 700;
        Height = 680;
        MinWidth = 540;
        MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _prefix.Text = "Sprite";
        _namespace.Text = CSharpIdentifier.Sanitize(project.ProjectName) + ".Animations";
        _fields.Children.Add(new TextBlock
        {
            Text = "1. Choose files and layout.  2. Review and import.\nUpdate a saved import to preserve component and drawable identities.",
            TextWrapping = TextWrapping.Wrap
        });
        Field("Import target", _imports);
        FileField("Aseprite JSON", _json, true);
        FileField("Sprite-sheet image", _image, false);
        Field("Component name prefix", _prefix);
        Field("Namespace", _namespace);
        Field("Tag layout", _layout);
        _fields.Children.Add(new TextBlock
        {
            Text = "An existing import keeps its original layout and names. Create a new import to use a different layout.\n" +
                "Packed, trimmed and rotated frames are expanded into a project-owned, uniform sprite sheet.",
            TextWrapping = TextWrapping.Wrap
        });
        var records = new List<object> { "Create a new import" };
        try
        {
            if (Directory.Exists(AsepriteImport.RecordDirectory(project)))
                records.AddRange(Directory.EnumerateFiles(AsepriteImport.RecordDirectory(project), "*.json")
                    .OrderBy(path => path).Select(AsepriteImport.ReadRecord));
        }
        catch (Exception exception) when (IsImportError(exception))
        {
            Report(exception);
            _next.IsEnabled = false;
        }
        _imports.ItemsSource = records;
        _imports.SelectionChanged += (_, _) => SelectImport();
        _imports.SelectedItem = records.OfType<AsepriteImportRecord>()
            .FirstOrDefault(record => record.Entries.Any(entry => entry.Component == selectedComponent)) ?? records[0];
        _next.Click += async (_, _) => await Next();
        _back.Click += (_, _) => ShowFields();
        _cancel.Click += (_, _) => Close(false);
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _cancel, _back, _next }
        };
        var body = new StackPanel { Spacing = 12, Children = { _fields, _review } };
        var content = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto,Auto"), RowSpacing = 12 };
        content.Children.Add(new ScrollViewer { Content = body });
        Grid.SetRow(_error, 1);
        content.Children.Add(_error);
        Grid.SetRow(buttons, 2);
        content.Children.Add(buttons);
        Content = content;
    }

    private void Field(string label, Control control)
    {
        _fields.Children.Add(new TextBlock { Text = label });
        _fields.Children.Add(control);
    }

    private void FileField(string label, TextBox input, bool json)
    {
        var browse = new Button { Content = "Browse...", Name = json ? "BrowseAsepriteJson" : "BrowseAsepriteImage" };
        browse.Click += async (_, _) =>
        {
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = json ? "Select Aseprite JSON" : "Select sprite-sheet image", AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType(json ? "Aseprite JSON" : "Images")
                    {
                        Patterns = json ? new[] { "*.json" } : new[] { "*.png", "*.bmp", "*.jpg", "*.jpeg", "*.webp" }
                    } }
                });
                if (files.Count == 0) return;
                input.Text = files[0].TryGetLocalPath()
                    ?? throw new InvalidDataException("Choose a local file.");
                if (json)
                {
                    var sheet = AsepriteSheet.Parse(File.ReadAllText(input.Text));
                    var imageName = Path.GetFileName(sheet.ImageName);
                    if (!string.IsNullOrEmpty(imageName))
                    {
                        var suggested = Path.Combine(Path.GetDirectoryName(input.Text), imageName);
                        if (File.Exists(suggested)) _image.Text = suggested;
                    }
                    if (_imports.SelectedItem is not AsepriteImportRecord)
                        _prefix.Text = CSharpIdentifier.Sanitize(Path.GetFileNameWithoutExtension(input.Text));
                }
                _error.Text = "";
            }
            catch (Exception exception) when (IsImportError(exception)) { Report(exception); }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(input);
        Grid.SetColumn(browse, 1);
        row.Children.Add(browse);
        Field(label, row);
    }

    private void SelectImport()
    {
        var saved = _imports.SelectedItem as AsepriteImportRecord;
        _layout.IsEnabled = _prefix.IsEnabled = _namespace.IsEnabled = saved == null;
        if (saved == null) return;
        _prefix.Text = saved.Prefix;
        _namespace.Text = saved.Namespace;
        _layout.SelectedIndex = saved.Layers ? 1 : 0;
        _json.Text = saved.JsonPath;
        _image.Text = saved.ImagePath;
    }

    private async Task Next()
    {
        try
        {
            _error.Text = "";
            if (!_reviewing)
            {
                _reviewedJson = File.ReadAllText(_json.Text ?? "");
                _sheet = AsepriteSheet.Parse(_reviewedJson);
                var info = new FileInfo(_image.Text ?? "");
                using (var bitmap = new Avalonia.Media.Imaging.Bitmap(info.FullName))
                    if (bitmap.PixelSize != _sheet.ImageSize)
                        throw new InvalidDataException($"The image is {bitmap.PixelSize}; JSON declares {_sheet.ImageSize}.");
                _imageWriteTime = info.LastWriteTimeUtc;
                _imageLength = info.Length;
                var saved = _imports.SelectedItem as AsepriteImportRecord;
                _options = saved == null ? new AsepriteImportRecord() :
                    JsonSerializer.Deserialize<AsepriteImportRecord>(JsonSerializer.Serialize(saved));
                _options.Prefix = _prefix.Text?.Trim();
                _options.Namespace = _namespace.Text?.Trim();
                _options.Layers = _layout.SelectedIndex == 1;
                _options.JsonPath = Path.GetFullPath(_json.Text);
                _options.ImagePath = info.FullName;
                var plan = AsepriteImport.Prepare(_project, _resources, _sheet, _options, _resolveOpen);
                _review.Text = plan.Summary + "\n\nImport saves the project and copies the original JSON beside the normalized PNG in content. " +
                    "Original files are not changed. Previous imported JSON and images are retained for existing references.";
                _fields.IsVisible = false;
                _back.IsVisible = true;
                _next.Content = "Import and save";
                _reviewing = true;
                return;
            }
            var imageInfo = new FileInfo(_options.ImagePath);
            if (File.ReadAllText(_options.JsonPath) != _reviewedJson
                || imageInfo.LastWriteTimeUtc != _imageWriteTime || imageInfo.Length != _imageLength)
                throw new InvalidOperationException("The source files changed. Go back and review the import again.");
            // Revalidate against live components rather than applying a stale review snapshot.
            var currentPlan = AsepriteImport.Prepare(_project, _resources, _sheet, _options, _resolveOpen);
            SetBusy(true);
            await AsepriteImport.Commit(_project, _resources, _sheet, currentPlan, _options.ImagePath);
            SetBusy(false);
            Close(true);
        }
        catch (Exception exception) when (IsImportError(exception))
        {
            var saving = _busy;
            SetBusy(false);
            Report(exception);
            if (saving)
            {
                _error.Text += "\nThe import did not finish. Check the project and log before retrying; some files or components may have been saved.";
                _next.IsEnabled = false;
                _back.IsEnabled = false;
            }
        }
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _next.IsEnabled = _back.IsEnabled = _cancel.IsEnabled = !busy;
    }

    private void ShowFields()
    {
        _reviewing = false;
        _fields.IsVisible = true;
        _back.IsVisible = false;
        _review.Text = "";
        _error.Text = "";
        _next.Content = "Review import";
    }

    private void Report(Exception exception)
    {
        _error.Text = exception.Message;
        _resources.Get<ILogModel>().Log($"Aseprite import failed: {exception}");
    }

    internal static bool IsImportError(Exception exception) => exception is IOException or UnauthorizedAccessException
        or ArgumentException or InvalidOperationException or JsonException or NotSupportedException or OverflowException;
}
