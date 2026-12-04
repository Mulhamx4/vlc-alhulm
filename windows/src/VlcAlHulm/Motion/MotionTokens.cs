using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI.ViewManagement;

namespace VlcAlHulm.Motion;

/// <summary>
/// The app's motion timings (plan 4, U4): appear / disappear runs for a fixed time, eased out on the
/// way in and in on the way out. With Windows' "Animation effects" off it happens at once.
/// </summary>
internal static class MotionTokens
{
    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan Normal = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(300);

    private static readonly UISettings System = new();

    /// <summary>Windows' Settings › Accessibility › Visual effects › Animation effects.</summary>
    public static bool Enabled => System.AnimationsEnabled;

    /// <summary>
    /// One property of <paramref name="target"/> from <paramref name="from"/> to <paramref name="to"/>
    /// ("Opacity", "(UIElement.RenderTransform).(ScaleTransform.ScaleX)" …), added to <paramref name="board"/>.
    /// </summary>
    public static void Add(Storyboard board, DependencyObject target, string property, double from, double to, TimeSpan duration, bool entering)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = Enabled ? duration : TimeSpan.Zero,
            EasingFunction = new CubicEase { EasingMode = entering ? EasingMode.EaseOut : EasingMode.EaseIn },
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        board.Children.Add(animation);
    }
}
