using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using VlcAlHulm.Settings;
using Windows.System;

namespace VlcAlHulm.Controls;

/// <summary>
/// The chrome of the Figma dialogs ("new playlist" 6259:14954, "Open network stream", "Keyboard Shortcuts"):
/// a #191919 card with radius 14; a 50px #090909 title bar with the title (14, FG/A2) and a close button;
/// the body; and a footer with "Cancel" (#1B1B1B) on the left and the accent action on the right.
/// </summary>
internal sealed class DialogFrame : Grid
{
    private readonly Button? _primary;
    private readonly TextBlock? _primaryText;
    private readonly FrameworkElement _owner;

    /// <summary>While true, Esc stays with the body (a key being recorded in the Keyboard Shortcuts dialog).</summary>
    public bool KeepsEscape { get; set; }

    /// <summary>True for the primary action, false for Cancel, the close button or Esc.</summary>
    public event EventHandler<bool>? Done;

    /// <param name="toolbar">A row under the title (search, filters): the title bar then grows from 50 to 96px.</param>
    /// <param name="cancel">The text of the left button ("Cancel", or "Close" for a dialog with nothing to save).</param>
    /// <param name="scroll">Long bodies (shortcuts, file lists) scroll inside the dialog.</param>
    public DialogFrame(FrameworkElement owner, string title, FrameworkElement body, string? primary, double width,
                       FrameworkElement? toolbar = null, string cancel = "Cancel", bool scroll = false)
    {
        _owner = owner;
        Width = width;
        Background = Ui.B(owner, "BG.A4");
        CornerRadius = new CornerRadius(14);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Title bar.
        var bar = new Grid { Background = Ui.B(owner, "BG.B2"), Padding = new Thickness(9), RowSpacing = 12 };
        bar.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = Ui.Text(owner, title, "FG.A2");
        heading.Margin = new Thickness(10, 0, 0, 0);
        heading.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(heading);
        if (toolbar is not null)
        {
            SetRow(toolbar, 1);
            bar.Children.Add(toolbar);
        }
        var close = new Button
        {
            Style = Ui.S("IconButton"), Width = 32, Height = 32, Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Right,
            Content = new VIcon { Glyph = "close", Size = 24 },
        };
        AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => Done?.Invoke(this, false);
        bar.Children.Add(close);
        Children.Add(bar);

        FrameworkElement content = new ContentControl
        {
            Content = body,
            Padding = new Thickness(20, 22, 20, 22),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            IsTabStop = false,
        };
        if (scroll) content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        SetRow(content, 1);
        Children.Add(content);

        // Footer: Cancel and the action.
        var footer = new Grid { Padding = new Thickness(20) };
        var dismiss = FooterButton(cancel, "BG.A3", "FG.A2", out _);
        dismiss.Click += (_, _) => Done?.Invoke(this, false);
        footer.Children.Add(dismiss);
        if (primary is not null)
        {
            _primary = FooterButton(primary, "BG.AccentBright", "Accent.Main", out _primaryText);
            _primary.HorizontalAlignment = HorizontalAlignment.Right;
            _primary.Click += (_, _) => Done?.Invoke(this, true);
            footer.Children.Add(_primary);
        }
        SetRow(footer, 2);
        Children.Add(footer);

        // Plan 4, U3: Esc closes (also from a text box, which marks Esc handled), Enter runs the action
        // (a focused button presses itself, and a multi-line box keeps Enter for its new line), and Tab
        // stays inside the dialog.
        AddHandler(KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key == VirtualKey.Escape && !KeepsEscape) { Done?.Invoke(this, false); e.Handled = true; }
            else if (e.Key == VirtualKey.Enter && !e.Handled && _primary is { IsEnabled: true } && e.OriginalSource is not ButtonBase)
            {
                Done?.Invoke(this, true);
                e.Handled = true;
            }
        }), handledEventsToo: true);
        TabFocusNavigation = KeyboardNavigationMode.Cycle;
        Loaded += (_, _) => FocusFirst();
    }

    /// <summary>Closes the dialog from its body (a row chosen with a double-click, "System dialog" in the file browser).</summary>
    public void Close(bool ok) => Done?.Invoke(this, ok);

    /// <summary>Puts the keyboard focus inside the dialog: its first field or button.</summary>
    public void FocusFirst()
    {
        if (FocusManager.FindFirstFocusableElement(this) is Control first) first.Focus(FocusState.Programmatic);
    }

    /// <summary>The action is greyed out (no background, FG/A4) until the dialog has what it needs.</summary>
    public bool PrimaryEnabled
    {
        get => _primary?.IsEnabled ?? false;
        set
        {
            if (_primary is null || _primaryText is null) return;
            _primary.IsEnabled = value;
            _primary.Background = value ? Ui.B(_owner, "BG.AccentBright") : null;
            _primaryText.Foreground = Ui.B(_owner, value ? "Accent.Main" : "FG.A4");
        }
    }

    /// <summary>The action's text ("Play" turns into "Save" once a playlist name is typed).</summary>
    public string PrimaryText
    {
        get => _primaryText?.Text ?? "";
        set
        {
            if (_primaryText is null || _primary is null) return;
            _primaryText.Text = value;
            AutomationProperties.SetName(_primary, value);
        }
    }

    private Button FooterButton(string text, string background, string foreground, out TextBlock label)
    {
        label = Ui.Text(_owner, text, foreground, semibold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        return new Button
        {
            Style = Ui.S("PlainButton"),
            MinWidth = 100, Height = 32, Padding = new Thickness(14, 0, 14, 0), // 100 wide, wider for a longer label
            CornerRadius = new CornerRadius(6),
            Background = Ui.B(_owner, background),
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    /// <summary>"Playlist Details" / "Select Files": a 16px heading over a 14px FG/A3 caption, 5px apart.</summary>
    public static StackPanel Heading(FrameworkElement owner, string title, string caption)
    {
        var heading = Ui.Text(owner, title, "Text.Heading", 16);
        heading.FontWeight = FontWeights.Normal;
        var note = Ui.Text(owner, caption, "FG.A3");
        note.TextWrapping = TextWrapping.Wrap;
        note.TextTrimming = TextTrimming.None;
        return new StackPanel { Spacing = 5, Children = { heading, note } };
    }
}
