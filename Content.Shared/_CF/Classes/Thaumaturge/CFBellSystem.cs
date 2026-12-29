using System.Linq;
using Content.Shared.Verbs;

namespace Content.Shared.CF.Classes;

/// <summary>A bell implement, and which of its two tones it is rung with.</summary>
[RegisterComponent]
public sealed partial class CFBellComponent : Component
{
    [DataField]
    public bool Clumsy;
}

/// <summary>
/// Ring Bell is a reaction, which fires by itself, so what it gives (enfeebled or clumsy) is set beforehand on the bell.
/// </summary>
public sealed partial class CFBellSystem : EntitySystem
{
    [Dependency] private CFImplementSystem _implements = default!;

    /// <summary>The effect mode of the user's bell: 0 for enfeebled, 1 for clumsy.</summary>
    public byte Mode(EntityUid user)
    {
        foreach (var item in _implements.OnPerson(user))
        {
            if (CompOrNull<CFBellComponent>(item) is { Clumsy: true })
                return 1;
        }

        return 0;
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<CFBellComponent> bell, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_implements.OnPerson(args.User).Contains(bell.Owner))
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(bell.Comp.Clumsy ? "cf-bell-ring-enfeebled" : "cf-bell-ring-clumsy"),
            Act = () => bell.Comp.Clumsy = !bell.Comp.Clumsy,
        });
    }
}
