using System.Linq;
using Content.Client.CF.Examine;
using Content.Shared.CF.Recall;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Examine;

public sealed partial class ExamineSystem
{
    /// <summary>Adds Recall Knowledge to the popup, if it is still the one that was asked about.</summary>
    public void CFAddRecall(EntityUid target, int id, bool remembered, CFRecallReport report)
    {
        if (_examinedEntity != target || id != 0 && id != _idCounter)
            return;

        if (_examineTooltipOpen?.GetChild(0).GetChild(0) is not BoxContainer box)
            return;

        var old = box.Children.OfType<CFRecallPanel>().FirstOrDefault();
        if (old != null)
            box.RemoveChild(old);

        var buttons = box.Children.FirstOrDefault(c => c.Name == "ExamineButtonsHBox");
        var panel = new CFRecallPanel(report, remembered, ProtoMan);
        box.AddChild(panel);

        // The examine buttons stay at the bottom.
        if (buttons != null)
            panel.SetPositionInParent(buttons.GetPositionInParent());
    }
}
