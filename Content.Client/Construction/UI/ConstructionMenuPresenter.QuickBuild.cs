using System.Linq;
using System.Numerics;
using System.Threading;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.MenuBar.Widgets;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Input;
using Content.Shared.Stacks;
using Robust.Client.Input;
using Robust.Shared.Input;
using Robust.Shared.Prototypes;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Client.Construction.UI;

internal sealed partial class ConstructionMenuPresenter
{
    [Dependency] private IInputManager _input = default!;

    private bool _compact;
    private bool _cataloguePositioned;
    private Vector2? _wheelPosition;
    private CancellationTokenSource? _pendingHold;
    private bool _held;
    private bool _restoreWheel;

    private bool WindowOpen
    {
        get => _constructionView.IsOpen || _recentView.IsOpen;
        set
        {
            if (!value || !CraftingAvailable)
            {
                CancelHold();
                _recentView.Close();
                _constructionView.Close();
                return;
            }

            if (_compact)
            {
                _held = false;
                RefreshWheel();
                if (_wheelPosition is { } position)
                {
                    _recentView.Open();
                    _recentView.MoveWithinScreen(position);
                }
                else
                    _recentView.OpenCenteredLeft();
            }
            else
            {
                if (_selected != null)
                    PopulateInfo(_selected);

                _constructionView.CompactButton.Text = _input.TryGetKeyBinding(ContentKeyFunctions.OpenCraftingMenu, out var binding)
                    ? Loc.GetString("moshpit-construction-wheel-shortcut", ("key", binding.GetKeyString()))
                    : Loc.GetString("moshpit-construction-compact");
                _constructionView.CompactButton.ToolTip = Loc.GetString("moshpit-construction-compact-hint");
                if (_constructionView.IsOpen)
                    _constructionView.MoveToFront();
                else if (_cataloguePositioned)
                    _constructionView.Open();
                else
                {
                    _constructionView.OpenCenteredLeft();
                    _cataloguePositioned = true;
                }
            }

            SyncHudButton();
        }
    }

    private void InitializeQuickBuild()
    {
        _constructionView.OnClose += SyncHudButton;
        _recentView.OnClose += () =>
        {
            if (!_held)
                _wheelPosition = _recentView.Position;
            _held = false;
            SyncHudButton();
        };
        _constructionView.CompactButton.OnPressed += _ =>
        {
            _constructionView.Close();
            _compact = true;
            WindowOpen = true;
        };
        _recentView.ExpandButton.OnPressed += _ =>
        {
            _recentView.Close();
            _compact = false;
            WindowOpen = true;
        };
        _constructionView.QuickBuildToggle.OnToggled += args => SetQuickBuild(args.Pressed);
        _recentView.QuickBuildToggle.OnToggled += args => SetQuickBuild(args.Pressed);
        _recentView.BuildRequested += BuildRecent;
        _recentView.PinToggled += index => _constructionSystem?.ToggleBuildPin(index);
    }

    private void SyncHudButton()
    {
        if (_uiManager.GetActiveUIWidgetOrNull<GameTopMenuBar>() is { } bar)
            bar.CraftingButton.Pressed = WindowOpen;
    }

    private void SetQuickBuild(bool enabled)
    {
        if (_constructionSystem == null)
            return;

        _constructionSystem.QuickBuild = enabled;
        _constructionView.QuickBuildToggle.SetQuickBuild(enabled);
        _recentView.QuickBuildToggle.SetQuickBuild(enabled);
        if (_selected != null && _constructionView.IsOpen)
            PopulateInfo(_selected);
    }

    private void OnCraftingKeyChanged(BoundKeyState state)
    {
        if (state == BoundKeyState.Down)
        {
            if (!CraftingAvailable)
                return;

            CancelHold();
            _pendingHold = new CancellationTokenSource();
            Timer.Spawn(300, OpenHeldWheel, _pendingHold.Token);
        }
        else if (_pendingHold != null)
        {
            CancelHold();
            WindowOpen = !WindowOpen;
        }
        else if (_held)
        {
            if (_restoreWheel && _wheelPosition is { } position)
            {
                _recentView.MoveWithinScreen(position);
                _held = false;
            }
            else
                _recentView.Close();
        }
    }

