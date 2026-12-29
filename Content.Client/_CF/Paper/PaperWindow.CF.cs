using Content.Client.CF.Paper;
using Content.Client.RichText;
using Content.Shared.CF.Paper;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Paper.UI;

/// <summary>
/// CarpFinder's half of the stock paper window: the paperwork tags it draws ([check], [form], [signature],
/// [datetime], [tick]) and what a click on one sends. Starlight's paperwork, done as messages naming one tag.
/// </summary>
public sealed partial class PaperWindow
{
    private static readonly Type[] CFPaperTags =
    [
        ..UserFormattableTags.BaseAllowedTags,
        typeof(CFCheckTag),
        typeof(CFFormTag),
        typeof(CFSignatureTag),
        typeof(CFDateTag),
        typeof(CFTickTag),
        typeof(CFHandTag),
        typeof(CFStrikeTag),
        typeof(CFUnderlineTag),
        typeof(CFPictureTag),
        typeof(CFRibbonTag),
    ];

    /// <summary>A message for the server about one paperwork tag the reader used.</summary>
    public event Action<BoundUserInterfaceMessage>? OnCFTag;

    private Popup? _cfFormPopup;

    public void CFTagPressed(string tag, int index, Control button)
    {
        if (index < 0)
            return;

        switch (tag)
        {
            case "check":
                OnCFTag?.Invoke(new CFPaperCheckMessage(index));
                break;
            case "signature":
                OnCFTag?.Invoke(new CFPaperSignMessage(index));
                break;
            case "datetime":
                OnCFTag?.Invoke(new CFPaperDateMessage(index));
                break;
            case "form":
                OpenCFForm(index, button);
                break;
        }
    }

    /// <summary>A line to write into the blank, opened under it. Enter sends it, Escape or a click elsewhere drops it.</summary>
    private void OpenCFForm(int index, Control button)
    {
        _cfFormPopup?.Close();

        var edit = new LineEdit
        {
            PlaceHolder = Loc.GetString("cf-paper-form-placeholder"),
            MinWidth = 260,
            IsValid = text => text.Length <= CFPaperChecks.MaxFormLength,
        };

        var popup = new Popup();
        var panel = new PanelContainer { StyleClasses = { "BackgroundDark" } };
        panel.AddChild(new BoxContainer { Margin = new Thickness(6), Children = { edit } });
        popup.AddChild(panel);
        AddChild(popup);

        edit.OnTextEntered += args =>
        {
            if (CFPaperChecks.CleanForm(args.Text) != null)
                OnCFTag?.Invoke(new CFPaperFormMessage(index, args.Text));

            popup.Close();
        };
        popup.OnPopupHide += () =>
        {
            popup.Orphan();
            if (_cfFormPopup == popup)
                _cfFormPopup = null;
        };

        _cfFormPopup = popup;
        var at = button.GlobalPosition - GlobalPosition + new System.Numerics.Vector2(0, button.Size.Y);
        popup.Open(UIBox2.FromDimensions(GlobalPosition + at, new System.Numerics.Vector2(272, 40)));
        edit.GrabKeyboardFocus();
    }
}
