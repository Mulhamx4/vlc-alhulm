using VlcAlHulm.Player;

namespace VlcAlHulm.Tests;

public class ShortcutsTests
{
    private const int Ctrl = 2, Shift = 4;
    private static readonly KeyCode F = new(70, 0), F11 = new(122, 0), CtrlO = new(79, Ctrl), S = new(83, 0), Five = new(53, 0);
    private static readonly KeyCode AltF4 = new(115, 1, BySystem: true);

    private static List<CommandKeys> Defaults() =>
    [
        new("fullscreen", [F, F11]),
        new("open.file", [CtrlO]),
        new("stop", [S]),
        new("seek.percent", [new(48, 0), new(49, 0), Five], CanChange: false),
        new("quit", [AltF4], CanChange: false),
        new("home", []),
    ];

    private static KeyCode[] KeysOf(List<CommandKeys> list, string id) => list.Single(c => c.Id == id).Keys;

    [Fact]
    public void The_setting_reads_back_as_it_was_written()
    {
        var custom = new Dictionary<string, KeyCode?> { ["stop"] = new KeyCode(88, Shift), ["home"] = null };
        var text = Shortcuts.Format(custom);
        Assert.Equal("stop=4:88;home=", text);
        Assert.Equal(custom, Shortcuts.Parse(text));
    }

    [Fact]
    public void A_damaged_entry_reads_as_removed_or_is_skipped()
    {
        var parsed = Shortcuts.Parse("stop=x:1;broken;home=;;fullscreen=0:70");
        Assert.Null(parsed["stop"]);
        Assert.Null(parsed["home"]);
        Assert.Equal(F, parsed["fullscreen"]);
        Assert.False(parsed.ContainsKey("broken"));
    }

    [Fact]
    public void Nothing_changed_keeps_the_defaults() =>
        Assert.Equal(Defaults().Select(c => c.Keys), Shortcuts.Apply(Defaults(), new Dictionary<string, KeyCode?>()).Select(c => c.Keys));

    [Fact]
    public void A_changed_command_has_only_its_new_key_and_a_removed_one_none()
    {
        var applied = Shortcuts.Apply(Defaults(), new Dictionary<string, KeyCode?> { ["fullscreen"] = new KeyCode(13, 0), ["stop"] = null });
        Assert.Equal([new KeyCode(13, 0)], KeysOf(applied, "fullscreen"));
        Assert.Empty(KeysOf(applied, "stop"));
        Assert.Equal([CtrlO], KeysOf(applied, "open.file"));
    }

    [Fact]
    public void A_key_given_to_one_command_leaves_the_one_that_had_it()
    {
        var applied = Shortcuts.Apply(Defaults(), new Dictionary<string, KeyCode?> { ["home"] = F11 });
        Assert.Equal([F11], KeysOf(applied, "home"));
        Assert.Equal([F], KeysOf(applied, "fullscreen"));
    }

    [Fact]
    public void Stepping_and_system_keys_are_not_changed_but_can_lose_a_key()
    {
        var applied = Shortcuts.Apply(Defaults(), new Dictionary<string, KeyCode?>
        {
            ["seek.percent"] = S, ["quit"] = null, ["home"] = Five,
        });
        Assert.Equal([new KeyCode(48, 0), new KeyCode(49, 0)], KeysOf(applied, "seek.percent")); // lost 5, kept its own
        Assert.Equal([AltF4], KeysOf(applied, "quit"));
        Assert.Equal([S], KeysOf(applied, "stop")); // seek.percent can't take S, so S stays where it was
    }

    [Fact]
    public void Assigning_a_taken_key_names_the_command_that_loses_it()
    {
        var (custom, from) = Shortcuts.Assign(Defaults(), new Dictionary<string, KeyCode?>(), "home", CtrlO);
        Assert.Equal("open.file", from);
        Assert.Equal(CtrlO, custom["home"]);
        Assert.False(custom.ContainsKey("open.file")); // a default key leaves by itself
        Assert.Empty(KeysOf(Shortcuts.Apply(Defaults(), custom), "open.file"));
    }

    [Fact]
    public void Taking_a_key_from_a_changed_command_writes_it_as_removed()
    {
        var before = new Dictionary<string, KeyCode?> { ["stop"] = new KeyCode(88, Shift) };
        var current = Shortcuts.Apply(Defaults(), before);
        var (custom, from) = Shortcuts.Assign(current, before, "home", new KeyCode(88, Shift));
        Assert.Equal("stop", from);
        Assert.Null(custom["stop"]);
        Assert.Equal("stop=;home=4:88", Shortcuts.Format(custom));
    }

    [Fact]
    public void A_free_key_or_a_removal_takes_from_no_one()
    {
        Assert.Null(Shortcuts.Assign(Defaults(), new Dictionary<string, KeyCode?>(), "home", new KeyCode(90, Ctrl)).TakenFrom);
        Assert.Null(Shortcuts.Assign(Defaults(), new Dictionary<string, KeyCode?>(), "stop", null).TakenFrom);
        Assert.Null(Shortcuts.Assign(Defaults(), new Dictionary<string, KeyCode?>(), "fullscreen", F).TakenFrom); // its own key
    }

    [Fact]
    public void A_clean_list_has_no_problems() => Assert.Empty(Shortcuts.Problems(Defaults()));

    [Fact]
    public void An_id_used_twice_and_a_key_on_two_commands_are_reported()
    {
        var list = Defaults();
        list.Add(new("stop", []));
        list.Add(new("snapshot", [new KeyCode(70, 0)]));
        var problems = Shortcuts.Problems(list);
        Assert.Contains("the id 'stop' is used 2 times", problems);
        Assert.Contains("the key 0:70 is on fullscreen, snapshot", problems);
        Assert.Equal(2, problems.Count);
    }
}
