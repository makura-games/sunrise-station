using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Database;
using Content.Shared.Examine;
using Content.Shared.Ghost.Components;
using Content.Shared.Verbs;
using Robust.Shared.Network;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Предсказанный осмотр и контекстные действия Сердца Ратвара и Ковчега Правосудия.
/// </summary>
public sealed partial class SharedHeartOfRatvarSystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;

    private void InitializeExamine()
    {
        SubscribeLocalEvent<HeartOfRatvarComponent, ExaminedEvent>(OnHeartExamined);
        SubscribeLocalEvent<HeartOfRatvarComponent, GetVerbsEvent<ActivationVerb>>(AddHeartVerbs);
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, ExaminedEvent>(OnArkExamined);
    }

    private void AddHeartVerbs(Entity<HeartOfRatvarComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (!_cultistQuery.HasComponent(user))
            return;

        if (ent.Comp.CurseDial && TryFindNearbyDial(ent, out var dial))
        {
            var dialEnt = dial;
            args.Verbs.Add(new ActivationVerb
            {
                Text = Loc.GetString("clockwork-heart-verb-install-dial"),
                Act = () =>
                {
                    if (_net.IsServer)
                        RaiseLocalEvent(ent.Owner, new ClockworkHeartInstallDialVerbEvent(dialEnt, user));
                },
                Impact = LogImpact.Medium,
            });
        }

        if (!ent.Comp.CurseDial)
        {
            args.Verbs.Add(new ActivationVerb
            {
                Text = Loc.GetString("clockwork-heart-verb-enchant"),
                Act = () =>
                {
                    if (_net.IsServer)
                        RaiseLocalEvent(ent.Owner, new ClockworkHeartEnchantVerbEvent(user));
                },
                Impact = LogImpact.Low,
            });
        }
    }

    /// <summary>
    /// Ищет деталь циферблата в радиусе установки у Сердца Ратвара.
    /// </summary>
    public bool TryFindNearbyDial(Entity<HeartOfRatvarComponent> heart, out Entity<ClockworkPartComponent> dial)
    {
        dial = default;
        if (!_xformQuery.TryGetComponent(heart.Owner, out var heartXform))
            return false;

        var partQuery = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (partQuery.MoveNext(out var uid, out var part, out var xform))
        {
            if (part.PartType != ClockworkPartType.Dial)
                continue;

            if (_transform.InRange(xform.Coordinates, heartXform.Coordinates, heart.Comp.DialInstallRange))
            {
                dial = (uid, part);
                return true;
            }
        }

        return false;
    }

    private void OnHeartExamined(Entity<HeartOfRatvarComponent> ent, ref ExaminedEvent args)
    {
        var isCultist = _cultistQuery.HasComponent(args.Examiner);

        if (ent.Comp.TotalCurses > 0)
        {
            if (ent.Comp.CurseDial)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-dial-cult" : "clockwork-heart-examine-dial-crew"));
            if (ent.Comp.CurseUpper)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-upper-cult" : "clockwork-heart-examine-upper-crew"));
            if (ent.Comp.CurseLower)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-lower-cult" : "clockwork-heart-examine-lower-crew"));
        }
        else if (isCultist && !ent.Comp.Summoning)
        {
            args.PushMarkup(Loc.GetString("clockwork-heart-examine-ready", ("cost", ent.Comp.SummonArkPowerCost)));
        }

        if (isCultist && ent.Comp.Overheated)
            args.PushMarkup(Loc.GetString("clockwork-heart-examine-overheated"));
    }

    private void OnArkExamined(Entity<ArkOfClockworkJusticarComponent> ent, ref ExaminedEvent args)
    {
        var isCultOrGhost = _cultistQuery.HasComponent(args.Examiner) || _ghostQuery.HasComponent(args.Examiner);
        string key;

        if (ent.Comp.Disrupting)
        {
            key = isCultOrGhost ? "clockwork-ark-examine-disrupting-cult" : "clockwork-ark-examine-disrupting-crew";
        }
        else if (ent.Comp.Breaching)
        {
            key = isCultOrGhost ? "clockwork-ark-examine-breaching-cult" : "clockwork-ark-examine-breaching-crew";
        }
        else
        {
            var stage = ent.Comp.ActivationStage;
            key = stage switch
            {
                ClockworkArkStage.Invocation => isCultOrGhost ? "clockwork-ark-examine-stage-1-cult" : "clockwork-ark-examine-stage-1-crew",
                ClockworkArkStage.Charging => isCultOrGhost ? "clockwork-ark-examine-stage-2-cult" : "clockwork-ark-examine-stage-2-crew",
                _ => isCultOrGhost ? "clockwork-ark-examine-stage-3-cult" : "clockwork-ark-examine-stage-3-crew",
            };
        }

        args.PushMarkup(Loc.GetString(key));
    }
}

/// <summary>Локальное серверное событие установки циферблата из контекстного меню Сердца Ратвара.</summary>
public sealed class ClockworkHeartInstallDialVerbEvent(Entity<ClockworkPartComponent> dial, EntityUid user) : EntityEventArgs
{
    public readonly Entity<ClockworkPartComponent> Dial = dial;
    public readonly EntityUid User = user;
}

/// <summary>Локальное серверное событие открытия меню чар из контекстного меню Сердца Ратвара.</summary>
public sealed class ClockworkHeartEnchantVerbEvent(EntityUid user) : EntityEventArgs
{
    public readonly EntityUid User = user;
}
