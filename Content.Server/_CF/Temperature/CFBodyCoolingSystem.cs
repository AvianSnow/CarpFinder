using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Temperature.Components;

namespace Content.Server.CF.Temperature;

/// <summary>
/// Brings an overheated body back toward its normal temperature within seconds once it is away from the heat.
/// Stock cools a body only by conducting into the air, which takes over half an hour from a fire's heat and less
/// still in clothes, so a player who brushed a fire kept taking heat damage long after.
/// It never cools a body that is on fire, nor below the air around it, so a burning room still burns.
/// Cold is left to stock.
/// </summary>
public sealed partial class CFBodyCoolingSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private TemperatureSystem _temperature = default!;

    /// <summary>
    /// The share of the excess heat lost each second. At 0.2 a body at 450 K is under stock's 325 K damage line in
    /// about 11 seconds.
    /// </summary>
    public const float CoolingRate = 0.2f;

    /// <summary>Degrees above normal that a body is left alone at, as stock's regulator does.</summary>
    public const float Comfortable = 2f;

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<ThermalRegulatorComponent, TemperatureComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var regulator, out var temperature, out var xform))
        {
            var normal = regulator.NormalBodyTemperature;
            if (temperature.Temperature <= normal + Comfortable)
                continue;

            if (TryComp(uid, out FlammableComponent? flammable) && flammable.OnFire)
                continue;

            var target = normal;
            if (_atmosphere.GetContainingMixture((uid, xform)) is { } air)
                target = MathF.Max(target, air.Temperature);

            var excess = temperature.Temperature - target;
            if (excess <= Comfortable)
                continue;

            var lost = excess * (1f - MathF.Exp(-CoolingRate * frameTime));
            _temperature.ChangeHeat((uid, temperature), -lost * temperature.HeatCapacity, ignoreHeatResistance: true);
        }
    }
}
