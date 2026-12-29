using Content.Client.CF.Character;
using Content.Shared.CF.Character;
using Content.Shared.CF.Checks;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Hud;

/// <summary>
/// The three saves and Perception, each with its modifier and rank letter, under Armor Class.
/// A modifier raised or lowered by anything right now turns green or red.
/// </summary>
public sealed class CFDefensePanel : GridContainer
{
    /// <summary>Top to bottom.</summary>
    public static readonly CFDefenseType[] Shown =
    {
        CFDefenseType.Fortitude,
        CFDefenseType.Reflex,
        CFDefenseType.Will,
        CFDefenseType.Perception,
    };

    private readonly Label[] _values = new Label[4];
    private readonly Label[] _ranks = new Label[4];

    public CFDefensePanel()
    {
        Columns = 3;
        // The engine's grid lays its rows out with the space meant for columns, so both are 0 and the labels are wider.
        HSeparationOverride = 0;
        VSeparationOverride = 0;
        Visible = false;

        for (var i = 0; i < Shown.Length; i++)
        {
            AddChild(new Label { Text = Loc.GetString($"cf-hud-defense-{Shown[i].ToString().ToLowerInvariant()}"), MinWidth = 49f });
            _values[i] = new Label { MinWidth = 26f, Align = Label.AlignMode.Right, Margin = new Thickness(0, 0, 5, 0) };
            AddChild(_values[i]);
            _ranks[i] = new Label { MinWidth = 18f, StyleClasses = { "LabelSubText" } };
            AddChild(_ranks[i]);
        }
    }

    /// <param name="index">Which entry of <see cref="Shown"/>.</param>
    /// <param name="modifier">The modifier a roll would use now.</param>
    /// <param name="plain">The same with no bonuses, penalties or conditions.</param>
    public void Set(int index, int modifier, int plain, CFProficiencyRank rank)
    {
        _values[index].Text = CFSkills.FormatSigned(modifier);
        _values[index].FontColorOverride = CFHudColors.ForBonus(modifier - plain);
        _ranks[index].Text = CFSheetSkillRow.RankLetter(rank);
        _ranks[index].ToolTip = CFSheetSkillRow.RankTooltip(rank);
    }
}
