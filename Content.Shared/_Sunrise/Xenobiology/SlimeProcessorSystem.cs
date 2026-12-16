using System.Numerics;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Power;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Xenobiology;

public sealed partial class SlimeProcessorSystem : EntitySystem
{
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;
    [Dependency] private SharedPowerReceiverSystem _receiver = default!;
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedJitteringSystem _jitteringSystem = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private SharedAudioSystem _audioSystem = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeProcessorComponent, ActivateInWorldEvent>(OnAfterActivate);
        SubscribeLocalEvent<SlimeProcessorComponent, ComponentInit>(OnComponentInit);
        SubscribeLocalEvent<SlimeProcessorComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<SlimeProcessorComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<SlimeProcessorComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerb);
        SubscribeLocalEvent<ActiveSlimeProcessorComponent, ComponentStartup>(OnProcessingStarted);
        SubscribeLocalEvent<ActiveSlimeProcessorComponent, ComponentShutdown>(OnProcessingStopped);
    }

    private void OnProcessingStarted(EntityUid uid, ActiveSlimeProcessorComponent component, ComponentStartup args)
    {
        if (TryComp(uid, out AppearanceComponent? appearance))
            _appearance.SetData(uid, SlimeProcessorVisuals.Processing, true, appearance);
    }

    private void OnProcessingStopped(EntityUid uid, ActiveSlimeProcessorComponent component, ComponentShutdown args)
    {
        if (TryComp(uid, out AppearanceComponent? appearance))
            _appearance.SetData(uid, SlimeProcessorVisuals.Processing, false, appearance);
    }

    private void OnComponentInit(Entity<SlimeProcessorComponent> ent, ref ComponentInit args)
    {
        ent.Comp.SlimeContainer = _container.EnsureContainer<ContainerSlot>(ent.Owner, SlimeProcessorComponent.SlimeContainerName);
    }

    private void OnInteractUsing(Entity<SlimeProcessorComponent> ent, ref InteractUsingEvent args)
    {
        if (_net.IsClient || args.Handled || !TryComp<SlimeComponent>(args.Used, out var slime))
            return;

        args.Handled = true;
        if (!TryComp<MobStateComponent>(args.Used, out var mobState) || !IsSlimeCorpse(slime, mobState))
        {
            _popup.PopupEntity(Loc.GetString("comp-slime-processor-corpse-required"), args.Used, args.User);
            return;
        }

        if (!_container.Insert(args.Used, ent.Comp.SlimeContainer))
        {
            _popup.PopupEntity(Loc.GetString("comp-slime-processor-container-full"), ent.Owner, args.User);
            return;
        }

        if (!TryEnableProcessing(ent))
            _popup.PopupEntity(Loc.GetString("comp-slime-processor-no-power"), ent.Owner, args.User);
    }

    private void OnAfterActivate(Entity<SlimeProcessorComponent> ent, ref ActivateInWorldEvent args)
    {
        TryEnableProcessing(ent);
    }

    private void OnGetVerb(Entity<SlimeProcessorComponent> ent, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;
        
        var itemVerb = new InteractionVerb();
        itemVerb.Text = Loc.GetString("comp-slime-processor-verb-activate");
        if (CanActivate(ent))
        {
            itemVerb.Message = Loc.GetString("comp-slime-processor-verb-activate-message-success");
        }
        else
        {
            itemVerb.Disabled = true;
            itemVerb.Message = Loc.GetString("comp-slime-processor-verb-activate-message-no-slimes");
        }
        itemVerb.Act = () => TryEnableProcessing(ent);
        args.Verbs.Add(itemVerb);
    }

    public bool TryEnableProcessing(Entity<SlimeProcessorComponent> ent)
    {
        if (_net.IsClient || HasComp<ActiveSlimeProcessorComponent>(ent) || !CanActivate(ent))
            return false;

        DoEnableProcessing(ent);
        return true;
    }

    public static bool IsSlimeCorpse(SlimeComponent? slime, MobStateComponent? mobState)
        => IsSlimeCorpse(slime, mobState?.CurrentState);

    public static bool IsSlimeCorpse(SlimeComponent? slime, MobState? mobState)
        => slime != null && mobState == MobState.Dead;

    private void DoEnableProcessing(Entity<SlimeProcessorComponent> ent)
    {
        EnableProcessing(ent, _entityManager, _gameTiming);
        _jitteringSystem.AddJitter(ent.Owner, 4, 8);
        _audioSystem.PlayPredicted(new SoundPathSpecifier("/Audio/Machines/blender.ogg"), ent.Owner, null);
    }

    private bool CanActivate(Entity<SlimeProcessorComponent> ent)
    {
        if (ent.Comp.SlimeContainer.ContainedEntities.Count == 0)
            return false;

        return _receiver.IsPowered(ent.Owner);
    }

    private void OnPowerChanged(Entity<SlimeProcessorComponent> ent, ref PowerChangedEvent args)
    {
        if (_net.IsClient)
            return;

        if (!args.Powered)
        {
            if (HasComp<ActiveSlimeProcessorComponent>(ent.Owner))
                RemCompDeferred<ActiveSlimeProcessorComponent>(ent.Owner);
            if (HasComp<CollectingSlimeProcessorComponent>(ent.Owner))
                RemCompDeferred<CollectingSlimeProcessorComponent>(ent.Owner);
            if (HasComp<JitteringComponent>(ent.Owner))
                RemCompDeferred<JitteringComponent>(ent.Owner);
        }
        else
        {
            if (!HasComp<ActiveSlimeProcessorComponent>(ent) && !TryEnableProcessing(ent))
                EnableCollecting(ent, _entityManager, _gameTiming);
        }
    }

    public static void EnableCollecting(Entity<SlimeProcessorComponent> ent, EntityManager entityManager, IGameTiming gameTiming)
    {
        if (!entityManager.HasComponent<CollectingSlimeProcessorComponent>(ent.Owner))
        {
            if (entityManager.HasComponent<ActiveSlimeProcessorComponent>(ent))
                entityManager.RemoveComponentDeferred<ActiveSlimeProcessorComponent>(ent);
            var collectingSlimeProcessorComponent = entityManager.AddComponent<CollectingSlimeProcessorComponent>(ent.Owner);
            collectingSlimeProcessorComponent.SlimeAcquireMoment = gameTiming.CurTime + ent.Comp.SlimeAcquireCooldown;
        }
    }
    
    public static void EnableProcessing(Entity<SlimeProcessorComponent> ent, EntityManager entityManager, IGameTiming gameTiming)
    {
        if (!entityManager.HasComponent<ActiveSlimeProcessorComponent>(ent.Owner))
        {
            if (entityManager.HasComponent<CollectingSlimeProcessorComponent>(ent))
                entityManager.RemoveComponentDeferred<CollectingSlimeProcessorComponent>(ent);
            var activeSlimeProcessorComponent = entityManager.AddComponent<ActiveSlimeProcessorComponent>(ent);
            activeSlimeProcessorComponent.ProcessingFinishedMoment = gameTiming.CurTime + ent.Comp.ProcessingTime;
        }
    }
}

