using System.Linq;
using Content.Shared.CF.Character;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.CF.Character;

public sealed partial class CFLevelUpTab
{
    private CFRetraining? _request;

    private void AddRetraining()
    {
        if (_source == null)
            return;

        if (_request is { } pending)
        {
            _body.AddChild(Heading(Loc.GetString("cf-retrain-title")));
            var cancel = new Button { Text = Loc.GetString("cf-retrain-cancel") };
            cancel.OnPressed += _ => _entities.RaisePredictiveEvent(new CFCancelRetrainingEvent(pending.Number));
            _body.AddChild(Row(Loc.GetString("cf-retrain-wait",
                ("old", ChoiceName(pending.From)), ("new", ChoiceName(pending.To)), ("level", pending.Level)), cancel));
            return;
        }

        var heading = false;
        for (var level = 2; level <= _level; level++)
        {
            foreach (var slot in CFLevelUp.SlotsAt(_prototypes, _source, level))
            {
                if (CFLevelUp.Pick(_source, slot, level) is not { } old
                    || !CFRetraining.IsIncrease(slot) && !(CFRetraining.IsFeat(slot)
                        && _prototypes.TryIndex<CFFeatPrototype>(old, out var feat)
                        && CFCharacterFeatureSystem.CanRetrainFeat(feat)))
                    continue;

                if (!heading)
                {
                    _body.AddChild(Heading(Loc.GetString("cf-retrain-title")));
                    heading = true;
                }

                AddChangeRequest(_source, level, slot, old);
            }
        }
    }

    private string ChoiceName(string id)
    {
        if (_prototypes.TryIndex<CFAbilitySkillPrototype>(id, out var skill))
            return Loc.GetString(skill.Name);
        return _prototypes.TryIndex<CFFeatPrototype>(id, out var feat) ? Loc.GetString(feat.Name) : id;
    }

    private void AddChangeRequest(CFCharacterBuildData source, int level, CFLevelSlot slot, string old)
    {
        var row = new BoxContainer { HorizontalExpand = true, SeparationOverride = 6 };
        var menu = new OptionButton { HorizontalExpand = true };
        var send = new Button { Text = Loc.GetString("cf-retrain-send"), Disabled = true };
        menu.AddItem(Loc.GetString("cf-levelup-choose"), 0);
        // Use the accepted build for retraining even if the player is editing their next level.
        var choices = CFRetraining.IsFeat(slot)
            ? CFLevelUp.FeatOptions(_prototypes, source, _ancestryId, slot, level)
                .Where(f => f.ID != old && CFCharacterFeatureSystem.CanRetrainFeat(f))
                .Select(f => f.ID).ToList()
            : CFLevelUp.SkillOptions(_prototypes, source, _ancestryId, level)
                .Where(s => s.ID != old).Select(s => s.ID).ToList();
        if (choices.Count == 0)
            return;
        for (var i = 0; i < choices.Count; i++)
            menu.AddItem(ChoiceName(choices[i]), i + 1);

        string? selected = null;
        menu.OnItemSelected += args =>
        {
            menu.SelectId(args.Id);
            selected = args.Id == 0 ? null : choices[args.Id - 1];
            send.Disabled = selected == null
                || new CFRetraining(0, level, slot, old, selected).Preview(_prototypes, source, _ancestryId) == null;
        };
        send.OnPressed += _ =>
        {
            if (selected != null)
                _entities.RaisePredictiveEvent(new CFRequestRetrainingEvent(level, slot, selected));
        };
        row.AddChild(menu);
        row.AddChild(send);
        _body.AddChild(Row(Loc.GetString("cf-retrain-label", ("level", level), ("old", ChoiceName(old))), row));
    }
}
