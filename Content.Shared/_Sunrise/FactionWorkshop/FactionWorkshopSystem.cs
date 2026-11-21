using Content.Shared._Sunrise.BloodCult;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Destructible;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.FactionWorkshop;

public sealed partial class FactionWorkshopSystem : EntitySystem
{
    [Dependency] private SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FactionWorkshopComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FactionWorkshopComponent, InteractHandEvent>(OnInteract);
        SubscribeLocalEvent<FactionWorkshopComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<FactionWorkshopComponent, FactionWorkshopCraftMessage>(OnCraftMessage);
        SubscribeLocalEvent<FactionWorkshopComponent, FactionWorkshopDispenseMessage>(OnDispenseMessage);
        SubscribeLocalEvent<FactionWorkshopComponent, DestructionEventArgs>(OnDestruction);
        SubscribeLocalEvent<FactionWorkshopComponent, EntityTerminatingEvent>(OnTerminating);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<FactionWorkshopComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.BusyUntil != null && _timing.CurTime >= comp.BusyUntil.Value)
            {
                comp.BusyUntil = null;
                Dirty(uid, comp);
                UpdateAppearance((uid, comp));
                UpdateUiState((uid, comp));
            }
        }
    }

    private void OnStartup(Entity<FactionWorkshopComponent> ent, ref ComponentStartup args)
    {
        UpdateAppearance(ent);
    }

    private void OnInteract(Entity<FactionWorkshopComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (!CanOpenWorkshop(ent, args.User))
            return;

        if (!TryComp<ActorComponent>(args.User, out var actor))
            return;

        UpdateUiState(ent);
        _ui.TryToggleUi(ent.Owner, FactionWorkshopUiKey.Key, actor.PlayerSession);
        args.Handled = true;
    }

    private void OnInteractUsing(Entity<FactionWorkshopComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (ent.Comp.ConversionTargetMaterial is not { } targetMaterial || ent.Comp.ConversionRatios.Count == 0)
            return;

        if (!TryComp<StackComponent>(args.Used, out var stack))
            return;

        if (!ent.Comp.ConversionRatios.TryGetValue(stack.StackTypeId, out var ratio) || ratio <= 0)
            return;

        if (!CanOpenWorkshop(ent, args.User))
            return;

        if (!TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
            return;

        if (!_materialStorage.IsMaterialWhitelisted((ent.Owner, storage), targetMaterial))
            return;

        var candidateCount = stack.Count;
        if (candidateCount < ratio)
        {
            _popup.PopupEntity(Loc.GetString("faction-workshop-need-more-metal", ("required", ratio)), ent.Owner, args.User);
            args.Handled = true;
            return;
        }

        var sheetsToConvert = candidateCount / ratio;
        var consumed = sheetsToConvert * ratio;
        var materialToAdd = sheetsToConvert * ent.Comp.UnitsPerSheet;

        if (!_materialStorage.CanChangeMaterialAmount(ent.Owner, targetMaterial, materialToAdd, storage))
            return;

        if (!_stack.TryUse((args.Used, stack), consumed))
            return;

        _materialStorage.TryChangeMaterialAmount(ent.Owner, targetMaterial, materialToAdd, storage);

        _popup.PopupEntity(Loc.GetString("faction-workshop-reconstructed-metal", ("sheets", sheetsToConvert)), ent.Owner, args.User);
        UpdateUiState(ent);
        args.Handled = true;
    }

    private void OnCraftMessage(Entity<FactionWorkshopComponent> ent, ref FactionWorkshopCraftMessage args)
    {
        TryCraft(ent, args.RecipeId, args.Actor);
    }

    private void OnDispenseMessage(Entity<FactionWorkshopComponent> ent, ref FactionWorkshopDispenseMessage args)
    {
        if (!CanOpenWorkshop(ent, args.Actor))
            return;

        TryDispense(ent, args.Actor);
    }

    private void OnDestruction(Entity<FactionWorkshopComponent> ent, ref DestructionEventArgs args)
    {
        DropStoredSheets(ent);
    }

    private void OnTerminating(Entity<FactionWorkshopComponent> ent, ref EntityTerminatingEvent args)
    {
        DropStoredSheets(ent);
    }

    public void UpdateUiState(Entity<FactionWorkshopComponent> ent)
    {
        if (!_net.IsServer)
            return;

        var (usesPower, availablePower) = GetPower(ent);
        ent.Comp.CachedAvailablePower = availablePower;
        Dirty(ent);
        _ui.SetUiState(ent.Owner, FactionWorkshopUiKey.Key, new FactionWorkshopBoundUserInterfaceState(availablePower, usesPower));
    }

    public (bool usesPower, int availablePower) GetPower(Entity<FactionWorkshopComponent> ent)
    {
        if (ent.Comp.Faction == null)
            return (false, 0);

        var ev = new GetFactionWorkshopPowerEvent(ent.Comp.Faction);
        RaiseLocalEvent(ref ev);
        return (ev.UsesPower, ev.AvailablePower);
    }

    public void UpdateAppearance(Entity<FactionWorkshopComponent> ent)
    {
        if (!TryComp<AppearanceComponent>(ent.Owner, out var appearance))
            return;

        var isReady = ent.Comp.BusyUntil == null || _timing.CurTime >= ent.Comp.BusyUntil.Value;
        _appearance.SetData(ent.Owner, CultCraftStructureVisuals.Activated, isReady, appearance);
    }

    public bool CanOpenWorkshop(Entity<FactionWorkshopComponent> ent, EntityUid user, bool quiet = false)
    {
        if (_disguise.IsDisguised(ent.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("faction-workshop-disguised"), ent.Owner, user);
            return false;
        }

        var xform = Transform(ent.Owner);
        if (!xform.Anchored)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("faction-workshop-not-anchored"), ent.Owner, user);
            return false;
        }

        if (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("faction-workshop-whitelist-fail"), ent.Owner, user);
            return false;
        }

        return true;
    }

    public bool CanCraft(Entity<FactionWorkshopComponent> ent, ProtoId<WorkshopRecipePrototype> recipeId, EntityUid user, bool quiet = false)
    {
        if (!CanOpenWorkshop(ent, user, quiet))
            return false;

        if (!_proto.TryIndex(recipeId, out var recipe))
            return false;

        if (recipe.Category != ent.Comp.Category)
            return false;

        if (ent.Comp.BusyUntil != null && _timing.CurTime < ent.Comp.BusyUntil.Value)
        {
            if (!quiet)
            {
                var remaining = (int) Math.Max(0, (ent.Comp.BusyUntil.Value - _timing.CurTime).TotalSeconds);
                _popup.PopupEntity(Loc.GetString("faction-workshop-busy", ("seconds", remaining)), ent.Owner, user);
            }
            return false;
        }

        if (recipe.PowerCost > 0)
        {
            var (usesPower, availablePower) = GetPower(ent);
            if (usesPower && availablePower < recipe.PowerCost)
            {
                if (!quiet)
                {
                    _popup.PopupEntity(Loc.GetString("faction-workshop-insufficient-power", ("cost", recipe.PowerCost)), ent.Owner, user);
                }
                return false;
            }
        }

        if (recipe.MaterialCosts.Count > 0)
        {
            if (!TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
            {
                if (!quiet)
                    _popup.PopupEntity(Loc.GetString("faction-workshop-missing-materials"), ent.Owner, user);
                return false;
            }

            foreach (var (mat, cost) in recipe.MaterialCosts)
            {
                if (_materialStorage.GetMaterialAmount(ent.Owner, mat, storage) < cost)
                {
                    if (!quiet)
                    {
                        var matName = _proto.TryIndex(mat, out var matProto) ? Loc.GetString(matProto.Name) : mat.ToString();
                        _popup.PopupEntity(Loc.GetString("faction-workshop-insufficient-material", ("material", matName), ("cost", cost)), ent.Owner, user);
                    }
                    return false;
                }
            }
        }

        return true;
    }

    public bool TryCraft(Entity<FactionWorkshopComponent> ent, ProtoId<WorkshopRecipePrototype> recipeId, EntityUid user)
    {
        if (!CanCraft(ent, recipeId, user))
            return false;

        if (!_proto.TryIndex(recipeId, out var recipe))
            return false;

        if (!_net.IsServer)
            return true;

        if (recipe.PowerCost > 0)
        {
            var consumeEv = new TryConsumeFactionWorkshopPowerEvent(ent.Comp.Faction, recipe.PowerCost);
            RaiseLocalEvent(ref consumeEv);
            if (!consumeEv.Success)
            {
                _popup.PopupEntity(Loc.GetString("faction-workshop-insufficient-power", ("cost", recipe.PowerCost)), ent.Owner, user);
                return false;
            }
        }

        if (recipe.MaterialCosts.Count > 0)
        {
            foreach (var (mat, cost) in recipe.MaterialCosts)
            {
                _materialStorage.TryChangeMaterialAmount(ent.Owner, mat, -cost);
            }
        }

        var delay = ent.Comp.CooldownDuration ?? recipe.CraftTime;
        if (delay > TimeSpan.Zero)
        {
            ent.Comp.BusyUntil = _timing.CurTime + delay;
            Dirty(ent);
            UpdateAppearance(ent);
        }

        var spawnCoords = Transform(ent.Owner).Coordinates;
        foreach (var productProto in recipe.Products)
        {
            var product = Spawn(productProto, spawnCoords);
            _hands.TryPickupAnyHand(user, product);
        }

        if (ent.Comp.CraftSound != null)
            _audio.PlayPvs(ent.Comp.CraftSound, ent.Owner);

        _popup.PopupEntity(Loc.GetString("faction-workshop-crafted-success", ("item", Loc.GetString(recipe.Name))), ent.Owner, user);
        UpdateUiState(ent);
        return true;
    }

    public bool TryDispense(Entity<FactionWorkshopComponent> ent, EntityUid user)
    {
        if (!_net.IsServer)
            return true;

        if (ent.Comp.DispenseSheetPrototype == null || ent.Comp.DispenseMaterial == null)
            return false;

        if (!TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
            return false;

        var available = _materialStorage.GetMaterialAmount(ent.Owner, ent.Comp.DispenseMaterial.Value, storage);
        var totalSheets = available / ent.Comp.UnitsPerSheet;
        if (totalSheets <= 0)
        {
            _popup.PopupEntity(Loc.GetString("faction-workshop-insufficient-brass-dispense"), ent.Owner, user);
            return false;
        }

        var sheetsToDispense = Math.Min(totalSheets, 30);
        var unitsToDeduct = sheetsToDispense * ent.Comp.UnitsPerSheet;

        if (!_materialStorage.TryChangeMaterialAmount(ent.Owner, ent.Comp.DispenseMaterial.Value, -unitsToDeduct, storage))
            return false;

        var coords = Transform(ent.Owner).Coordinates;
        var spawned = Spawn(ent.Comp.DispenseSheetPrototype, coords);
        if (TryComp<StackComponent>(spawned, out var stack))
        {
            _stack.SetCount((spawned, stack), sheetsToDispense);
        }

        _hands.TryPickupAnyHand(user, spawned);
        UpdateUiState(ent);
        return true;
    }

    private void DropStoredSheets(Entity<FactionWorkshopComponent> ent)
    {
        if (!_net.IsServer)
            return;

        if (ent.Comp.DispenseSheetPrototype == null || ent.Comp.DispenseMaterial == null)
            return;

        if (!TryComp<MaterialStorageComponent>(ent.Owner, out var storage))
            return;

        var amount = _materialStorage.GetMaterialAmount(ent.Owner, ent.Comp.DispenseMaterial.Value, storage);
        var sheets = amount / ent.Comp.UnitsPerSheet;
        if (sheets <= 0)
            return;

        _materialStorage.TryChangeMaterialAmount(ent.Owner, ent.Comp.DispenseMaterial.Value, -sheets * ent.Comp.UnitsPerSheet, storage);

        var coords = Transform(ent.Owner).Coordinates;
        while (sheets > 0)
        {
            var spawned = Spawn(ent.Comp.DispenseSheetPrototype, coords);
            var count = sheets;
            if (TryComp<StackComponent>(spawned, out var stack))
            {
                count = Math.Min(sheets, _stack.GetMaxCount(stack));
                _stack.SetCount((spawned, stack), count);
            }
            sheets -= count;
        }
    }
}
