using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace VlcAlHulm;

/// <summary>
/// The library beside the player (Figma "Player - Music" 4778:25123, the 377px panel next to the rail).
/// In the player a rail section opens it and the same section again closes it. It shows the library
/// page's own state — folder, crumbs, order, search — so browsing here or there is the same thing;
/// "Open in library" (top right) goes to the library page itself.
/// </summary>
public sealed partial class MainWindow
{
    private bool RailLibraryOpen => RailLibrary.Visibility == Visibility.Visible;

    private void InitRailLibrary()
    {
        RailItems.ItemTemplate = (DataTemplate)MediaGrid.Resources["PanelItem"];
        RailItems.ElementPrepared += (_, e) => { StyleMediaItem((Button)e.Element); DecorateMediaItem((Button)e.Element); };
    }

    private void ToggleRailLibrary(Section section)
    {
        if (RailLibraryOpen && _section == section)
        {
            CloseRailLibrary();
            return;
        }
        // The same section keeps the folder the library page was in; another one starts at its root.
        if (_section != section) ShowSection(section);
        RailSearchBox.Text = SearchBox.Text;
        RailSearchRow.Visibility = SearchBox.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RailLibrary.Visibility = Visibility.Visible;
        RefreshRailLibrary();
    }

    private void CloseRailLibrary() => RailLibrary.Visibility = Visibility.Collapsed;

    /// <summary>Called after every change of the library's list (ApplyFilter).</summary>
    private void RefreshRailLibrary()
    {
        if (!RailLibraryOpen) return;
        var list = Shown.ToList();
        RailItems.ItemsSource = list;
        RailCount.Text = list.Count == 1 ? "1 item" : $"{list.Count} items";
        RailEmpty.Text = _emptyText;
        RailEmpty.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RailBack.IsEnabled = BackButton.IsEnabled;
        RailForward.IsEnabled = ForwardButton.IsEnabled;
        RailSort.IsEnabled = SortButton.IsEnabled;
        RailMore.IsEnabled = LibraryMoreButton.IsEnabled;

        // About 197px for the crumbs: the last two, after "..." when there are more (as designed).
        RailCrumbs.Children.Clear();
        var first = Math.Max(0, _crumbs.Count - 2);
        if (first > 0)
        {
            RailCrumbs.Children.Add(CrumbButton("...", _crumbs[first - 1].Path, last: false));
        }
        for (var i = first; i < _crumbs.Count; i++)
        {
            if (RailCrumbs.Children.Count > 0) RailCrumbs.Children.Add(CrumbSeparator());
            var (name, path) = _crumbs[i];
            RailCrumbs.Children.Add(CrumbButton(name, path, last: i == _crumbs.Count - 1, maxWidth: i == _crumbs.Count - 1 ? 80 : 55));
        }
    }

    /// <summary>A new file playing: the rows take the playing / watched colours again, in place.</summary>
    private void RestyleRailItems()
    {
        if (RailItems.ItemsSourceView is not { } items) return;
        for (var i = 0; i < items.Count; i++)
        {
            if (RailItems.TryGetElement(i) is Button row) StyleMediaItem(row);
        }
    }

    private void RailOpenLibrary_Click(object sender, RoutedEventArgs e) => SetMode(Mode.Library);

    private void RailSearch_Click(object sender, RoutedEventArgs e)
    {
        var show = RailSearchRow.Visibility != Visibility.Visible;
        RailSearchRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) RailSearchBox.Focus(FocusState.Programmatic);
        else RailSearchBox.Text = string.Empty;
    }

    /// <summary>The panel's search is the library page's search.</summary>
    private void RailSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (SearchBox.Text != RailSearchBox.Text) SearchBox.Text = RailSearchBox.Text;
    }
}
