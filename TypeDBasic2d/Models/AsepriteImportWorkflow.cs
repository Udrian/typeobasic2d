using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Interfaces;
using TypeD.ViewModel;
using TypeDBasic2d.View.Dialogs;

namespace TypeDBasic2d.Models;

internal sealed class AsepriteImportWorkflow : IDisposable
{
    private readonly Project _project;
    private readonly IResourceModel _resources;
    private readonly IHookModel _hooks;
    private readonly Dictionary<string, Component> _opened = new(StringComparer.Ordinal);
    private readonly IDisposable _registration;
    private AsepriteImportDialog _dialog;
    private bool _disposed;

    internal AsepriteImportWorkflow(Project project, IResourceModel resources)
    {
        _project = project;
        _resources = resources;
        _hooks = resources.Get<IHookModel>();
        _hooks.AddHook<ComponentTypeBrowserContextMenuOpenedHook>(BrowserMenu);
        _hooks.AddHook<ComponentContextMenuHook>(ComponentMenu);
        _hooks.AddHook<OpenComponentHook>(Opened);
        _hooks.AddHook<CloseComponentHook>(Closed);
        _registration = resources.Get<IEditorCommandRegistry>().Register(
            "animation.import-aseprite", "Import Aseprite animation...",
            "Create animation components from an Aseprite JSON export, or update an earlier import.",
            "global", "", _ => _ = Show(), _ => !_disposed && !_project.IsClosing && _dialog == null,
            () => project);
    }

    private void Opened(OpenComponentHook hook)
    {
        if (ReferenceEquals(hook.Project, _project)) _opened[hook.Component.FullName] = hook.Component;
    }

    private void Closed(CloseComponentHook hook)
    {
        if (ReferenceEquals(hook.Project, _project)) _opened.Remove(hook.Component.FullName);
    }

    private Component ResolveOpen(string name)
    {
        if (_opened.TryGetValue(name, out var component)) return component;
        var selection = _resources.Get<INodeSelectionModel>();
        return ReferenceEquals(selection.Project, _project) && selection.OpenedComponent?.FullName == name
            ? selection.OpenedComponent : null;
    }

    private void BrowserMenu(ComponentTypeBrowserContextMenuOpenedHook hook)
    {
        if (!_disposed && (ReferenceEquals(hook.Node?.Tree, _project.ComponentTree)
            || (hook.Node == null && ReferenceEquals(_resources.Get<INodeSelectionModel>().Project, _project))))
            hook.Menu.Items.Add(new TypeD.View.MenuItem("_Import Aseprite animation...", _ => _ = Show((hook.Node?.Item as Component)?.FullName)));
    }

    private void ComponentMenu(ComponentContextMenuHook hook)
    {
        if (!_disposed && ReferenceEquals(hook.Project, _project) && hook.Menu != null)
            hook.Menu.Items.Add(new TypeD.View.MenuItem("_Import/update Aseprite animation...",
                _ => _ = Show(hook.OpenedComponent?.FullName)));
    }

    private async Task Show(string selectedComponent = null)
    {
        if (_disposed || _project.IsClosing || _dialog != null) return;
        try
        {
            _dialog = new AsepriteImportDialog(_project, _resources, ResolveOpen, selectedComponent);
            await _dialog.ShowDialog<bool>(ViewModelBase.MainWindow);
        }
        catch (Exception exception) when (AsepriteImportDialog.IsImportError(exception))
        {
            _resources.Get<ILogModel>().Log($"Could not open Aseprite import wizard: {exception}");
        }
        finally
        {
            _dialog?.Close(false);
            _dialog = null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _registration.Dispose();
        _hooks.RemoveHook<ComponentTypeBrowserContextMenuOpenedHook>(BrowserMenu);
        _hooks.RemoveHook<ComponentContextMenuHook>(ComponentMenu);
        _hooks.RemoveHook<OpenComponentHook>(Opened);
        _hooks.RemoveHook<CloseComponentHook>(Closed);
        _dialog?.Close(false);
        _opened.Clear();
    }
}
