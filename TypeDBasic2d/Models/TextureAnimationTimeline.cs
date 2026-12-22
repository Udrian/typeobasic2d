using Avalonia.Controls;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeDBasic2d.View.Dialogs;
using TypeDCore.Models.Data.Hooks;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeDBasic2d.Models;

internal sealed class TextureAnimationTimeline : IDisposable
{
    private readonly Project _project;
    private readonly IHookModel _hooks;
    private readonly ILogModel _log;
    private readonly Action<TimelineChildContextMenuHook> _menuHandler;
    private readonly HashSet<Window> _dialogs = new();
    private bool _disposed;

    internal TextureAnimationTimeline(Project project, IResourceModel resources)
    {
        _project = project;
        _hooks = resources.Get<IHookModel>();
        _log = resources.Get<ILogModel>();
        _menuHandler = PopulateMenu;
        _hooks.AddHook(_menuHandler);
    }

    private void PopulateMenu(TimelineChildContextMenuHook hook)
    {
        if (_disposed || !ReferenceEquals(hook.Project, _project) || hook.Target?.Component is not { } component)
            return;
        var type = component;
        while (type != null && type.FullName != typeof(DrawableTexture).FullName)
            type = type.BaseInheritedComponent;
        if (type == null) return;
        var animation = component.ParentComponent;
        var clip = animation?.Properties.FirstOrDefault(property => property.Name == "Clip");
        var item = new MenuItem
        {
            Header = "Generate tile animation...",
            IsEnabled = !component.Removed && clip != null && !animation.IsPropertyReadOnly(clip)
                && new[] { "TileWidth", "TileHeight", "CurrentFrame" }.All(name =>
                    component.Properties.Any(property => property.Name == name && !property.ReadOnly && !property.Hidden && property.GenerateCode))
        };
        item.Click += async (_, _) =>
        {
            if (_disposed) return;
            hook.Timeline.Pause();
            var dialog = new TextureTileAnimationDialog(_project, hook.Timeline, hook.Layer, hook.Target, _log);
            _dialogs.Add(dialog);
            try { await dialog.ShowDialog<bool>(hook.Owner); }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                _log.Log($"Could not open tile animation dialog: {exception}");
                hook.Timeline.Status = $"Animation error: {exception.Message}";
                dialog.Close(false);
            }
            finally { _dialogs.Remove(dialog); }
        };
        hook.Items.Add(item);
    }

    public void Dispose()
    {
        _disposed = true;
        _hooks.RemoveHook(_menuHandler);
        foreach (var dialog in _dialogs.ToArray()) dialog.Close(false);
        _dialogs.Clear();
    }
}
