using Content.Shared.CF.Spells;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared.CF.Spells;

public sealed partial class HexSpellSystem : EntitySystem
{
    [Dependency] private IGameTiming _timer = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnSpellActionUsed(Entity<HexSpellComponent> ent, ref CFSpellActionUsedEvent args)
    {
        if (args.Cancelled)
            return;

        // if they are not a witch or the time is before their next cast, return
        if (!TryComp<CFWitchComponent>(args.Caster, out var witch)|| _timer.CurTime < witch.NextHexCast)
        {
            _popup.PopupEntity(Loc.GetString("cf-hex-one-a-turn"), args.Caster, args.Caster);
            args.Cancel();
        }
    }
}
