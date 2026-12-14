using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using VlcAlHulm.Settings;
using Windows.Foundation;
using Windows.System;

namespace VlcAlHulm.Controls;

/// <summary>One row of a <see cref="MenuSheet"/>; <see cref="Separator"/> draws the 1px divider.</summary>
internal sealed record MenuEntry(
    string Label,
    string? Glyph = null,
    string? Shortcut = null,
    Action? Invoke = null,
    Func<IReadOnlyList<MenuEntry>>? Submenu = null,
    bool Checked = false,
    bool Enabled = true,
    string? Tooltip = null)
{
    public static MenuEntry Separator { get; } = new("—");
    public bool IsSeparator => ReferenceEquals(this, Separator);
}

/// <summary>
/// The menus of the Figma file ("menu" 6062:13354 and "right-click menu" 6065:13616):
/// #191919 (Dark/BG/A3 Transparent over its blur), radius 10, 4px inside, 48px rows of
/// a 24px icon, the label (FG/A2) and the shortcut on the right (FG/A3) or a chevron
/// for a submenu. Built as a Flyout so it keeps Windows' own light dismiss and shadow.
/// </summary>
internal sealed class MenuSheet
{
    private readonly FrameworkElement _owner;
    private readonly MenuSheet? _parent;
    private readonly Flyout _flyout;
    private readonly bool _accentIcons;
    private MenuSheet? _child;
    private Button? _childRow;

    private MenuSheet(FrameworkElement owner, IReadOnlyList<MenuEntry> entries, double width, MenuSheet? parent, bool accentIcons)
    {
        _owner = owner;
        _parent = parent;
        _accentIcons = accentIcons;
        _flyout = new Flyout
        {
            FlyoutPresenterStyle = PresenterStyle(owner),
            ShouldConstrainToRootBounds = false,
            Content = Build(entries, width),
        };
        _flyout.Closed += (_, _) => _child?._flyout.Hide();
    }

