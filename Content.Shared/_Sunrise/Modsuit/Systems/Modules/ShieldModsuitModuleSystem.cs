using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Поглощает атаки по владельцу костюма, пока щит заряжен.
/// </summary>
public sealed partial class ShieldModsuitModuleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShieldModsuitModuleComponent, ModsuitModuleRelayedEvent<DamageModifyEvent>>(OnDamageModify);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<RechargingModsuitShieldComponent>();
        while (query.MoveNext(out var uid, out var recharging))
        {
            if (recharging.ReadyTime <= _timing.CurTime)
                RemCompDeferred<RechargingModsuitShieldComponent>(uid);
        }
    }

    private void OnDamageModify(Entity<ShieldModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<DamageModifyEvent> args)
    {
        // Без источника урон наносят не атаки, а среда: холод, радиация, голод.
        if (args.Args.Origin is not { } origin
            || origin == args.Modsuit.Comp.Wearer
            || !args.Args.Damage.AnyPositive())
        {
            return;
        }

        var ready = !HasComp<RechargingModsuitShieldComponent>(ent) && _modsuit.HasCharge(args.Modsuit, ent.Comp.BlockCost);

        if (ready && args.Args.Damage.GetTotal() <= ent.Comp.FreeDamage)
        {
            args.Args.Damage = new DamageSpecifier();
            return;
        }

        StartRecharge(ent);

        if (!ready)
            return;

        args.Args.Damage = new DamageSpecifier();
        _modsuit.ChangeCharge(args.Modsuit, -ent.Comp.BlockCost);

        // Попадание пули клиент стрелка не предсказывает, поэтому звук для всех шлёт сервер.
        if (_net.IsClient)
            return;

        _audio.PlayPvs(ent.Comp.BlockSound, args.Modsuit);
        _audio.PlayPvs(ent.Comp.BreakSound, args.Modsuit);
    }

    /// <summary>
    /// Начинает перезарядку, а если она уже идёт, то заново.
    /// </summary>
    private void StartRecharge(Entity<ShieldModsuitModuleComponent> ent)
    {
        var recharging = EnsureComp<RechargingModsuitShieldComponent>(ent);
        recharging.ReadyTime = _timing.CurTime + ent.Comp.RechargeDelay;
        Dirty(ent, recharging);
    }
}
