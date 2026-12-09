using System.Linq;
using Content.Client.Humanoid;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Lobby.UI.Body;

/// <summary>
/// The body tab over our organ markings: each part of the body is one or more organs,
/// each group is one layer of one organ, and every edit goes through the editor's <see cref="MarkingsViewModel"/>,
/// which keeps the limits and the group and sex rules.
/// </summary>
/// <remarks>
/// After Starlight's body editor backend (https://github.com/ss14Starlight/space-station-14), written again for organs.
/// </remarks>
public sealed class CFOrganBodyEditorBackend : ICFBodyEditorBackend
{
    public const string SkinColor = "skin";
    public const string EyeColor = "eyes";

    private sealed record PartDef(string Id, LocId Name, string[] Organs, HumanoidVisualLayers[] Layers, PartDef[] Children);

    private static readonly PartDef BodyDef = new("torso", "body-editor-part-torso",
        ["Torso", "Groin"],
        [HumanoidVisualLayers.Chest, HumanoidVisualLayers.Groin],
        [
            new("head", "body-editor-part-head",
                ["Head", "Eyes", "Ears", "Tongue"],
                [HumanoidVisualLayers.Head, HumanoidVisualLayers.Eyes, HumanoidVisualLayers.Eyelids, HumanoidVisualLayers.OverEyes],
                []),
            Limb("rarm", "body-editor-part-right-arm", "ArmRight", HumanoidVisualLayers.RArm,
                Limb("rhand", "body-editor-part-right-hand", "HandRight", HumanoidVisualLayers.RHand)),
            Limb("larm", "body-editor-part-left-arm", "ArmLeft", HumanoidVisualLayers.LArm,
                Limb("lhand", "body-editor-part-left-hand", "HandLeft", HumanoidVisualLayers.LHand)),
            Limb("rleg", "body-editor-part-right-leg", "LegRight", HumanoidVisualLayers.RLeg,
                Limb("rfoot", "body-editor-part-right-foot", "FootRight", HumanoidVisualLayers.RFoot)),
            Limb("lleg", "body-editor-part-left-leg", "LegLeft", HumanoidVisualLayers.LLeg,
                Limb("lfoot", "body-editor-part-left-foot", "FootLeft", HumanoidVisualLayers.LFoot)),
        ]);

    private static PartDef Limb(string id, LocId name, string organ, HumanoidVisualLayers layer, params PartDef[] children)
        => new(id, name, [organ], [layer], children);

    private readonly IPrototypeManager _prototype;
    private readonly MarkingManager _markings;
    private readonly ILocalizationManager _loc;
    private readonly MarkingsViewModel _model;
    private readonly Func<HumanoidCharacterProfile?> _profile;
    private readonly Action<Color> _setSkin;
    private readonly Action<Color> _setEyes;
    private readonly Dictionary<string, PartDef> _defs = new();
    private readonly Dictionary<string, CFBodyEditorPart> _parts = new();

    public event Action? Changed;

    public CFBodyEditorPart? Root { get; }

    /// <param name="profile">The profile being edited, read for its species, skin and eyes.</param>
    /// <param name="setSkin">Sets the skin colour on the profile and the model.</param>
    /// <param name="setEyes">Sets the eye colour on the profile and the model.</param>
    public CFOrganBodyEditorBackend(IPrototypeManager prototype, MarkingManager markings, ILocalizationManager loc,
        MarkingsViewModel model, Func<HumanoidCharacterProfile?> profile, Action<Color> setSkin, Action<Color> setEyes)
    {
        _prototype = prototype;
        _markings = markings;
        _loc = loc;
        _model = model;
        _profile = profile;
        _setSkin = setSkin;
        _setEyes = setEyes;
        Root = Build(BodyDef);

        _model.MarkingsChanged += (_, _) => Changed?.Invoke();
        _model.MarkingsReset += Refresh;
        _model.OrganDataChanged += Refresh;
        _model.OrganProfileDataChanged += _ => Refresh();
        _model.EnforcementsChanged += Refresh;
    }

    private CFBodyEditorPart Build(PartDef def)
    {
        var part = new CFBodyEditorPart(def.Id, def.Name, [.. def.Children.Select(Build)]);
        _defs[def.Id] = def;
        _parts[def.Id] = part;
        return part;
    }

    /// <summary>
    /// Tells the tab to draw again, after the species, skin or eyes changed outside of it.
    /// </summary>
    public void Refresh() => Changed?.Invoke();