public sealed partial class ActiveSlimeProcessorSystem : EntitySystem
{
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;
    [Dependency] private SharedPowerReceiverSystem _receiver = default!;
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IRobustRandom _robustRandom = default!;
    
    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<ActiveSlimeProcessorComponent>();
        while (query.MoveNext(out var uid, out var activeSlimeProcessorComponent))
        {
            if (!_receiver.IsPowered(uid))
            {
                RemCompDeferred<ActiveSlimeProcessorComponent>(uid);
                continue;
            }

            if (!_entityManager.TryGetComponent(uid, out SlimeProcessorComponent? slimeProcessorComponent)) continue;
            if (!activeSlimeProcessorComponent.ProcessingFinishedMoment.HasValue)
            {
                activeSlimeProcessorComponent.ProcessingFinishedMoment = _gameTiming.CurTime + slimeProcessorComponent.ProcessingTime;
                continue;
            }

            if (activeSlimeProcessorComponent.ProcessingFinishedMoment.Value > _gameTiming.CurTime) continue;
            var random = _robustRandom.GetRandom();
            if (slimeProcessorComponent.SlimeContainer.ContainedEntity is { } entity &&
                TryComp<SlimeComponent>(entity, out var slime) &&
                TryComp<MobStateComponent>(entity, out var state) && SlimeProcessorSystem.IsSlimeCorpse(slime, state))
            {
                var coords = Transform(uid).Coordinates;
                for (var i = 0; i < slimeProcessorComponent.YieldMultiplier + slime.SlimeSteroidAmount; i++)
                {
                    var offset = new Vector2(random.NextFloat(-0.2f, 0.2f), random.NextFloat(-0.2f, 0.2f));
                    Spawn(slime.Extract, coords.Offset(offset));
                }

                QueueDel(entity);
            }
            
            RemCompDeferred<JitteringComponent>(uid);
            RemCompDeferred<ActiveSlimeProcessorComponent>(uid);
            SlimeProcessorSystem.EnableCollecting((uid, slimeProcessorComponent), _entityManager, _gameTiming);
        }
    }
}

public sealed partial class CollectingSlimeProcessorSystem : EntitySystem
{
    [Dependency] private Robust.Shared.Network.INetManager _net = default!;
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SlimeProcessorSystem _processor = default!;
    [Dependency] private EntityLookupSystem _entityLookupSystem = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    
    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<CollectingSlimeProcessorComponent>();
        while (query.MoveNext(out var uid, out var collectingSlimeProcessorComponent))
        {
            if (!_entityManager.TryGetComponent(uid, out SlimeProcessorComponent? slimeProcessorComponent)) continue;
            if (!collectingSlimeProcessorComponent.SlimeAcquireMoment.HasValue)
            {
                collectingSlimeProcessorComponent.SlimeAcquireMoment = _gameTiming.CurTime + slimeProcessorComponent.SlimeAcquireCooldown;
                continue;
            }

            if (collectingSlimeProcessorComponent.SlimeAcquireMoment.Value > _gameTiming.CurTime) continue;
            collectingSlimeProcessorComponent.SlimeAcquireMoment = _gameTiming.CurTime + slimeProcessorComponent.SlimeAcquireCooldown;
            if (slimeProcessorComponent.SlimeContainer.ContainedEntity != null)
            {
                _processor.TryEnableProcessing((uid, slimeProcessorComponent));
                continue;
            }

            foreach (var entity in _entityLookupSystem.GetEntitiesInRange<SlimeComponent>(Transform(uid).Coordinates, 1F))
            {
                if (_container.IsEntityOrParentInContainer(entity.Owner)) continue;
                if (!_entityManager.TryGetComponent(entity, out MobStateComponent? mobState) ||
                    !SlimeProcessorSystem.IsSlimeCorpse(entity.Comp, mobState))
                {
                    continue;
                }

                if (!_container.Insert(entity.Owner, slimeProcessorComponent.SlimeContainer))
                    continue;

                _processor.TryEnableProcessing((uid, slimeProcessorComponent));
                break;
            }
        }
    }
}
