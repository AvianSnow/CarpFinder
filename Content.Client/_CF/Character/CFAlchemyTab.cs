using System.Linq;
using Content.Shared.CF.Alchemy;
using Content.Shared.CF.Classes;
using Content.Shared.CF.Combat;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client.CF.Character;

/// <summary>The preparation tab follows the character's granted action or preparation kit.</summary>
public sealed partial class CFAlchemyTab : BoxContainer
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly CFPreparationView _view = new();
    private readonly List<byte> _batch = new();
    private Dictionary<byte, EntProtoId> _items = new();
    private (EntityUid User, EntityUid Source, CFKitKind Kind, int Level, int Remaining)? _state;
    public string TabTitle { get; private set; } = "";

    public CFAlchemyTab()
    {
        IoCManager.InjectDependencies(this);
        Margin = new Thickness(12);
        AddChild(_view);
        _view.Add = id =>
        {
            if (_state is not { } state || _batch.Count >= state.Remaining)
                return;
            _batch.Add(byte.Parse(id));
            Draw();
        };
        _view.Clear.OnPressed += _ => { _batch.Clear(); Draw(); };
        _view.Commit.OnPressed += _ =>
        {
            if (_state is not { } state || _batch.Count == 0)
                return;

            _entities.EntityNetManager.SendSystemNetworkMessage(new CFPrepareAlchemyEvent
            {
                Kind = state.Kind,
                Formulas = new(_batch),
            });
            _batch.Clear();
            Draw();
        };
    }

    public bool Refresh(EntityUid user)
    {
        var alchemy = _entities.System<CFQuickAlchemySystem>();
        var level = _entities.GetComponentOrNull<CFCombatantComponent>(user)?.Level ?? 1;
        var source = user;
        var kind = CFKitKind.Alchemy;
        int remaining;
        var kit = _entities.GetComponentOrNull<CFPreparationKitComponent>(user);
        if (kit != null)
        {
            kind = kit.Kind;
            remaining = _entities.System<CFPreparationKitSystem>().Limit(user, kind) - kit.Used;
        }
        else if (alchemy.VialAction(user) is { } action)
        {
            source = action;
            remaining = alchemy.DailyLimit(user) - _entities.GetComponent<CFVersatileVialsComponent>(action).Prepared;
        }
        else
        {
            _state = null;
            return false;
        }

        remaining = Math.Max(0, remaining);
        if (_state == (user, source, kind, level, remaining))
            return true;

        var rebuild = _state is not { } old || old.User != user || old.Source != source || old.Kind != kind || old.Level != level;
        _state = (user, source, kind, level, remaining);
        _batch.Clear();
        if (rebuild)
        {
            _items = kit == null ? alchemy.Formulas(user, source)
                : kit.Recipes.Select((item, i) => ((byte) i, item)).ToDictionary(x => x.Item1, x => x.item);
            Configure(kind);
        }

        Draw();
        return true;
    }

    private void Configure(CFKitKind kind)
    {
        var (key, color) = kind switch
        {
            CFKitKind.Sciences => ("sciences", "#98C8E8"),
            CFKitKind.Talismans => ("talismans", "#CBA7F4"),
            _ => ("alchemy", "#83D6B4"),
        };
        TabTitle = Loc.GetString($"cf-{key}-tab");
        var entries = new List<CFPreparationView.Entry>();
        foreach (var (id, item) in _items)
        {
            var proto = _prototypes.Index(item);
            var category = proto.ID switch
            {
                _ when proto.HasComp<CFBombComponent>(_entities.ComponentFactory) => "bombs",
                "CFElixirOfLifeMinor" or "CFContagionMetabolizerLesser" => "healing",
                "CFAntidoteLesser" => "defense",
                "CFPotencyCrystal" or "CFOwlbearClaw" => "strikes",
                _ => "utility",
            };
            entries.Add(new(id.ToString(), proto.Name, Loc.GetString($"cf-prep-{category}"), proto.Description,
                () => new EntityPrototypeView(item, _entities)));
        }

        _view.Configure(Loc.GetString($"cf-{key}-title"), Loc.GetString($"cf-{key}-book"),
            Loc.GetString($"cf-{key}-plan"), Loc.GetString($"cf-{key}-help"), Color.FromHex(color), entries);
        _view.Commit.Text = Loc.GetString($"cf-{key}-commit");
    }

    private void Draw()
    {
        if (_state is not { } state)
            return;
        var picks = new List<CFPreparationView.Pick>();
        foreach (var group in _batch.GroupBy(id => id))
        {
            var id = group.Key;
            picks.Add(new(id.ToString(), _prototypes.Index(_items[id]).Name, group.Count(),
                () => { _batch.Remove(id); Draw(); }));
        }
        _view.Selection(picks, state.Remaining, _ => _batch.Count < state.Remaining);
    }
}