    /// <summary>
    /// The part an organ belongs to. An organ the tree does not name goes on the body.
    /// </summary>
    private PartDef DefOf(ProtoId<OrganCategoryPrototype> organ)
    {
        foreach (var def in _defs.Values)
        {
            if (def.Organs.Contains(organ.Id))
                return def;
        }

        return BodyDef;
    }

    private IEnumerable<ProtoId<OrganCategoryPrototype>> OrgansOn(PartDef def)
        => _model.OrganData.Keys.Where(organ => DefOf(organ) == def).OrderBy(organ => Array.IndexOf(def.Organs, organ.Id));

    public IReadOnlyList<CFBodyEditorGroup> GetGroups(CFBodyEditorPart part)
    {
        var groups = new List<CFBodyEditorGroup>();
        if (!_defs.TryGetValue(part.Id, out var def))
            return groups;

        foreach (var organ in OrgansOn(def))
        {
            var organData = _model.OrganData[organ];
            foreach (var layer in organData.Layers.OrderBy(l => (int) l))
            {
                _model.GetMarkingCounts(organ, layer, out var required, out var count, out _);
                var group = new CFBodyEditorGroup(GroupId(organ, layer), LayerName(organData.Group, layer),
                    _model.EnforceLimits ? count : -1, required && _model.EnforceLimits ? 1 : 0);

                if (GetAvailable(group).Count > 0 || GetMarkings(group).Count > 0)
                    groups.Add(group);
            }
        }

        return groups;
    }

    private string LayerName(ProtoId<MarkingsGroupPrototype> group, HumanoidVisualLayers layer)
        => _loc.TryGetString($"markings-layer-{layer}-{group.Id}", out var name)
            ? name
            : _loc.TryGetString($"markings-layer-{layer}", out name) ? name : layer.ToString();

    private static string GroupId(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer) => $"{organ.Id}|{layer}";

    private static bool TryParseGroup(string id, out ProtoId<OrganCategoryPrototype> organ, out HumanoidVisualLayers layer)
    {
        organ = default;
        layer = default;
        var split = id.Split('|');
        if (split.Length != 2 || !Enum.TryParse(split[1], out layer))
            return false;

        organ = split[0];
        return true;
    }

    public IReadOnlyList<Marking> GetMarkings(CFBodyEditorGroup group)
        => TryParseGroup(group.Id, out var organ, out var layer)
            ? (IReadOnlyList<Marking>?) _model.SelectedMarkings(organ, layer) ?? []
            : [];

    public IReadOnlyList<MarkingPrototype> GetAvailable(CFBodyEditorGroup group)
    {
        if (!TryParseGroup(group.Id, out var organ, out var layer)
            || !_model.OrganData.TryGetValue(organ, out var organData)
            || !_model.OrganProfileData.TryGetValue(organ, out var profileData))
            return [];

        var all = _model.EnforceGroupAndSexRestrictions
            ? _markings.MarkingsByLayerAndGroupAndSex(layer, organData.Group, profileData.Sex)
            : (IReadOnlyDictionary<string, MarkingPrototype>) _markings.MarkingsByLayer(layer);

        return [.. all.Values.OrderBy(m => Loc.GetString($"marking-{m.ID}"))];
    }

    public IReadOnlyList<Color> GetDefaultColors(MarkingPrototype marking)
    {
        ProtoId<OrganCategoryPrototype>? organ = _model.OrganData.Where(o => o.Value.Layers.Contains(marking.BodyPart)).Select(o => o.Key).FirstOrDefault();
        if (organ is not { } found || !_model.OrganProfileData.TryGetValue(found, out var profileData))
            return MarkingColoring.GetMarkingLayerColors(marking, null, null, []);

        return MarkingColoring.GetMarkingLayerColors(marking, profileData.SkinColor, profileData.EyeColor,
            _model.SelectedMarkings(found, marking.BodyPart) ?? []);
    }

    public void ToggleMarking(CFBodyEditorGroup group, MarkingPrototype marking)
    {
        if (!TryParseGroup(group.Id, out var organ, out var layer))
            return;

        if (_model.IsMarkingSelected(organ, layer, marking.ID))
        {
            _model.TryDeselectMarking(organ, layer, marking.ID);
            return;
        }

        if (_model.TrySelectMarking(organ, layer, marking.ID))
            return;

        // A full group swaps its oldest marking out, so picking another never needs a remove first.
        if (_model.SelectedMarkings(organ, layer) is not { Count: > 0 } picked)
            return;

        var oldest = picked[0].MarkingId;
        var colors = picked[0].MarkingColors.ToList();
        picked.RemoveAt(0);
        if (!_model.TrySelectMarking(organ, layer, marking.ID))
            picked.Insert(0, new Marking(oldest, colors));
        else
            Changed?.Invoke();
    }

