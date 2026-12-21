// Adapted for CarpFinder from RimFortress by poeMota. MIT License with Commons Clause v1.0.
// https://github.com/RimFortress/rim-fortress-14/tree/1e8458a98e22d6de77fad44fd16fc40b6b10bf82/
// Content.Server/_RF/NPC/GOAP/Actions/Conversation/{StartConversation,AcceptConversation,Conversation}.cs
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
using Robust.Shared.Random;

namespace Content.Server.CF.GOAP.Camp;

public sealed partial class CFCampSystem
{
    private static readonly string[] Topics = ["watch", "supper", "tunnel"];
    private static readonly string[] Lines = ["open", "reply", "end"];

    internal bool RunConversation(Entity<CFGOAPComponent> ent)
    {
        if (!TryComp(ent, out CFCampComponent? camp) || camp.Offer != Talk || !Available(ent, camp)
            || _timing.CurTime < camp.TalkAfter || !TryComp(camp.Tribe, out CFGOAPTribeComponent? tribe))
            return true;

        if (camp.Partner == null && !Invite(ent, camp))
            return true;

        if (camp.Partner is not { } partner || TerminatingOrDeleted(partner)
            || !TryComp(partner, out CFCampComponent? other) || other.Partner != ent.Owner
            || !TryComp(partner, out CFGOAPComponent? brain) || !brain.Awake || brain.Paused
            || !Available((partner, brain), other) || (brain.Facts & (ulong) Urgent) != 0
            || Transform(partner).MapID != Transform(ent).MapID || _timing.CurTime >= camp.Deadline)
            return true;

        // Accepting is itself a planned action. Neither actor speaks until both have arrived.
        if (!camp.Speaker)
        {
            camp.Accepted = true;
            Face(ent, partner);
            return false;
        }

        if (!other.Accepted)
            return _timing.CurTime >= ent.Comp.StepTime + TimeSpan.FromSeconds(2);

        if (!InReach(ent, partner, 1.8f))
        {
            _steering.Navigate(ent.Owner, _transform.GetWorldPosition(partner), null, alone: true);
            return false;
        }

        Face(ent, partner);
        if (_timing.CurTime < camp.NextLine)
            return false;

        if (camp.Turn == 0)
            camp.Topic = _random.Pick(Topics);

        var speaker = camp.Turn == 1 ? partner : ent.Owner;
        SayKey(speaker, $"cf-camp-{camp.Topic}-{Lines[camp.Turn]}");
        camp.NextLine = _timing.CurTime + TimeSpan.FromSeconds(1.6);
        if (++camp.Turn < Lines.Length)
            return false;

        SatisfySocialNeed(ent, tribe);
        SatisfySocialNeed(partner, tribe);
        return true;
    }
}
