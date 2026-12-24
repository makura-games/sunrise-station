using Content.Server._Sunrise.BodyVault;
using Content.Server._Sunrise.Helpers;
using Content.Server.Administration.Logs;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Database;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.Ghost;
using Content.Shared.Humanoid;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.TribeNests;

/// <summary>
/// Растит племя вокруг гнезда: забирает тела, откладывает за них яйца и решает, когда яйца достаются призракам.
/// </summary>
public sealed partial class TribeNestSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private BodyVaultSystem _vault = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private GhostRoleSystem _ghostRole = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SurroundingsSystem _surroundings = default!;

    [Dependency] private EntityQuery<BodyVaultComponent> _vaultQuery = default!;
    [Dependency] private EntityQuery<GhostRoleRaffleComponent> _raffleQuery = default!;
    [Dependency] private EntityQuery<TribeEggComponent> _eggQuery = default!;
    [Dependency] private EntityQuery<TribeMemberComponent> _memberQuery = default!;
    [Dependency] private EntityQuery<TribeNestComponent> _nestQuery = default!;

    /// <summary>
    /// Как часто гнездо осматривается вокруг.
    /// </summary>
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private readonly HashSet<Entity<HumanoidProfileComponent>> _bodies = new();
    private readonly HashSet<Entity<TribeEggComponent>> _eggs = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TribeNestComponent, ExaminedEvent>(OnNestExamined);
        SubscribeLocalEvent<TribeNestComponent, DestructionEventArgs>(OnNestDestroyed);
        SubscribeLocalEvent<TribeNestComponent, ComponentShutdown>(OnNestShutdown);

        SubscribeLocalEvent<TribeEggComponent, ExaminedEvent>(OnEggExamined);
        SubscribeLocalEvent<TribeEggComponent, ComponentShutdown>(OnEggShutdown);

        SubscribeLocalEvent<TribeMemberComponent, GhostRoleSpawnerUsedEvent>(OnMemberHatched);
    }

    private void OnNestExamined(Entity<TribeNestComponent> ent, ref ExaminedEvent args)
    {
        if (_vaultQuery.TryComp(ent, out var vault) && vault.Bodies.Count > 0)
            args.PushMarkup(Loc.GetString("sunrise-tribe-nests-examine-bodies", ("count", vault.Bodies.Count)));

        // Как растёт племя, знает только оно само.
        if (_memberQuery.HasComp(args.Examiner))
            args.PushMarkup(GetGrowthText(ent));
    }

    private void OnNestDestroyed(Entity<TribeNestComponent> ent, ref DestructionEventArgs args)
    {
        var query = EntityQueryEnumerator<TribeMemberComponent>();
        while (query.MoveNext(out var uid, out var member))
        {
            if (member.Nest == ent.Owner)
                _popup.PopupEntity(Loc.GetString("sunrise-tribe-nests-destroyed"), uid, uid, PopupType.LargeCaution);
        }
    }

    private void OnNestShutdown(Entity<TribeNestComponent> ent, ref ComponentShutdown args)
    {
        foreach (var egg in ent.Comp.Eggs)
        {
            SetEggState(egg, TribeEggState.Cold);
        }
    }

    private void OnEggExamined(Entity<TribeEggComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.State switch
        {
            TribeEggState.Ready => "sunrise-tribe-nests-examine-egg-ready",
            TribeEggState.Asleep => "sunrise-tribe-nests-examine-egg-asleep",
            _ => "sunrise-tribe-nests-examine-egg-cold",
        }));
    }

    private void OnEggShutdown(Entity<TribeEggComponent> ent, ref ComponentShutdown args)
    {
        ForgetEgg(ent);
    }

    private void OnMemberHatched(Entity<TribeMemberComponent> ent, ref GhostRoleSpawnerUsedEvent args)
    {
        if (!_eggQuery.TryComp(args.Spawner, out var egg))
            return;

        ent.Comp.Nest = egg.Nest;
        ForgetEgg((args.Spawner, egg));

        // О новом члене племени клиенты ещё не знают, поэтому и текст, и звук привязаны к месту.
        var coordinates = Transform(ent).Coordinates;
        _popup.PopupCoordinates(Loc.GetString("sunrise-tribe-nests-hatched"), coordinates, PopupType.Medium);
        _audio.PlayPvs(egg.HatchSound, coordinates);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<TribeNestComponent, BodyVaultComponent>();
        while (query.MoveNext(out var uid, out var nest, out var vault))
        {
            if (_timing.CurTime < nest.NextUpdate)
                continue;

            nest.NextUpdate = _timing.CurTime + UpdateInterval;

            UpdateTarget((uid, nest, vault));
            AdoptEggs((uid, nest));
            UpdateOffering((uid, nest));
            UpdateEggs((uid, nest));
        }
    }

    /// <summary>
    /// Гнездо заранее показывает, к какому телу тянется, и забирает его, только если тело за это время не унесли.
    /// </summary>
    private void UpdateTarget(Entity<TribeNestComponent, BodyVaultComponent> ent)
    {
        var (uid, nest, _) = ent;

        if (nest.Target is { } target && CanTake(ent, target))
        {
            if (_timing.CurTime >= nest.TakeTime)
                TakeBody(ent, target);

            return;
        }

        nest.Target = FindBody(ent);
        if (nest.Target is not { } found)
            return;

        nest.TakeTime = _timing.CurTime + nest.TakeDelay;
        _popup.PopupEntity(Loc.GetString("sunrise-tribe-nests-reaching"), found, PopupType.MediumCaution);
        _audio.PlayPvs(nest.ReachSound, uid);
    }

    private EntityUid? FindBody(Entity<TribeNestComponent, BodyVaultComponent> ent)
    {
        _bodies.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp1.TakeRange, _bodies, LookupFlags.Uncontained);

        foreach (var body in _bodies)
        {
            if (CanTake(ent, body))
                return body;
        }

        return null;
    }

    private bool CanTake(Entity<TribeNestComponent, BodyVaultComponent> ent, EntityUid body)
    {
        // Раненый соплеменник ещё может подняться, гнездо берёт только погибших.
        if (_memberQuery.HasComp(body) && !_mobState.IsDead(body))
            return false;

        return _vault.CanStore((ent, ent.Comp2), body) &&
               _transform.InRange(ent.Owner, body, ent.Comp1.TakeRange);
    }

    private void TakeBody(Entity<TribeNestComponent, BodyVaultComponent> ent, EntityUid body)
    {
        var (uid, nest, vault) = ent;

        nest.Target = null;
        if (!_vault.TryStore((uid, vault), body))
            return;

        nest.Offering++;

        _audio.PlayPvs(nest.TakeSound, uid);
        _popup.PopupEntity(Loc.GetString("sunrise-tribe-nests-taken"), uid, PopupType.MediumCaution);
        _adminLogger.Add(LogType.Action,
            LogImpact.Medium,
            $"{ToPrettyString(uid):nest} took the body of {ToPrettyString(body):target}");
    }

    /// <summary>
    /// Принимает яйца, которые гнездо не откладывало: в лагере они лежат с самого начала.
    /// </summary>
    private void AdoptEggs(Entity<TribeNestComponent> ent)
    {
        _eggs.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, ent.Comp.MaxEggRange, _eggs, LookupFlags.Uncontained);

        foreach (var egg in _eggs)
        {
            if (egg.Comp.Nest == null)
                AddEgg(ent, egg);
        }
    }

    /// <summary>
    /// Меняет накопленные тела на яйцо, если прошла передышка и племени есть куда расти.
    /// </summary>
    private void UpdateOffering(Entity<TribeNestComponent> ent)
    {
        if (ent.Comp.Offering < ent.Comp.BodiesPerEgg || _timing.CurTime < ent.Comp.NextEgg || !HasRoom(ent))
            return;

        ent.Comp.Offering -= ent.Comp.BodiesPerEgg;
        ent.Comp.NextEgg = _timing.CurTime + ent.Comp.EggInterval;
        LayEgg(ent);

        _audio.PlayPvs(ent.Comp.EggSound, ent);
        _popup.PopupEntity(Loc.GetString("sunrise-tribe-nests-egg-laid"), ent, PopupType.Medium);
        _adminLogger.Add(LogType.Action, LogImpact.Low, $"{ToPrettyString(ent):nest} laid an egg");
    }

    private void LayEgg(Entity<TribeNestComponent> ent)
    {
        // В тесноте яйцо остаётся прямо под гнездом.
        _surroundings.TryFindFreeSpot(Transform(ent).Coordinates,
            ent.Comp.MinEggRange,
            ent.Comp.MaxEggRange,
            out var spot);

        var egg = Spawn(ent.Comp.Egg, spot);
        AddEgg(ent, (egg, EnsureComp<TribeEggComponent>(egg)));
    }

    private static void AddEgg(Entity<TribeNestComponent> nest, Entity<TribeEggComponent> egg)
    {
        egg.Comp.Nest = nest.Owner;
        nest.Comp.Eggs.Add(egg);
    }

    /// <summary>
    /// Открывает призракам столько яиц, сколько соплеменников ещё может прокормить гнездо.
    /// </summary>
    private void UpdateEggs(Entity<TribeNestComponent> ent)
    {
        var room = _player.PlayerCount >= ent.Comp.MinPlayers ? ent.Comp.MaxMembers - CountMembers(ent) : 0;

        foreach (var egg in ent.Comp.Eggs)
        {
            // Начатый розыгрыш роли доводится до конца, даже если кто-то вышел с сервера.
            var ready = room > 0 || _raffleQuery.HasComp(egg);
            SetEggState(egg, ready ? TribeEggState.Ready : TribeEggState.Asleep);

            if (ready)
                room--;
        }
    }

    private void SetEggState(EntityUid uid, TribeEggState state)
    {
        if (!_eggQuery.TryComp(uid, out var egg) ||
            egg.State == state ||
            !TryComp<GhostRoleComponent>(uid, out var role))
        {
            return;
        }

        egg.State = state;

        if (state == TribeEggState.Ready)
            _ghostRole.RegisterGhostRole((uid, role));
        else
            _ghostRole.UnregisterGhostRole((uid, role));
    }

    private void ForgetEgg(Entity<TribeEggComponent> egg)
    {
        if (_nestQuery.TryComp(egg.Comp.Nest, out var nest))
            nest.Eggs.Remove(egg);
    }

    /// <summary>
    /// Есть ли в племени место для ещё одного яйца. Уже отложенные яйца место занимают.
    /// </summary>
    private bool HasRoom(Entity<TribeNestComponent> ent)
    {
        return CountMembers(ent) + ent.Comp.Eggs.Count < ent.Comp.MaxMembers;
    }

    /// <summary>
    /// Считает живых членов племени. Тот, кого покинул игрок, места не занимает.
    /// </summary>
    private int CountMembers(EntityUid nest)
    {
        var count = 0;

        var query = EntityQueryEnumerator<TribeMemberComponent, MindContainerComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var member, out var mind, out var mobState))
        {
            if (member.Nest == nest && mind.HasMind && !_mobState.IsDead(uid, mobState))
                count++;
        }

        return count;
    }

    private string GetGrowthText(Entity<TribeNestComponent> ent)
    {
        if (!HasRoom(ent))
            return Loc.GetString("sunrise-tribe-nests-examine-full");

        var needed = ent.Comp.BodiesPerEgg - ent.Comp.Offering;
        return needed > 0
            ? Loc.GetString("sunrise-tribe-nests-examine-needed", ("count", needed))
            : Loc.GetString("sunrise-tribe-nests-examine-soon");
    }
}