    /// <summary>
    /// Opens a menu under <paramref name="target"/>, or at <paramref name="point"/> inside it.
    /// <paramref name="accentIcons"/>: the library's file and playlist menus draw their icons in the accent.
    /// </summary>
    public static MenuSheet ShowAt(FrameworkElement owner, FrameworkElement target, IReadOnlyList<MenuEntry> entries,
                                   double width, Point? point = null, bool accentIcons = false)
    {
        var sheet = new MenuSheet(owner, entries, width, null, accentIcons);
        var options = point is { } p
            ? new FlyoutShowOptions { Position = p, Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft, ShowMode = FlyoutShowMode.Standard }
            : new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft, ShowMode = FlyoutShowMode.Standard };
        // Opened with the mouse, the button gets its focus back without the keyboard ring when the menu
        // closes, Esc included (plan 1, note 7: the ring stayed on and looked like a lit button).
        if (target is Control { FocusState: FocusState.Pointer } button)
        {
            sheet._flyout.Closed += (_, _) => button.DispatcherQueue.EnqueueGuarded(() =>
            {
                if (button.FocusState == FocusState.Keyboard) button.Focus(FocusState.Pointer);
            });
        }
        sheet._flyout.ShowAt(target, options);
        return sheet;
    }

    /// <summary>Closes this menu and every menu it was opened from.</summary>
    public void CloseAll()
    {
        // Innermost first: hiding a menu while its submenu is still open can leave the
        // submenu's light-dismiss layer behind, which then swallows the next click.
        var root = this;
        while (root._parent is not null) root = root._parent;
        var chain = new List<MenuSheet>();
        for (var sheet = root; sheet is not null; sheet = sheet._child) chain.Add(sheet);
        for (var i = chain.Count - 1; i >= 0; i--) chain[i]._flyout.Hide();
    }

    private static Style PresenterStyle(FrameworkElement owner)
    {
        var style = new Style(typeof(FlyoutPresenter));
        style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(4)));
        // Figma: BG/A3 Transparent (95%) over a 50px background blur. A popup can't blur what is
        // behind it, so the solid colour that blur settles on is used instead.
        style.Setters.Add(new Setter(Control.BackgroundProperty, Ui.B(owner, "BG.A4")));
        style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
        style.Setters.Add(new Setter(Control.CornerRadiusProperty, new CornerRadius(10)));
        style.Setters.Add(new Setter(FrameworkElement.MinWidthProperty, 0d));
        style.Setters.Add(new Setter(FrameworkElement.MaxWidthProperty, 2000d));
        style.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 0d));
        style.Setters.Add(new Setter(FrameworkElement.MaxHeightProperty, 2000d));
        style.Setters.Add(new Setter(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto));
        return style;
    }

    private StackPanel Build(IReadOnlyList<MenuEntry> entries, double width)
    {
        var list = new StackPanel { Width = width - 8, XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled };
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                list.Children.Add(new Border { Height = 1, Background = Ui.B(_owner, "Divider.Dim") });
                continue;
            }
            list.Children.Add(Row(entry));
        }
        return list;
    }

    private Button Row(MenuEntry entry)
    {
        var grid = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(24) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto },
            },
        };

        // The icon slot: the entry's own icon, or the accent tick of a chosen option.
        var glyph = entry.Glyph ?? (entry.Checked ? "tick" : null);
        if (glyph is not null)
        {
            grid.Children.Add(new VIcon
            {
                Glyph = glyph,
                Size = entry.Glyph is null ? 20 : 24,
                Foreground = Ui.B(_owner, entry.Glyph is null || entry.Checked || _accentIcons ? "Accent.Main" : "FG.A2"),
            });
        }

        var label = Ui.Text(_owner, entry.Label, entry.Checked ? "Text.Strong" : "FG.A2");
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);

        FrameworkElement? trailing = entry.Submenu is not null
            ? new VIcon { Glyph = "chevron.right", Size = 20, Foreground = Ui.B(_owner, "FG.A3") }
            : entry.Shortcut is { } keys ? Ui.Text(_owner, keys, "FG.A3") : null;
        if (trailing is not null)
        {
            trailing.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(trailing, 2);
            grid.Children.Add(trailing);
        }

        var row = new Button { Style = Ui.S("MenuRow"), Content = grid, IsEnabled = entry.Enabled };
        AutomationProperties.SetName(row, entry.Label);
        if (entry.Shortcut is { } shortcut) AutomationProperties.SetAcceleratorKey(row, shortcut);
        if (entry.Checked) AutomationProperties.SetItemStatus(row, "Selected");
        if (entry.Tooltip is { } tip) ToolTipService.SetToolTip(row, tip);

        row.PointerEntered += (_, _) =>
        {
            if (entry.Submenu is not null) OpenChild(row, entry, focus: false);
            else CloseChild();
        };
        row.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Right && entry.Submenu is not null) { OpenChild(row, entry, focus: true); e.Handled = true; }
            else if (e.Key == VirtualKey.Left && _parent is not null) { _flyout.Hide(); _parent._childRow?.Focus(FocusState.Keyboard); e.Handled = true; }
        };
        row.Click += (_, _) =>
        {
            if (entry.Submenu is not null) { OpenChild(row, entry, focus: true); return; }
            CloseAll();
            entry.Invoke?.Invoke();
        };
        return row;
    }

    private void OpenChild(Button row, MenuEntry entry, bool focus)
    {
        if (_childRow == row && _child is not null)
        {
            if (focus) FocusFirst(_child);
            return;
        }
        CloseChild();
        var items = entry.Submenu!();
        if (items.Count == 0) return;
        _child = new MenuSheet(_owner, items, 260, this, _accentIcons);
        _childRow = row;
        _child._flyout.Opened += (_, _) => { if (focus) FocusFirst(_child); };
        _child._flyout.ShowAt(row, new FlyoutShowOptions
        {
            Placement = FlyoutPlacementMode.RightEdgeAlignedTop,
            ShowMode = focus ? FlyoutShowMode.Standard : FlyoutShowMode.Transient,
        });
    }

    private void CloseChild()
    {
        _child?._flyout.Hide();
        _child = null;
        _childRow = null;
    }

    private static void FocusFirst(MenuSheet? sheet)
    {
        if (sheet?._flyout.Content is StackPanel list && list.Children.OfType<Button>().FirstOrDefault(b => b.IsEnabled) is { } first)
        {
            first.Focus(FocusState.Keyboard);
        }
    }
}
