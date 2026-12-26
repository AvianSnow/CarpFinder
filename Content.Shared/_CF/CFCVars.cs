using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Shared.CF;

[CVarDefs]
public sealed partial class CFCVars : CVars
{
    /// <summary>Check player-fired ranged Strikes between physics contacts using server position history.</summary>
    public static readonly CVarDef<bool> ProjectileCompensation =
        CVarDef.Create("cf.projectile_compensation", true, CVar.SERVER | CVar.ARCHIVE);

    /// <summary>
    /// GM Core's Free Archetype variant: every character gets a feat slot at levels 2 and 4 that only takes archetype
    /// feats. Clients read it too, to draw the Level Up tab.
    /// </summary>
    public static readonly CVarDef<bool> FreeArchetype =
        CVarDef.Create("cf.free_archetype", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// URL of the Discord webhook that is told when the server is up and gets what players' characters say.
    /// Empty turns both off. It is a secret: set it on the server machine, never in a committed file.
    /// </summary>
    public static readonly CVarDef<string> DiscordChatWebhook =
        CVarDef.Create("cf.discord_chat_webhook", string.Empty, CVar.SERVERONLY | CVar.CONFIDENTIAL);

    /// <summary>
    /// Id of the Discord role whose members may kick and ban from the admin chat channel
    /// (<c>admin.chat_discord_channel_id</c>) with the bot's <c>players</c>, <c>kick</c> and <c>ban</c> commands.
    /// Empty turns the commands off.
    /// </summary>
    public static readonly CVarDef<string> DiscordAdminRoleId =
        CVarDef.Create("cf.discord_admin_role_id", string.Empty, CVar.SERVERONLY);

    /// <summary>A character needs an ancestry, background, class and job before it can ready up or join.</summary>
    public static readonly CVarDef<bool> RequireCompleteCharacter =
        CVarDef.Create("cf.require_complete_character", true, CVar.SERVERONLY);

    /// <summary>
    /// GOAP brains sleep while no living player is within their <c>WakeFeet</c>, so mobs far from everyone cost nothing.
    /// Integration tests turn it off, because their heroes have no player in them.
    /// </summary>
    public static readonly CVarDef<bool> GoapSleep =
        CVarDef.Create("cf.goap_sleep", true, CVar.SERVERONLY);

    /// <summary>
    /// Light counts: dim light conceals from eyes with no low-light vision, and darkness hides from eyes with no
    /// darkvision. Off, everywhere is bright. Integration tests turn it off, because their maps were not lit for it.
    /// </summary>
    public static readonly CVarDef<bool> LightRules =
        CVarDef.Create("cf.light_rules", true, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Minutes a crew has from arriving at an adventure to break its dungeon core before the airship takes them home.
    /// 0 for no limit.
    /// </summary>
    public static readonly CVarDef<float> VoyageCoreMinutes =
        CVarDef.Create("cf.voyage_core_minutes", 30f, CVar.SERVERONLY);

    /// <summary>
    /// A tribe's leader asks a local language model what the tribe should do. Off, or with the model out of reach, the
    /// built-in rules decide, so a tribe works either way. See <c>.agent/society.md</c>.
    /// </summary>
    public static readonly CVarDef<bool> SocietyLlm =
        CVarDef.Create("cf.society_llm", false, CVar.SERVERONLY);

    /// <summary>The chat completion endpoint. The default is llama.cpp's <c>llama-server</c> on this machine.</summary>
    public static readonly CVarDef<string> SocietyLlmUrl =
        CVarDef.Create("cf.society_llm_url", "http://127.0.0.1:8080/v1/chat/completions", CVar.SERVERONLY);

    /// <summary>Seconds before an answer is given up on. A 3B model on a CPU takes a few seconds for 60 tokens.</summary>
    public static readonly CVarDef<float> SocietyLlmTimeout =
        CVarDef.Create("cf.society_llm_timeout", 20f, CVar.SERVERONLY);

    /// <summary>The shortest wait between two questions from one creature, in seconds.</summary>
    public static readonly CVarDef<float> SocietyLlmCooldown =
        CVarDef.Create("cf.society_llm_cooldown", 15f, CVar.SERVERONLY);

    /// <summary>Keeps the HUD deck open instead of closing it 5 seconds after the mouse leaves.</summary>
    public static readonly CVarDef<bool> HudDeckPinned =
        CVarDef.Create("cf.hud_deck_pinned", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Stops actions being dragged out of or rearranged on the HUD deck.</summary>
    public static readonly CVarDef<bool> HudDeckLocked =
        CVarDef.Create("cf.hud_deck_locked", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How many rows of icons the HUD deck shows.</summary>
    public static readonly CVarDef<int> HudDeckRows =
        CVarDef.Create("cf.hud_deck_rows", 2, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>How many columns each section of the HUD deck's All tab has, comma-separated.</summary>
    public static readonly CVarDef<string> HudDeckColumns =
        CVarDef.Create("cf.hud_deck_columns", "3,4,1,2", CVar.CLIENTONLY | CVar.ARCHIVE);
}
