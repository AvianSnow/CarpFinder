// Adapted for CarpFinder from RimFortress by poeMota. MIT License with Commons Clause v1.0.
// https://github.com/RimFortress/rim-fortress-14/tree/1e8458a98e22d6de77fad44fd16fc40b6b10bf82/
// Content.Shared/_RF/Needs/Systems/ModifyNeedOnSleepSystem.cs and Resources/Prototypes/_RF/NPCs/GOAP/Needs/sleep.yml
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

using Content.Shared.Bed.Sleep;
using Robust.Shared.Random;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    // Apply the sleeping modifier at sensor cadence. Missing time during dormancy, offscreen
    // simulation or player possession does not accumulate a backlog of needs.
    private void UpdateNeeds(EntityUid uid, CFCampComponent camp)
    {
        var now = _timing.CurTime;
        if (camp.LastUpdate == TimeSpan.Zero)
        {
            camp.LastUpdate = now;
            camp.Rest = _random.NextFloat(60f, 100f);
            return;
        }

        var elapsed = Math.Clamp((float) (now - camp.LastUpdate).TotalSeconds, 0f, 1.5f);
        camp.LastUpdate = now;
        var rate = HasComp<SleepingComponent>(uid) ? 6f : -0.25f;
        camp.Rest = Math.Clamp(camp.Rest + rate * elapsed, 0f, 100f);
    }
}
