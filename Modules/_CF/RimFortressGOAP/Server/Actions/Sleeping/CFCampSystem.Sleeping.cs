// Adapted for CarpFinder from RimFortress by poeMota. MIT License with Commons Clause v1.0.
// https://github.com/RimFortress/rim-fortress-14/tree/1e8458a98e22d6de77fad44fd16fc40b6b10bf82/
// Content.Server/_RF/NPC/GOAP/Actions/Sleeping/{Sleep,WakeUp}.cs and Resources/Prototypes/_RF/NPCs/GOAP/Needs/sleep.yml
/*
-------------------------------------------------------------------------------
“Commons Clause” License Condition v1.0

The Software is provided to you by the Licensor under the License, as defined
below, subject to the following condition.

Without limiting other conditions in the License, the grant of rights under
the License will not include, and the License does not grant to you, the
right to Sell the Software.

For purposes of the foregoing, “Sell” means practicing any or all of the
rights granted to you under the License to provide to third parties, for a fee
or other consideration (including without limitation fees for hosting or
consulting/ support services related to the Software), a product or service
whose value derives, entirely or substantially, from the functionality of the
Software. Any license notice or attribution required by the License must also
include this Commons Clause License Condition notice.

Software: The RimFortress Project
License: MIT License
Licensor: poeMota
-------------------------------------------------------------------------------

MIT License

Copyright (c) 2025 poeMota

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
-------------------------------------------------------------------------------
*/

using Content.Server.CF.GOAP.Society;
using Content.Shared.Bed.Sleep;
using Robust.Shared.Random;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    [Dependency] private SleepingSystem _sleeping = default!;

    internal bool RunRest(Entity<CFGOAPComponent> ent)
    {
        if (!TryComp(ent, out CFCampComponent? camp) || camp.Offer != Rest
            || !TryComp(camp.Tribe, out CFGOAPTribeComponent? tribe)
            || !Available(ent, camp) || _timing.CurTime < camp.RestAfter)
            return true;

        if (camp.Nap != null)
            return CompOrNull<SleepingComponent>(ent) != camp.Nap || camp.Rest >= camp.WakeAt
                || _timing.CurTime >= camp.Deadline;

        if (camp.Bed == null && FindBed(ent, tribe) is { } bed)
        {
            camp.Bed = bed;
            _tribes.Claim(tribe, bed, ent);
        }

        if (camp.Bed is { } target)
        {
            if (FreeBed(ent, tribe, target) && _timing.CurTime < ent.Comp.StepTime + TimeSpan.FromSeconds(8))
            {
                if (WalkToBed(ent, target))
                    return false;
            }

            if (!FreeBed(ent, tribe, target) || !InReach(ent, target, 1.2f))
            {
                _tribes.Release(tribe, target, ent);
                camp.Bed = null;
            }
        }

        // Rest beside the bed, or on the ground if there is no accessible one. Buckling
        // would grant a full character long rest and start the player bed timer.
        _steering.Stop(ent.Owner);
        if (HasComp<SleepingComponent>(ent) || !_sleeping.TrySleeping(ent.Owner)
            || !TryComp(ent, out SleepingComponent? nap))
            return true;

        camp.Nap = nap;
        camp.WakeAt = _random.NextFloat(70f, 90f);
        camp.Deadline = _timing.CurTime + TimeSpan.FromSeconds(18);
        return false;
    }

    private void EndRest(EntityUid uid, CFCampComponent camp)
    {
        if (camp.Bed is { } bed && TryComp(camp.Tribe, out CFGOAPTribeComponent? tribe))
            _tribes.Release(tribe, bed, uid);

        camp.Bed = null;
        camp.RestAfter = _timing.CurTime + TimeSpan.FromSeconds(30);
        var nap = camp.Nap;
        camp.Nap = null;
        if (nap != null && !TerminatingOrDeleted(uid) && CompOrNull<SleepingComponent>(uid) == nap)
            _sleeping.TryWaking((uid, nap));
    }
}
