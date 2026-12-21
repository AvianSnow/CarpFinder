using Content.Shared.CF.Respawn;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Utility;

namespace Content.Client.CF.Respawn;

/// <summary>
/// Asks a ghost to agree to the New Life rule before it respawns: Agree only works once the phrase is typed.
/// </summary>
public sealed class CFNewLifeWindow : DefaultWindow
{
    public readonly LineEdit Phrase;
    public readonly Button AgreeButton;
    public readonly Button CancelButton;

    /// <summary>The player typed the phrase and pressed Agree. Carries what was typed, for the server to check.</summary>
    public event Action<string>? Agreed;

    public CFNewLifeWindow()
    {
        Title = Loc.GetString("cf-new-life-title");

        var text = new RichTextLabel { MaxWidth = 420 };
        text.SetMessage(FormattedMessage.FromMarkupOrThrow(Loc.GetString("cf-new-life-text")));

        var instruction = new RichTextLabel { MaxWidth = 420 };
        instruction.SetMessage(FormattedMessage.FromMarkupOrThrow(
            Loc.GetString("cf-new-life-instruction", ("phrase", CFRespawnTimerSystem.Phrase))));

        Phrase = new LineEdit
        {
            PlaceHolder = CFRespawnTimerSystem.Phrase,
            HorizontalExpand = true,
            MinWidth = 160,
        };

        AgreeButton = new Button
        {
            Text = Loc.GetString("cf-new-life-agree"),
            Disabled = true,
            StyleClasses = { "negative" },
        };

        CancelButton = new Button { Text = Loc.GetString("cf-new-life-cancel") };

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 4,
        };
        row.AddChild(Phrase);
        row.AddChild(AgreeButton);
        row.AddChild(CancelButton);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
            Margin = new Thickness(8),
        };
        box.AddChild(text);
        box.AddChild(instruction);
        box.AddChild(row);
        Contents.AddChild(box);

        Phrase.OnTextChanged += args => AgreeButton.Disabled = !CFRespawnTimerSystem.Agrees(args.Text);
        Phrase.OnTextEntered += _ => TryAgree();
        AgreeButton.OnPressed += _ => TryAgree();
        CancelButton.OnPressed += _ => Close();
    }

    /// <summary>Agrees if the phrase is typed. Returns whether it was.</summary>
    public bool TryAgree()
    {
        if (!CFRespawnTimerSystem.Agrees(Phrase.Text))
            return false;

        Close();
        Agreed?.Invoke(Phrase.Text);
        return true;
    }
}
