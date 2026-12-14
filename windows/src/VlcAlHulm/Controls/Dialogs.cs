using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using VlcAlHulm.Motion;
using VlcAlHulm.Settings;

namespace VlcAlHulm.Controls;

/// <summary>
/// The dialog host (F0.2; plan 5, C3: its own class). A dialog shows over the dimmed window; a dialog opened
/// while another is up goes on top of it, and the one below returns when it closes. Esc, a click on the
/// dimming or the dialog's own Cancel cancels the one on top.
/// </summary>
/// <param name="root">The window's root: focus returns to it, and it gives the theme's brushes.</param>
/// <param name="overlay">The dimming over the window.</param>
/// <param name="host">Where the dialog on top is shown.</param>
internal sealed class Dialogs(FrameworkElement root, Grid overlay, Border host)
{
    private TaskCompletionSource<bool>? _result;

    /// <summary>Dialogs under the one on top (a message over the dialog that raised it); each comes back when the top one closes.</summary>
    private readonly Stack<(UIElement Dialog, TaskCompletionSource<bool> Result)> _below = new();

    private Storyboard? _exit; // the last dialog fading out

    public bool IsOpen => overlay.Visibility == Visibility.Visible;

    /// <summary>Shows <paramref name="dialog"/>; true when its action was chosen.</summary>
    public Task<bool> ShowAsync(DialogFrame dialog)
    {
        if (host.Child is UIElement open && _result is { } openResult) _below.Push((open, openResult));
        var result = _result = new TaskCompletionSource<bool>();
        dialog.Done += (_, ok) =>
        {
            if (!ReferenceEquals(host.Child, dialog)) return;
            CloseTop();
            result.TrySetResult(ok);
        };
        _exit?.Stop();
        _exit = null;
        var first = overlay.Visibility != Visibility.Visible;
        host.Child = dialog;
        overlay.Visibility = Visibility.Visible;
        overlay.IsHitTestVisible = true;
        // Plan 4, U3/U4: the dimmed window fades in, the dialog fades in from 96 %.
        var board = new Storyboard();
        if (first) MotionTokens.Add(board, overlay, "Opacity", 0, 1, MotionTokens.Normal, entering: true);
        else overlay.Opacity = 1;
        host.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
        host.RenderTransform = new ScaleTransform();
        MotionTokens.Add(board, host, "Opacity", 0, 1, MotionTokens.Normal, entering: true);
        MotionTokens.Add(board, host, "(UIElement.RenderTransform).(ScaleTransform.ScaleX)", 0.96, 1, MotionTokens.Normal, entering: true);
        MotionTokens.Add(board, host, "(UIElement.RenderTransform).(ScaleTransform.ScaleY)", 0.96, 1, MotionTokens.Normal, entering: true);
        board.Begin();
        return result.Task;
    }

    /// <summary>Cancels the dialog on top (Esc, a click on the dimming).</summary>
    public void Cancel()
    {
        var result = _result;
        CloseTop();
        result?.TrySetResult(false);
    }

    private void CloseTop()
    {
        if (_below.TryPop(out var below))
        {
            host.Child = below.Dialog;
            _result = below.Result;
            (below.Dialog as DialogFrame)?.FocusFirst();
            return;
        }
        _result = null;
        root.Focus(FocusState.Programmatic);
        // The last one fades out with the dimming (clicks pass through meanwhile), then the overlay goes.
        overlay.IsHitTestVisible = false;
        var board = _exit = new Storyboard();
        MotionTokens.Add(board, overlay, "Opacity", 1, 0, MotionTokens.Fast, entering: false);
        board.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_exit, board)) return;
            _exit = null;
            overlay.Visibility = Visibility.Collapsed;
            overlay.Opacity = 1;
            host.Child = null;
        };
        board.Begin();
    }

    /// <summary>A message with a Close button.</summary>
    public async Task ShowMessageAsync(string title, string message)
    {
        var dialog = new DialogFrame(root, title, MessageText(message), null, 480, cancel: "Close", scroll: true);
        dialog.MaxHeight = Math.Max(240, root.ActualHeight - 96);
        await ShowAsync(dialog);
    }

    /// <summary>A question with its action ("Delete", "Reset" …) on the accent button; true when it was chosen.</summary>
    public Task<bool> ConfirmAsync(string title, string message, string action) =>
        ShowAsync(new DialogFrame(root, title, MessageText(message), action, 480));

    /// <summary>The body of a message: wrapped and selectable, so a path or an error can be copied.</summary>
    public TextBlock MessageText(string message)
    {
        var text = Ui.Text(root, message, "FG.A2");
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.None;
        text.IsTextSelectionEnabled = true;
        text.VerticalAlignment = VerticalAlignment.Top;
        return text;
    }
}
