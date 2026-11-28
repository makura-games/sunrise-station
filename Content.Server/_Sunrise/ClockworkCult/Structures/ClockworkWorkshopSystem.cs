using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Structures.Components;
using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Server.Materials;
using Content.Server.Stack;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Lathe;
using Content.Shared.Destructible;
using Content.Shared.Interaction;
using Content.Shared.Lathe;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Content.Shared.Whitelist;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Server logic for <see cref="ClockworkWorkshopComponent"/> built on top of vanilla <see cref="LatheSystem"/>:
/// ClockworkPower currency integration, cultist/anchor/disguise gating, metal-to-brass conversion,
/// material drop on destruction, live UI power refresh, and visual state updates.
/// </summary>
public sealed partial class ClockworkWorkshopSystem : SharedClockworkWorkshopSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private LatheSystem _lathe = default!;
    [Dependency] private MaterialStorageSystem _materialStorage = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;

    [Dependency] private EntityQuery<MaterialStorageComponent> _storageQuery = default!;
    [Dependency] private EntityQuery<MaterialComponent> _materialQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _stackQuery = default!;
    [Dependency] private EntityQuery<PhysicalCompositionComponent> _compositionQuery = default!;
    [Dependency] private EntityQuery<LatheProducingComponent> _producingQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkWorkshopComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkWorkshopComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ClockworkWorkshopComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<ClockworkWorkshopComponent, DisguiseStateChangedEvent>(OnDisguiseChanged);
        SubscribeLocalEvent<ClockworkWorkshopComponent, ActivatableUIOpenAttemptEvent>(OnUiOpenAttempt);
        SubscribeLocalEvent<ClockworkWorkshopComponent, InteractUsingEvent>(
            OnInteractUsing,
            after: new[] { typeof(DisguiseSystem) },
            before: new[] { typeof(SharedMaterialStorageSystem) });

        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheCanStartProducingEvent>(OnCanStartProducing);
        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheConsumeCurrencyEvent>(OnConsumeCurrency);
        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheRefundCurrencyEvent>(OnRefundCurrency);
        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheGetAvailablePowerEvent>(OnGetAvailablePower);
        SubscribeLocalEvent<ClockworkWorkshopComponent, LatheProductionStateChangedEvent>(OnProductionStateChanged);
        SubscribeLocalEvent<ClockworkWorkshopComponent, MaterialEntityInsertedEvent>(OnMaterialInserted);

        SubscribeLocalEvent<ClockworkWorkshopComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<ClockworkPowerChangedEvent>(OnClockworkPowerChanged);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<ClockworkWorkshopInsertingComponent, ClockworkWorkshopComponent>();
        while (query.MoveNext(out var uid, out _, out var comp))
        {
            if (comp.InsertingUntil is { } until && curTime < until)
                continue;

            comp.InsertingUntil = null;
            RemCompDeferred<ClockworkWorkshopInsertingComponent>(uid);
            UpdateVisualState((uid, comp));
        }
    }

    private void OnClockworkPowerChanged(ref ClockworkPowerChangedEvent ev)
    {
        var query = EntityQueryEnumerator<ClockworkWorkshopComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            SyncCachedPower((uid, comp), ev.AvailablePower);

            if (_ui.IsUiOpen(uid, LatheUiKey.Key))
                _lathe.UpdateUserInterfaceState(uid);
        }
    }

    private void OnStartup(Entity<ClockworkWorkshopComponent> ent, ref ComponentStartup args)
    {
        SyncCachedPower(ent, GetAvailablePower());
        if (ent.Comp.InsertingUntil != null)
            EnsureComp<ClockworkWorkshopInsertingComponent>(ent);
        UpdateVisualState(ent);
    }

    private void OnAnchorChanged(Entity<ClockworkWorkshopComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored)
            StopWorkshop(ent.Owner);

        UpdateVisualState(ent);
    }

    private void OnShutdown(Entity<ClockworkWorkshopComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemCompDeferred<ClockworkWorkshopInsertingComponent>(ent);
    }

    private void OnDisguiseChanged(Entity<ClockworkWorkshopComponent> ent, ref DisguiseStateChangedEvent args)
    {
        if (args.Disguised)
            StopWorkshop(ent.Owner);

        UpdateVisualState(ent);
    }

    private void OnProductionStateChanged(Entity<ClockworkWorkshopComponent> ent, ref LatheProductionStateChangedEvent args)
    {
        if (!TerminatingOrDeleted(ent))
            UpdateVisualState(ent, producingOverride: args.Producing);
    }

    private void OnMaterialInserted(Entity<ClockworkWorkshopComponent> ent, ref MaterialEntityInsertedEvent args)
    {
        ent.Comp.InsertingUntil = _timing.CurTime + ent.Comp.InsertingVisualDuration;
        EnsureComp<ClockworkWorkshopInsertingComponent>(ent);
        UpdateVisualState(ent);
    }

    private void OnUiOpenAttempt(Entity<ClockworkWorkshopComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!CanOperate(ent, args.User, quiet: args.Silent))
            args.Cancel();
    }

    private void OnInteractUsing(Entity<ClockworkWorkshopComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var hasStack = _stackQuery.TryGetComponent(args.Used, out var stack);
        var isConvertible = hasStack && ent.Comp.ConversionRatios.ContainsKey(stack!.StackTypeId);
        var isInsertableMaterial = IsMaterialInsertable(ent.Owner, args.Used);

        if (!isConvertible && !isInsertableMaterial)
            return;

        // Запрещаем загрузку любых материалов и конверсию не-культистам, без якоря или в маскировке.
        if (!CanOperate(ent, args.User))
        {
            args.Handled = true;
            return;
        }

        if (!isConvertible)
            return;

        TryConvertStack(ent, (args.Used, stack!), args.User);
        args.Handled = true;
    }

    private bool IsMaterialInsertable(EntityUid workshopUid, EntityUid used)
    {
        if (!_storageQuery.TryGetComponent(workshopUid, out var storage) || !storage.InsertOnInteract)
            return false;

        if (!_materialQuery.HasComponent(used) || !_compositionQuery.TryGetComponent(used, out var composition))
            return false;

        foreach (var (matId, amount) in composition.MaterialComposition)
        {
            if (amount > 0 && _materialStorage.IsMaterialWhitelisted((workshopUid, storage), matId))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Checks whether a user can currently open or feed materials into the workshop.
    /// </summary>
    public bool CanOperate(Entity<ClockworkWorkshopComponent> ent, EntityUid user, bool quiet = false)
    {
        if (Disguise.IsDisguised(ent.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-disguised"), ent.Owner, user);
            return false;
        }

        if (!XformQuery.TryGetComponent(ent.Owner, out var xform) || !xform.Anchored)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-not-anchored"), ent.Owner, user);
            return false;
        }

        if (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-whitelist-fail"), ent.Owner, user);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Attempts to convert a compatible material stack into the workshop's stored brass.
    /// </summary>
    public bool TryConvertStack(Entity<ClockworkWorkshopComponent> ent, Entity<StackComponent> stack, EntityUid user)
    {
        if (!CanConvertStack(ent, stack, user, out var ratio, out var sheetsToConvert, out var storage))
            return false;

        DoConvertStack(ent, stack, ratio, sheetsToConvert, storage, user);
        return true;
    }

    /// <summary>
    /// Validates whether the provided stack can be converted into stored brass without mutating state.
    /// </summary>
    public bool CanConvertStack(
        Entity<ClockworkWorkshopComponent> ent,
        Entity<StackComponent> stack,
        EntityUid user,
        out int ratio,
        out int sheetsToConvert,
        out MaterialStorageComponent storage,
        bool quiet = false)
    {
        ratio = 0;
        sheetsToConvert = 0;
        storage = default!;

        if (!CanOperate(ent, user, quiet))
            return false;

        if (!ent.Comp.ConversionRatios.TryGetValue(stack.Comp.StackTypeId, out ratio) || ratio <= 0)
            return false;

        if (!_storageQuery.TryGetComponent(ent.Owner, out storage!))
            return false;

        if (!_materialStorage.IsMaterialWhitelisted((ent.Owner, storage), ent.Comp.ConversionTargetMaterial))
            return false;

        if (stack.Comp.Count < ratio)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-workshop-need-more-metal", ("required", ratio)), ent.Owner, user);
            return false;
        }

        sheetsToConvert = stack.Comp.Count / ratio;
        var materialToAdd = sheetsToConvert * ent.Comp.UnitsPerSheet;

        if (!_materialStorage.CanChangeMaterialAmount(ent.Owner, ent.Comp.ConversionTargetMaterial, materialToAdd, storage))
            return false;

        return true;
    }

    private void DoConvertStack(
        Entity<ClockworkWorkshopComponent> ent,
        Entity<StackComponent> stack,
        int ratio,
        int sheetsToConvert,
        MaterialStorageComponent storage,
        EntityUid user)
    {
        var consumed = sheetsToConvert * ratio;
        var materialToAdd = sheetsToConvert * ent.Comp.UnitsPerSheet;

        if (!_stack.TryUse(stack.AsNullable(), consumed))
            return;

        _materialStorage.TryChangeMaterialAmount(ent.Owner, ent.Comp.ConversionTargetMaterial, materialToAdd, storage);

        if (ent.Comp.ConvertSound != null)
            _audio.PlayPvs(ent.Comp.ConvertSound, ent.Owner);

        ent.Comp.InsertingUntil = _timing.CurTime + ent.Comp.InsertingVisualDuration;
        EnsureComp<ClockworkWorkshopInsertingComponent>(ent);
        UpdateVisualState(ent);

        _popup.PopupEntity(Loc.GetString("clockwork-workshop-reconstructed-metal", ("sheets", sheetsToConvert)), ent.Owner, user);
    }

    protected override int GetAvailablePower(Entity<ClockworkWorkshopComponent> ent)
    {
        return GetAvailablePower();
    }

    private void OnCanStartProducing(Entity<ClockworkWorkshopComponent> ent, ref LatheCanStartProducingEvent args)
    {
        if (args.Cancelled)
            return;

        if (!IsWorkshopOperational(ent.Owner))
            args.Cancelled = true;
    }

    private void OnConsumeCurrency(Entity<ClockworkWorkshopComponent> ent, ref LatheConsumeCurrencyEvent args)
    {
        if (args.Cancelled || args.Recipe.PowerCost <= 0)
            return;

        var totalCost = args.Recipe.PowerCost * args.Quantity;
        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.ClockworkPower < totalCost)
        {
            args.Cancelled = true;
            return;
        }

        _ruleSystem.AdjustClockworkPower(-totalCost, rule);
    }

    private void OnRefundCurrency(Entity<ClockworkWorkshopComponent> ent, ref LatheRefundCurrencyEvent args)
    {
        if (args.Recipe.PowerCost <= 0 || args.Quantity <= 0)
            return;

        var rule = _ruleSystem.GetRule();
        if (rule == null)
            return;

        var refund = args.Recipe.PowerCost * args.Quantity;
        _ruleSystem.AdjustClockworkPower(refund, rule);
    }

    private void OnGetAvailablePower(Entity<ClockworkWorkshopComponent> ent, ref LatheGetAvailablePowerEvent args)
    {
        var power = GetAvailablePower();
        args.AvailablePower = power;
        SyncCachedPower(ent, power);
    }

    private void OnDestruction(Entity<ClockworkWorkshopComponent> ent, ref DestructionEventArgs args)
    {
        if (!_storageQuery.TryGetComponent(ent.Owner, out var storage))
            return;

        var coords = XformQuery.GetComponent(ent.Owner).Coordinates;
        var snapshot = new List<(ProtoId<MaterialPrototype> Material, int Amount)>(storage.Storage.Count);
        foreach (var (material, amount) in storage.Storage)
        {
            if (amount > 0)
                snapshot.Add((material, amount));
        }

        foreach (var (material, amount) in snapshot)
        {
            _materialStorage.TryChangeMaterialAmount(ent.Owner, material, -amount, storage);
            _materialStorage.SpawnMultipleFromMaterial(amount, material, coords);
        }
    }

    private void StopWorkshop(EntityUid uid)
    {
        _ui.CloseUi(uid, LatheUiKey.Key);
        _lathe.AbortProduction(uid);
    }

    private int GetAvailablePower()
    {
        return _ruleSystem.GetRule()?.ClockworkPower ?? 0;
    }

    private void SyncCachedPower(Entity<ClockworkWorkshopComponent> ent, int power)
    {
        if (ent.Comp.CachedAvailablePower == power)
            return;

        ent.Comp.CachedAvailablePower = power;
        Dirty(ent);
    }

    private void UpdateVisualState(Entity<ClockworkWorkshopComponent> ent, bool? producingOverride = null)
    {
        var isAnchored = XformQuery.TryGetComponent(ent.Owner, out var xform) && xform.Anchored;
        ClockworkWorkshopVisualState state;

        if (!isAnchored)
        {
            state = ClockworkWorkshopVisualState.Off;
        }
        else if (ent.Comp.InsertingUntil != null && _timing.CurTime < ent.Comp.InsertingUntil.Value)
        {
            state = ClockworkWorkshopVisualState.Inserting;
        }
        else if (producingOverride ?? (_producingQuery.TryGetComponent(ent.Owner, out var producing) &&
                                      producing.LifeStage < ComponentLifeStage.Stopping))
        {
            state = ClockworkWorkshopVisualState.Working;
        }
        else
        {
            state = ClockworkWorkshopVisualState.Idle;
        }

        _appearance.SetData(ent.Owner, ClockworkWorkshopVisuals.State, state);
    }
}
