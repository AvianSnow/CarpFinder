using System.Numerics;
using Content.Client.GameTicking;
using Content.Client.Resources;
using Content.Shared.CF.Time;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Weather;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Timing;

namespace Content.Client.CF.Hud;

/// <summary>What part of the day it is, which picks the picture of the sky.</summary>
public enum CFSkyPhase : byte
{
    Dawn,
    Noon,
    Afternoon,
    Dusk,
    Night,
    LateNight,
}

/// <summary>What falls from the sky, or hides it.</summary>
public enum CFSkyWeather : byte
{
    Clear,
    Cloudy,
    Rain,
    Storm,
}

/// <summary>
/// The sky over the player: a small framed picture of the hour and the weather, with the day under it. Only a theme with
/// a skin has it.
/// </summary>
public sealed partial class CFSkyPanel : BoxContainer
{
    private const string Pictures = "/Textures/_CF/Interface/Pack/Weather/";

    /// <summary>The hour a round begins, as on papers (<c>CFPaperCheckSystem.Today</c>).</summary>
    private const double DawnHour = 6;

    private const float RefreshSeconds = 1f;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IResourceCache _cache = default!;

    private readonly TextureRect _picture = new()
    {
        TextureScale = new Vector2(2, 2),
        HorizontalAlignment = HAlignment.Center,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private readonly PanelContainer _panel = new();
    private readonly Label _day = new() { Align = Label.AlignMode.Center };
    private string _shown = string.Empty;
    private float _refresh;

    public CFSkyPanel()
    {
        IoCManager.InjectDependencies(this);
        Orientation = LayoutOrientation.Vertical;
        SeparationOverride = 2;
        MouseFilter = MouseFilterMode.Stop;
        AddChild(_picture);
        _panel.AddChild(_day);
        AddChild(_panel);
    }

    public void ApplyTheme()
    {
        _panel.PanelOverride = CFHudPalette.Small();
        _shown = string.Empty;
        _refresh = 0f;
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        _refresh -= args.DeltaSeconds;
        if (_refresh > 0f || CFHudPalette.Skin is not { } skin)
            return;

        _refresh = RefreshSeconds;
        var rate = 4f;
        var clocks = _entities.AllEntityQueryEnumerator<CFTimeComponent>();
        if (clocks.MoveNext(out _, out var clock))
            rate = clock.InGameSecondsPerRealSecond;

        var since = _timing.CurTime - _entities.System<ClientGameTicker>().RoundStartTimeSpan;
        var hours = DawnHour + Math.Max(0, since.TotalHours) * rate;
        var phase = Phase(hours % 24);
        var weather = WeatherOverPlayer();
        var name = $"{skin.Sky}_{Picture(phase, weather)}";
        var day = (int) (hours / 24) + 1;
        if (name + day == _shown)
            return;

        _shown = name + day;
        _picture.Texture = _cache.GetTexture(Pictures + name + ".png");
        _day.Text = Loc.GetString("cf-hud-sky-day", ("day", day));
        ToolTip = Loc.GetString("cf-hud-sky-tooltip",
            ("day", day),
            ("phase", Loc.GetString($"cf-hud-sky-{phase.ToString().ToLowerInvariant()}")),
            ("weather", Loc.GetString($"cf-hud-sky-{weather.ToString().ToLowerInvariant()}")));
    }

    private CFSkyWeather WeatherOverPlayer()
    {
        if (_player.LocalEntity is not { } player || !_entities.TryGetComponent(player, out TransformComponent? xform))
            return CFSkyWeather.Clear;

        var found = CFSkyWeather.Clear;
        var effects = _entities.AllEntityQueryEnumerator<WeatherStatusEffectComponent, StatusEffectComponent, MetaDataComponent>();
        while (effects.MoveNext(out _, out var effect, out var meta))
        {
            if (effect.AppliedTo != xform.MapUid)
                continue;

            var kind = Kind(meta.EntityPrototype?.ID ?? string.Empty);
            if (kind > found)
                found = kind;
        }

        return found;
    }

    public static CFSkyWeather Kind(string weather)
    {
        return weather.Contains("Storm") ? CFSkyWeather.Storm
            : weather.Contains("Rain") ? CFSkyWeather.Rain
            : CFSkyWeather.Cloudy;
    }

    public static CFSkyPhase Phase(double hour)
    {
        return hour switch
        {
            < 5 => CFSkyPhase.LateNight,
            < 9 => CFSkyPhase.Dawn,
            < 14 => CFSkyPhase.Noon,
            < 18 => CFSkyPhase.Afternoon,
            < 21 => CFSkyPhase.Dusk,
            _ => CFSkyPhase.Night,
        };
    }

    /// <summary>The pack paints bad weather by day, at dusk and at night only.</summary>
    public static string Picture(CFSkyPhase phase, CFSkyWeather weather)
    {
        if (weather == CFSkyWeather.Clear)
            return phase == CFSkyPhase.LateNight ? "late_night" : phase.ToString().ToLowerInvariant();

        var light = phase switch
        {
            CFSkyPhase.Dawn or CFSkyPhase.Dusk => "dusk",
            CFSkyPhase.Night or CFSkyPhase.LateNight => "night",
            _ => "day",
        };
        return weather.ToString().ToLowerInvariant() + "_" + light;
    }
}
