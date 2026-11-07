using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Actions;
using Content.Shared.Armor;
using Content.Shared.Body.Systems;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Jittering;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffect;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

/// <summary>
/// OnEvent -> TryDo -> CanDo -> Do.
/// </summary>
public sealed partial class ClockworkArsenalSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StutteringSystem _stutter = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private ItemEnchantSystem _enchant = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedFlashSystem _flash = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<MeleeWeaponComponent> _meleeQuery = default!;
    [Dependency] private EntityQuery<WieldableComponent> _wieldableQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownItemQuery = default!;
    [Dependency] private EntityQuery<StealthComponent> _stealthQuery = default!;
    [Dependency] private EntityQuery<ArmorComponent> _armorQuery = default!;
    [Dependency] private EntityQuery<FlashImmunityComponent> _flashImmunityQuery = default!;

    private static readonly SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");
    private static readonly SoundSpecifier FlashSound = new SoundPathSpecifier("/Audio/Weapons/flash.ogg");
    private static readonly SoundSpecifier SmokeSound = new SoundPathSpecifier("/Audio/Magic/smoke.ogg");
    private static readonly SoundSpecifier EGlovesSound = new SoundPathSpecifier("/Audio/Weapons/egloves.ogg");
    private static readonly SoundSpecifier VisorOnSound = new SoundPathSpecifier("/Audio/_Sunrise/Items/Goggles/activate.ogg");
    private static readonly SoundSpecifier VisorOffSound = new SoundPathSpecifier("/Audio/_Sunrise/Items/Goggles/deactivate.ogg");

    public override void Initialize()
    {
        base.Initialize();

        InitializeSpear();
        InitializeWeapons();
        InitializeArmor();
        InitializeVisor();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateBuffs();
    }

    private void UpdateBuffs()
    {
        var curTime = _timing.CurTime;

        var swordsmanQuery = EntityQueryEnumerator<ClockworkSwordsmanBuffComponent, MeleeWeaponComponent>();
        while (swordsmanQuery.MoveNext(out var uid, out var buff, out var melee))
        {
            if (curTime < buff.EndTime)
                continue;

            RemComp<UnremoveableComponent>(uid);
            melee.AttackRate = buff.OriginalAttackRate;
            Dirty(uid, melee);
            RemComp<ClockworkSwordsmanBuffComponent>(uid);

            if (_activeEnchantQuery.TryGetComponent(uid, out var active))
                _enchant.DeductCharge((uid, active));

            _popup.PopupEntity(Loc.GetString("clockwork-sword-swordsman-ended"), uid);
        }

        var invisQuery = EntityQueryEnumerator<ClockworkRobeInvisBuffComponent>();
        while (invisQuery.MoveNext(out var uid, out var buff))
        {
            if (curTime < buff.EndTime)
                continue;

            EndRobeInvis((uid, buff));
        }

        var speedQuery = EntityQueryEnumerator<ClockworkRobeSpeedBuffComponent>();
        while (speedQuery.MoveNext(out var uid, out var buff))
        {
            if (curTime < buff.EndTime)
                continue;

            var wearer = buff.Wearer;
            RemComp<ClockworkRobeSpeedBuffComponent>(uid);

            if (Exists(wearer))
                _movementSpeed.RefreshMovementSpeedModifiers(wearer);

            if (_activeEnchantQuery.TryGetComponent(uid, out var active))
                _enchant.DeductCharge((uid, active));

            _popup.PopupEntity(Loc.GetString("clockwork-robe-speed-ended"), uid);
        }

        var hardenQuery = EntityQueryEnumerator<ClockworkCuirassHardenBuffComponent>();
        while (hardenQuery.MoveNext(out var uid, out var buff))
        {
            if (curTime < buff.EndTime)
                continue;

            RemComp<UnremoveableComponent>(uid);
            _pointLight.SetEnabled(uid, false);
            RemComp<ClockworkCuirassHardenBuffComponent>(uid);

            if (_activeEnchantQuery.TryGetComponent(uid, out var active))
                _enchant.DeductCharge((uid, active));

            _popup.PopupEntity(Loc.GetString("clockwork-cuirass-harden-ended"), uid);
        }

        var fastpunchQuery = EntityQueryEnumerator<ClockworkGlovesFastpunchBuffComponent>();
        while (fastpunchQuery.MoveNext(out var uid, out var buff))
        {
            if (curTime < buff.EndTime)
                continue;

            if (_meleeQuery.TryGetComponent(uid, out var melee))
            {
                melee.AttackRate = buff.OriginalAttackRate;
                Dirty(uid, melee);
            }

            RemComp<ClockworkGlovesFastpunchBuffComponent>(uid);

            if (_activeEnchantQuery.TryGetComponent(uid, out var active))
                _enchant.DeductCharge((uid, active));

            _popup.PopupEntity(Loc.GetString("clockwork-gloves-fastpunch-ended"), uid);
        }

        var fireQuery = EntityQueryEnumerator<ClockworkGlovesFireBuffComponent>();
        while (fireQuery.MoveNext(out var uid, out var buff))
        {
            if (curTime < buff.EndTime)
                continue;

            RemComp<ClockworkGlovesFireBuffComponent>(uid);

            if (_activeEnchantQuery.TryGetComponent(uid, out var active))
                _enchant.DeductCharge((uid, active));

            _popup.PopupEntity(Loc.GetString("clockwork-gloves-fire-ended"), uid);
        }
    }

    public void EndRobeInvis(Entity<ClockworkRobeInvisBuffComponent> ent)
    {
        var wearer = ent.Comp.Wearer;
        RemComp<ClockworkRobeInvisBuffComponent>(ent.Owner);

        if (Exists(wearer))
        {
            RemComp<StealthComponent>(wearer);
            RemComp<StealthOnMoveComponent>(wearer);
            _stealth.SetVisibility(wearer, 1f);
            _popup.PopupEntity(Loc.GetString("clockwork-robe-invis-ended"), wearer, wearer);
        }

        if (_activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active));
    }
}
