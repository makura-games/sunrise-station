using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.ActionBlocker;
using Content.Shared.FixedPoint;
using Content.Shared.Item;
using Content.Shared.Ninja.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Physics.Systems;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialComboSystem
{
    // Условия приёмов, которые отслеживаются между действиями бойца.
    [Dependency] private StatusEffectsSystem _statuses = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    private void InitializeTechniques()
    {
        SubscribeLocalEvent<MetaDataComponent, SunriseBeforeMeleeDamageEvent>(OnMeleeDamage);
        SubscribeLocalEvent<MartialKnowledgeComponent, ThrowEvent>(OnThrow);
        SubscribeLocalEvent<GunComponent, GunShotEvent>(OnShot);
        SubscribeLocalEvent<MartialKnowledgeComponent, MoveEvent>(OnMove);
    }

    private void OnThrow(Entity<MartialKnowledgeComponent> ent, ref ThrowEvent args)
    {
        if (HasComp<ItemComponent>(args.Thrown) && ent.Comp.Active is { } style
            && _styles.TryGetArt(style, out var art) && art.SurpriseDelay is { } delay)
            BreakSurprise(ent.Owner, delay);
    }

    private void OnShot(Entity<GunComponent> ent, ref GunShotEvent args)
    {
        if (TryComp<MartialKnowledgeComponent>(args.User, out var knowledge) && knowledge.Active is { } style
            && _styles.TryGetArt(style, out var art) && art.SurpriseDelay is { } delay)
            BreakSurprise(args.User, delay);
    }

    private void BreakSurprise(EntityUid user, float delay)
    {
        EnsureComp<MartialRuntimeComponent>(user).SurpriseReady = _timing.CurTime + TimeSpan.FromSeconds(delay);
        Reveal(user);
    }

    private void Reveal(EntityUid user)
    {
        if (HasComp<SpaceNinjaComponent>(user) && TryComp<StealthComponent>(user, out var stealth))
            _stealth.SetVisibility(user, 1, stealth);
    }

    private void OnMove(Entity<MartialKnowledgeComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.Active is { } style && _styles.TryGetArt(style, out var art) && art.ChargeWhileStill
            && _physics.GetMapLinearVelocity(ent.Owner).LengthSquared() > 0.25f)
            EnsureComp<MartialRuntimeComponent>(ent.Owner).StillSince = _timing.CurTime;
    }

    private void OnMeleeDamage(Entity<MetaDataComponent> ent, ref SunriseBeforeMeleeDamageEvent args)
    {
        // Мимчаки заменяют кулак целиком, включая автоматический урон выносливости от ушибов.
        if (!args.Wide && args.Weapon == args.User && _styles.HasAbility(args.User, MartialAbility.MimeChucks)
            && args.Snapshot?.Target is { Dead: false })
        {
            args.Damage = new();
            return;
        }

        if (_statuses.HasStatusEffect(args.Target, "SunriseMartialExposed"))
        {
            foreach (var type in args.Damage.DamageDict.Keys)
            {
                if (type.Id is "Blunt" or "Slash" or "Piercing")
                    args.Damage.DamageDict[type] *= 1.25f;
            }
        }

        if (TryComp<MartialKnowledgeComponent>(args.Target, out var defender) && defender.Active is { } defense
            && _styles.TryGetArt(defense, out var school) && school.ChargeWhileStill
            && args.Snapshot?.Target is { Unarmed: true, Speed: <= 0.5f } && _blocker.CanInteract(args.Target, null))
        {
            var state = EnsureComp<MartialRuntimeComponent>(args.Target);
            if (_timing.CurTime - state.StillSince >= TimeSpan.FromSeconds(1))
            {
                state.Power = Math.Min(3, (state.PowerEnds > _timing.CurTime ? state.Power : 1f) * 1.2f);
                state.PowerEnds = _timing.CurTime + TimeSpan.FromSeconds(5);
            }
        }

        if (TryComp<MartialKnowledgeComponent>(ent, out var knowledge) && knowledge.Active is { } style
            && _styles.TryGetArt(style, out var art) && art.SurpriseDelay != null
            && (args.Unarmed || args.Damage.DamageDict.TryGetValue("Slash", out var slash) && slash > FixedPoint2.Zero)
            && (!TryComp<MartialRuntimeComponent>(ent, out var runtime) || _timing.CurTime >= runtime.SurpriseReady))
            args.Damage *= 2f;
    }
}