    public void RemoveMarking(CFBodyEditorGroup group, string markingId)
    {
        if (TryParseGroup(group.Id, out var organ, out var layer))
            _model.TryDeselectMarking(organ, layer, markingId);
    }

    public void MoveMarking(CFBodyEditorGroup group, string markingId, string targetId)
    {
        if (!TryParseGroup(group.Id, out var organ, out var layer) || _model.SelectedMarkings(organ, layer) is not { } list)
            return;

        var from = list.FindIndex(m => m.MarkingId == markingId);
        var to = list.FindIndex(m => m.MarkingId == targetId);
        if (from < 0 || to < 0 || from == to)
            return;

        _model.ChangeMarkingOrder(organ, layer, markingId, from < to ? CandidatePosition.After : CandidatePosition.Before, to);
    }

    public IReadOnlyList<CFBodyEditorColor> GetColors(CFBodyEditorPart part)
    {
        var colors = new List<CFBodyEditorColor>();
        if (_profile() is not { } profile || !_prototype.TryIndex(profile.Species, out var species))
            return colors;

        // Skin is body-wide, so every part shows it.
        var strategy = _prototype.Index(species.SkinColoration).Strategy;
        var skinLabel = Loc.GetString("body-editor-color-skin");
        colors.Add(strategy.InputType == SkinColorationStrategyInput.Unary
            ? new CFBodyEditorColor(SkinColor, skinLabel, profile.Appearance.SkinColor,
                Tone: new CFBodyEditorTone(strategy.ToUnary, strategy.FromUnary))
            : new CFBodyEditorColor(SkinColor, skinLabel, profile.Appearance.SkinColor, Constrain: strategy.ClosestSkinColor));

        if (part.Contains(_parts["head"]))
            colors.Add(new CFBodyEditorColor(EyeColor, Loc.GetString("body-editor-color-eyes"), profile.Appearance.EyeColor));

        foreach (var group in GetGroups(part))
        {
            if (!TryParseGroup(group.Id, out var organ, out var layer))
                continue;

            foreach (var marking in GetMarkings(group))
                AddMarkingColors(colors, group, organ, layer, marking);
        }

        return colors;
    }

    private void AddMarkingColors(List<CFBodyEditorColor> colors, CFBodyEditorGroup group,
        ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer, Marking marking)
    {
        if (!_model.IsMarkingColorCustomizable(organ, layer, marking.MarkingId)
            || !_prototype.TryIndex(marking.MarkingId, out var prototype))
            return;

        var name = Loc.GetString($"marking-{prototype.ID}");
        var count = Math.Min(prototype.Sprites.Count, marking.MarkingColors.Count);
        for (var i = 0; i < count; i++)
        {
            var label = count > 1 ? $"{name} ({SlotName(prototype, i)})" : name;
            colors.Add(new CFBodyEditorColor($"{group.Id}#{marking.MarkingId}#{i}", label, marking.MarkingColors[i]));
        }
    }

    private static string SlotName(MarkingPrototype prototype, int index)
        => prototype.Sprites[index].GetLayerName(prototype.ID);

    public void SetColor(string colorId, Color color)
    {
        switch (colorId)
        {
            case SkinColor:
                _setSkin(color);
                return;
            case EyeColor:
                _setEyes(color);
                return;
        }

        var parts = colorId.Split('#');
        if (parts.Length != 3
            || !int.TryParse(parts[2], out var index)
            || !TryParseGroup(parts[0], out var organ, out var layer))
            return;

        _model.TrySetMarkingColor(organ, layer, parts[1], index, color);
    }

    public IEnumerable<(object Key, CFBodyEditorPart Part)> GetLayers()
    {
        foreach (var (id, def) in _defs)
        {
            foreach (var layer in def.Layers)
                yield return (layer, _parts[id]);
        }

        foreach (var (organ, organData) in _model.OrganData)
        {
            var part = _parts[DefOf(organ).Id];
            foreach (var layer in organData.Layers)
                yield return (layer, part);

            if (!_model.Markings.TryGetValue(organ, out var byLayer))
                continue;

            // Marking layers are keyed "{marking}-{state}" on the sprite.
            foreach (var markings in byLayer.Values)
            {
                foreach (var marking in markings)
                {
                    if (!_prototype.TryIndex(marking.MarkingId, out var prototype))
                        continue;

                    foreach (var sprite in prototype.Sprites)
                        yield return (sprite.GetLayerID(prototype.ID), part);
                }
            }
        }
    }
}
