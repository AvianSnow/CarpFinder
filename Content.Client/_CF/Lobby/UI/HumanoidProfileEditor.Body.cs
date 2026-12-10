using System.Globalization;
using System.Linq;
using Content.Client.CF.Lobby.UI.Body;
using Content.Shared.CF.Character;
using Content.Shared.CF.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.Lobby.UI;

/// <summary>
/// CarpFinder: the Body tab (body sprite, markings and colours on a clickable body) and the size rows of the
/// Appearance tab. After Starlight's character editor (https://github.com/ss14Starlight/space-station-14).
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private CFOrganBodyEditorBackend _bodyBackend = default!;

    /// <summary>
    /// The species of each card in the body sprite picker, by card id.
    /// </summary>
    private readonly List<ProtoId<SpeciesPrototype>> _bodySprites = new();

    private readonly Dictionary<ProtoId<SpeciesPrototype>, string> _bodySpriteCredits = new();

    private bool _updatingSize;

    /// <summary>
    /// Set while the Body button of the ABCJ panel has the panel hidden, so the Appearance and Body tabs have the
    /// whole width. Moving between those two keeps it; Accept under them, or any other tab, brings the panel back.
    /// </summary>
    private bool _bodyFocus;

    private int _tabBeforeBodyFocus = DetailsTab;

    public bool BodyFocused => _bodyFocus;

    /// <summary>
    /// The Body tab draws its own large body, so the header's preview hides while it is open.
    /// </summary>
    public bool BodyTabVisible => TabContainer.CurrentTab == BodyTabIndex;

    private void InitializeBody()
    {
        _bodyBackend = new CFOrganBodyEditorBackend(_prototypeManager, _markingManager, IoCManager.Resolve<ILocalizationManager>(),
            _markingsModel, () => Profile, SetSkinColor, SetEyeColor);
        BodyTab.SetBackend(_bodyBackend);

        // The body sprite decides the whole body, so it comes first and is what the tab opens on.
        BodySpriteSection.Orphan();
        BodySpriteSection.Visible = true;
        BodyTab.AddSection(Loc.GetString("cf-editor-body-sprite"), BodySpriteSection, leading: true);
        BodyTab.ShowSection(BodySpriteSection);

        BodySpritePicker.OnItemSelected += args =>
        {
            if (args.Id < 0 || args.Id >= _bodySprites.Count)
                return;

            SetSpecies(_bodySprites[args.Id]);
        };

        LookAcceptButton.OnPressed += _ => LeaveBodyFocus();

        TabContainer.OnTabChanged += _ =>
        {
            RefreshPreviewPlace();
            // A tab other than Appearance and Body brings the ABCJ panel back.
            if (_bodyFocus && !LookTabVisible)
                SetBodyFocus(false);
            // Clothes come off while the body is edited.
            ReloadPreview();
        };

        InitializeSize();
        InitializeExpand();
        RefreshPreviewPlace();
    }

    /// <summary>
    /// Opens the Body tab on its body sprite cards, from the Body button of the summary.
    /// </summary>
    public void ShowBodyTab()
    {
        ClosePicker();
        if (!_bodyFocus)
            _tabBeforeBodyFocus = TabContainer.CurrentTab;

        TabContainer.CurrentTab = BodyTabIndex;
        BodyTab.ShowSection(BodySpriteSection);
        SetBodyFocus(true);
    }

    /// <summary>
    /// Accept under the Body tab: back to the ABCJ panel and the tab that was open before.
    /// </summary>
    public void LeaveBodyFocus()
    {
        if (!_bodyFocus)
            return;

        SetBodyFocus(false);
        if (_tabBeforeBodyFocus != BodyTabIndex && TabContainer.GetTabVisible(_tabBeforeBodyFocus))
            TabContainer.CurrentTab = _tabBeforeBodyFocus;
    }

    /// <summary>
    /// The Appearance or the Body tab: the two the Body button's wide view covers.
    /// </summary>
    private bool LookTabVisible => TabContainer.CurrentTab is DetailsTab or BodyTabIndex;

    private void SetBodyFocus(bool focus)
    {
        _bodyFocus = focus;
        RefreshSummaryPanel();
        LookFooter.Visible = focus;
    }

    /// <summary>
    /// The cards of the bodies this ancestry allows: its own body, then each sprite its heritage opens up.
    /// </summary>
    private void RefreshBodySprites()
    {
        BodySpritePicker.Clear();
        _bodySprites.Clear();
        _bodySpriteCredits.Clear();
        BodySpriteCredits.Text = string.Empty;

        if (Profile == null)
            return;

        var ancestry = CFAttributeMath.FindAncestry(_prototypeManager, Profile.Species);
        if (ancestry == null)
        {
            AddBodySprite(Profile.Species, Loc.GetString(_prototypeManager.Index(Profile.Species).Name), null, null);
        }
        else
        {
            var defaultName = ancestry.BodyName is { } bodyName
                ? Loc.GetString(bodyName)
                : ancestry.Species.Id is "Human" or "Dwarf"
                    ? Loc.GetString(_prototypeManager.Index<SpeciesPrototype>(ancestry.Species).Name)
                    : Loc.GetString("cf-sprite-humanoid");
            AddBodySprite(ancestry.Species, defaultName,
                Loc.GetString(ancestry.BodyDescription?.Id ?? "cf-sprite-humanoid-desc"),
                ancestry.BodyParts ?? "Mobs/Species/Human/parts.rsi");

            var heritageId = Profile.CFBuild.Heritage?.Id;
            foreach (var sprite in ancestry.Sprites.OrderBy(sprite => Loc.GetString(sprite.Name), StringComparer.CurrentCultureIgnoreCase))
            {
                if (sprite.Heritage is { } required && required.Id != heritageId)
                    continue;

                AddBodySprite(sprite.Species, Loc.GetString(sprite.Name), Loc.GetString(sprite.Description), sprite.Parts);
            }
        }

        var selected = _bodySprites.IndexOf(Profile.Species);
        BodySpritePicker.SelectId(selected);
        if (selected >= 0)
            BodySpriteCredits.SetMessage(_bodySpriteCredits.GetValueOrDefault(Profile.Species, string.Empty));
    }

    private void AddBodySprite(ProtoId<SpeciesPrototype> species, string name, string? description, string? parts)
    {
        if (_bodySprites.Contains(species) || !_prototypeManager.TryIndex(species, out var speciesProto))
            return;

        var id = _bodySprites.Count;
        _bodySprites.Add(species);
        var tooltip = description == null ? name : $"{name}\n\n{description}";
        _bodySpriteCredits[species] = WithSpriteCredits(description ?? string.Empty, parts).Trim();
        BodySpritePicker.AddItem(name, id, speciesProto.DollPrototype, tooltip);
    }

    /// <summary>
    /// The body sprites a character could pick, in the order the cards show them. For tests.
    /// </summary>
    public IReadOnlyList<ProtoId<SpeciesPrototype>> BodySpriteOptions => _bodySprites;

    #region Colours

    private ISkinColorationStrategy? SkinStrategy()
    {
        if (Profile == null || !_prototypeManager.TryIndex(Profile.Species, out var species))
            return null;

        return _prototypeManager.Index(species.SkinColoration).Strategy;
    }

    private void SetSkinColor(Color color)
    {
        if (Profile == null)
            return;

        if (SkinStrategy() is { } strategy)
            color = strategy.InputType == SkinColorationStrategyInput.Unary
                ? strategy.FromUnary(strategy.ToUnary(color))
                : strategy.ClosestSkinColor(color);

        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithSkinColor(color));
        _markingsModel.SetOrganSkinColor(color);
        _bodyBackend.Refresh();
        ReloadProfilePreview();
    }

    /// <summary>
    /// Keeps the skin colour in what the species allows, after switching species.
    /// </summary>
    private void ClampSkinColor()
    {
        if (Profile != null)
            SetSkinColor(Profile.Appearance.SkinColor);
    }

    private void SetEyeColor(Color color)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithEyeColor(color));
        _markingsModel.SetOrganEyeColor(color);
        _bodyBackend.Refresh();
        ReloadProfilePreview();
    }

    #endregion

    #region Size

    private void InitializeSize()
    {
        HeightSlider.OnValueChanged += _ =>
        {
            if (!_updatingSize)
                SetBodySize(HeightSlider.Value, null);
        };
        WeightSlider.OnValueChanged += _ =>
        {
            if (!_updatingSize)
                SetBodySize(null, WeightSlider.Value);
        };
        HeightEdit.OnTextEntered += args => OnHeightEntered(args.Text);
        WeightEdit.OnTextEntered += args => OnWeightEntered(args.Text);
        HeightReset.OnPressed += _ => SetBodySize(0f, null);
        WeightReset.OnPressed += _ => SetBodySize(null, 0f);
    }

    private CFSize CurrentSize()
        => Profile == null ? CFSize.Medium : CFBodySize.SizeOf(_prototypeManager, Profile.Species, Profile.CFBuild);

    private void SetBodySize(float? height, float? width)
    {
        if (Profile == null)
            return;

        var build = Profile.CFBuild.Clone();
        if (height is { } h)
            build.Height = h;
        if (width is { } w)
            build.Width = w;

        // Stored within the size, so the sliders and the game agree.
        (build.Height, build.Width) = CFBodySize.Of(CurrentSize(), build);
        Profile = Profile.WithCFBuild(build);
        UpdateSizeControls();
        ReloadProfilePreview();
    }

    private void OnHeightEntered(string text)
    {
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var centimetres))
        {
            UpdateSizeControls();
            return;
        }

        SetBodySize(CFBodySize.HeightFromCentimetres(CurrentSize(), centimetres), null);
    }

    private void OnWeightEntered(string text)
    {
        if (Profile == null || !float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var kilograms))
        {
            UpdateSizeControls();
            return;
        }

        var size = CurrentSize();
        var (height, _) = CFBodySize.Of(size, Profile.CFBuild);
        SetBodySize(null, CFBodySize.WidthFromKilograms(size, height, kilograms));
    }

    /// <summary>
    /// Sets the sliders to the build's size, within the range its PF2e size allows.
    /// </summary>
    private void UpdateSizeControls()
    {
        if (Profile == null)
            return;

        var size = CurrentSize();
        var range = CFBodySize.For(size);
        var (height, width) = CFBodySize.Of(size, Profile.CFBuild);

        _updatingSize = true;
        HeightSlider.MinValue = range.MinHeight;
        HeightSlider.MaxValue = range.MaxHeight;
        HeightSlider.Value = height;
        WeightSlider.MinValue = CFBodySize.MinWidth;
        WeightSlider.MaxValue = CFBodySize.MaxWidth;
        WeightSlider.Value = width;
        _updatingSize = false;

        SizeHeading.Text = Loc.GetString("cf-editor-size", ("size", Loc.GetString($"cf-size-{size.ToString().ToLowerInvariant()}")));
        if (!HeightEdit.HasKeyboardFocus())
            HeightEdit.Text = Math.Round(CFBodySize.Centimetres(size, height)).ToString(CultureInfo.InvariantCulture);
        if (!WeightEdit.HasKeyboardFocus())
            WeightEdit.Text = Math.Round(CFBodySize.Kilograms(size, height, width)).ToString(CultureInfo.InvariantCulture);
    }

    #endregion
}