    private void CancelHold()
    {
        _pendingHold?.Cancel();
        _pendingHold?.Dispose();
        _pendingHold = null;
    }

    private void OpenHeldWheel()
    {
        CancelHold();
        if (!CraftingAvailable || _uiManager.WindowRoot.Children.OfType<RadialMenu>().Any())
            return;

        _held = true;
        _restoreWheel = _recentView.IsOpen;
        if (_restoreWheel)
            _wheelPosition = _recentView.Position;

        RefreshWheel();
        _recentView.OpenCenteredAt(_input.MouseScreenPosition.Position / _uiManager.WindowRoot.PixelSize);
        _recentView.MoveToFront();
        SyncHudButton();
    }

    private void OnRecentBuildsChanged()
    {
        if (_recentView.IsOpen)
            RefreshWheel();
    }

    private bool CanShowRecipe(ConstructionPrototype recipe)
    {
        return !recipe.Hide && _playerManager.LocalSession != null && _playerManager.LocalEntity is { } user
            && !_whitelistSystem.IsWhitelistFail(recipe.EntityWhitelist, user);
    }

    private void RefreshWheel()
    {
        if (_constructionSystem == null)
            return;

        var empty = true;
        for (var i = 0; i < _constructionSystem.RecentBuilds.Count; i++)
        {
            var (id, pinned) = _constructionSystem.RecentBuilds[i];
            if (id != null && _prototypeManager.TryIndex(id, out ConstructionPrototype? recipe) && CanShowRecipe(recipe)
                && _constructionSystem.TryGetRecipePrototype(id, out var targetId)
                && _prototypeManager.TryIndex(targetId, out EntityPrototype? target))
            {
                _recentView.SetSlot(i, recipe, target, pinned, MaterialCost(recipe));
                empty = false;
            }
            else
                _recentView.SetSlot(i, null, null, false);
        }
        _recentView.EmptyLabel.Visible = empty;
    }

    // Frame contents depend on the chosen board. Show only the fixed recipe costs here.
    private string MaterialCost(ConstructionPrototype recipe)
    {
        var graph = _prototypeManager.Index(recipe.Graph);
        if (!graph.TryPath(recipe.StartNode, recipe.TargetNode, out var path))
            return string.Empty;

        var costs = new Dictionary<ProtoId<StackPrototype>, int>();
        var node = graph.Nodes[recipe.StartNode];
        foreach (var next in path)
        {
            if (!node.TryGetEdge(next.Name, out var edge))
                return string.Empty;
            foreach (var step in edge.Steps)
            {
                if (step is MaterialConstructionGraphStep material)
                    costs[material.MaterialPrototypeId] = costs.GetValueOrDefault(material.MaterialPrototypeId) + material.Amount;
            }
            node = next;
        }
        var lines = new List<string>();
        foreach (var (type, count) in costs)
        {
            var name = Loc.GetString(_prototypeManager.Index(type).Name, ("amount", count));
            lines.Add($"{count} × {name}");
        }
        return string.Join(", ", lines);
    }

    private void BuildRecent(int index)
    {
        if (_constructionSystem?.RecentBuilds[index].PrototypeId is not { } id
            || !_prototypeManager.TryIndex(id, out ConstructionPrototype? recipe) || !CanShowRecipe(recipe))
            return;

        if (recipe.Type == ConstructionType.Item)
        {
            _constructionSystem.TryStartItemConstruction(id);
            return;
        }

        // Keep the catalogue's selection and brush in sync, preserving filters where possible.
        if (!TrySelectRecentStructure(recipe))
        {
            _constructionView.ResetRecipeFilters();
            if (!TrySelectRecentStructure(recipe))
                return;
        }

        // Selecting a recipe already replaces an active brush in OnViewRecipeSelected.
        if (_placementManager.Hijack is not ConstructionPlacementHijack hijack || hijack.CurrentPrototype != recipe)
            UpdateGhostPlacement();
    }

    private bool TrySelectRecentStructure(ConstructionPrototype recipe)
    {
        if (!_constructionView.GridViewButtonPressed)
            return _constructionView.TrySelectListViewButton(recipe.ID);

        if (!_gridRecipeButtons.TryGetValue(recipe.ID, out var button))
            return false;

        OnGridViewButtonToggled(recipe, button);
        return true;
    }
}
