using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Actions;
using Content.Shared.Armor;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NightVision;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

/// <summary>
/// Управляет оружием, зачарованной бронёй, перчатками, циклами усилений и Судейскими визорами Арсенала Ратвара.
/// </summary>
public sealed partial class ClockworkArsenalSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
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
    [Dependency] private Content.Shared._Sunrise.ClockworkCult.ItemEnchant.ClockworkItemEnchantSystem _enchant = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private SharedArmorSystem _armor = default!;
    [Dependency] private SharedNightVisionSystem _nightVision = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<MeleeWeaponComponent> _meleeQuery = default!;
    [Dependency] private EntityQuery<WieldableComponent> _wieldableQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownItemQuery = default!;
    [Dependency] private EntityQuery<EmbeddableProjectileComponent> _embedQuery = default!;
    [Dependency] private EntityQuery<StealthComponent> _stealthQuery = default!;
    [Dependency] private EntityQuery<ArmorComponent> _armorQuery = default!;
    [Dependency] private EntityQuery<ReflectComponent> _reflectQuery = default!;
    [Dependency] private EntityQuery<FlashImmunityComponent> _flashImmunityQuery = default!;
    [Dependency] private EntityQuery<ClockworkKnockbackImpactComponent> _knockbackQuery = default!;
    [Dependency] private EntityQuery<ClockworkSwordsmanBuffComponent> _swordsmanBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkRobeInvisBuffComponent> _robeInvisBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkRobeSpeedBuffComponent> _robeSpeedBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkCuirassHardenBuffComponent> _hardenBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkGlovesFastpunchBuffComponent> _fastpunchBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkGlovesFireBuffComponent> _fireBuffQuery = default!;

    private static readonly SoundSpecifier SparksSound = new SoundCollectionSpecifier("sparks");
    private static readonly SoundSpecifier FlashSound = new SoundPathSpecifier("/Audio/Weapons/flash.ogg");
    private static readonly SoundSpecifier SmokeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/smoke.ogg");
    private static readonly SoundSpecifier EGlovesSound = new SoundPathSpecifier("/Audio/Weapons/egloves.ogg");
    private static readonly SoundSpecifier PierceSound = new SoundPathSpecifier("/Audio/Weapons/pierce.ogg");
    private static readonly SoundSpecifier CatchSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/throwtap.ogg");
    private static readonly SoundSpecifier ClashSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clash.ogg");
    private static readonly SoundSpecifier SmashSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/smash.ogg");
    private static readonly SoundSpecifier SwooshSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/thudswoosh.ogg");
    private static readonly SoundSpecifier SearSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/searwall.ogg");
    private static readonly SoundSpecifier VisorOnSound = new SoundPathSpecifier("/Audio/_Sunrise/Items/Goggles/activate.ogg");
    private static readonly SoundSpecifier VisorOffSound = new SoundPathSpecifier("/Audio/_Sunrise/Items/Goggles/deactivate.ogg");

    // Кратковременная защита культиста от урона DamageOtherOnHit на тике перехвата оружия Ратвара.
    private readonly Dictionary<EntityUid, (EntityUid? Thrower, uint Tick)> _suppressedThrowDamage = new();

    // Кэш состояния Reflected до срабатывания ReflectSystem на кирасе, чтобы не списывать заряд за чужое отражение.
    private readonly Dictionary<EntityUid, bool> _hitscanReflectedBefore = new();

    public override void Initialize()
    {
        base.Initialize();

        InitializeSpear();
        InitializeWeapons();
        InitializeArmor();
        InitializeVisor();
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _suppressedThrowDamage.Clear();
        _hitscanReflectedBefore.Clear();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        RestoreThrownWeapons();
        UpdateBuffs();
    }

    private void RestoreThrownWeapons()
    {
        // Возвращаем флаг втыкания и очищаем тиковые записи отмены броскового урона после тика столкновения.
        var curTick = _timing.CurTick.Value;
        var thrownQuery = EntityQueryEnumerator<ClockworkThrownWeaponComponent>();
        while (thrownQuery.MoveNext(out var uid, out var weapon))
        {
            if (!weapon.RestorePending || curTick <= weapon.RestoreAfterTick)
                continue;

            RestoreThrownWeaponState((uid, weapon));
        }

        if (_suppressedThrowDamage.Count > 0)
        {
            List<EntityUid>? expired = null;
            foreach (var (victim, entry) in _suppressedThrowDamage)
            {
                if (curTick <= entry.Tick)
                    continue;

                expired ??= new List<EntityUid>();
                expired.Add(victim);
            }

            if (expired != null)
            {
                foreach (var victim in expired)
                {
                    _suppressedThrowDamage.Remove(victim);
                }
            }
        }
    }

    private void RestoreThrownWeaponState(Entity<ClockworkThrownWeaponComponent> weapon)
    {
        if (weapon.Comp.RestoreEmbedOnThrow && _embedQuery.TryGetComponent(weapon.Owner, out var embed))
        {
            embed.EmbedOnThrow = true;
            if (_net.IsServer)
                Dirty(weapon.Owner, embed);

            weapon.Comp.RestoreEmbedOnThrow = false;
        }

        weapon.Comp.RestorePending = false;
    }

    private void UpdateBuffs()
    {
        // Истечение таймеров и списание зарядов выполняются только на сервере,
        // а удаление бафф-компонента реплицируется клиенту через ComponentShutdown.
        if (!_net.IsServer)
            return;

        var curTime = _timing.CurTime;

        var bucklerQuery = EntityQueryEnumerator<ClockworkBucklerComponent>();
        while (bucklerQuery.MoveNext(out var uid, out var buckler))
        {
            if (!buckler.LightFlashActive || Paused(uid) || curTime < buckler.LightOffTime)
                continue;

            _pointLight.SetEnabled(uid, false);
            buckler.LightFlashActive = false;
            Dirty(uid, buckler);
        }

        var knockbackQuery = EntityQueryEnumerator<ClockworkKnockbackImpactComponent>();
        while (knockbackQuery.MoveNext(out var uid, out var knockback))
        {
            if (Paused(uid) || curTime < knockback.ExpireTime)
                continue;

            RemComp<ClockworkKnockbackImpactComponent>(uid);
        }

        var swordsmanQuery = EntityQueryEnumerator<ClockworkSwordsmanBuffComponent>();
        while (swordsmanQuery.MoveNext(out var uid, out var buff))
        {
            if (!Paused(uid) && curTime >= buff.EndTime)
                EndSwordsmanBuff((uid, buff), deductCharge: true, notify: true);
        }

        var invisQuery = EntityQueryEnumerator<ClockworkRobeInvisBuffComponent>();
        while (invisQuery.MoveNext(out var uid, out var buff))
        {
            if (!Paused(uid) && curTime >= buff.EndTime)
                EndRobeInvisBuff((uid, buff), deductCharge: true, notify: true);
        }

        var speedQuery = EntityQueryEnumerator<ClockworkRobeSpeedBuffComponent>();
        while (speedQuery.MoveNext(out var uid, out var buff))
        {
            if (!Paused(uid) && curTime >= buff.EndTime)
                EndRobeSpeedBuff((uid, buff), deductCharge: true, notify: true);
        }

        var hardenQuery = EntityQueryEnumerator<ClockworkCuirassHardenBuffComponent>();
        while (hardenQuery.MoveNext(out var uid, out var buff))
        {
            if (!Paused(uid) && curTime >= buff.EndTime)
                EndCuirassHardenBuff((uid, buff), deductCharge: true, notify: true);
        }

        var fastpunchQuery = EntityQueryEnumerator<ClockworkGlovesFastpunchBuffComponent>();
        while (fastpunchQuery.MoveNext(out var uid, out var buff))
        {
            if (!Paused(uid) && curTime >= buff.EndTime)
                EndGlovesFastpunchBuff((uid, buff), deductCharge: true, notify: true);
        }

        var fireQuery = EntityQueryEnumerator<ClockworkGlovesFireBuffComponent>();
        while (fireQuery.MoveNext(out var uid, out var buff))
        {
            if (!Paused(uid) && curTime >= buff.EndTime)
                EndGlovesFireBuff((uid, buff), deductCharge: true, notify: true);
        }
    }

    /// <summary>
    /// Завершает активное усиление мечника на мече и очищает связанные эффекты.
    /// </summary>
    public void EndSwordsmanBuff(Entity<ClockworkSwordsmanBuffComponent> ent, bool deductCharge = true, bool notify = true)
    {
        var holder = ent.Comp.Holder;
        if (!RemComp<ClockworkSwordsmanBuffComponent>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: holder);

        if (notify && _net.IsServer)
        {
            var popupTarget = holder is { } h && Exists(h) ? h : ent.Owner;
            _popup.PopupEntity(Loc.GetString("clockwork-sword-swordsman-ended"), popupTarget, popupTarget);
        }
    }

    /// <summary>
    /// Завершает активное усиление маскировки мантии и раскрывает владельца.
    /// </summary>
    public void EndRobeInvisBuff(Entity<ClockworkRobeInvisBuffComponent> ent, bool deductCharge = true, bool notify = true)
    {
        var wearer = ent.Comp.Wearer;
        if (!RemComp<ClockworkRobeInvisBuffComponent>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: wearer);

        if (notify && _net.IsServer)
        {
            var popupTarget = wearer is { } w && Exists(w) ? w : ent.Owner;
            _popup.PopupEntity(Loc.GetString("clockwork-robe-invis-ended"), popupTarget, popupTarget);
        }
    }

    /// <summary>
    /// Завершает активное усиление ускорения мантии и обновляет скорость передвижения владельца.
    /// </summary>
    public void EndRobeSpeedBuff(Entity<ClockworkRobeSpeedBuffComponent> ent, bool deductCharge = true, bool notify = true)
    {
        var wearer = ent.Comp.Wearer;
        if (!RemComp<ClockworkRobeSpeedBuffComponent>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: wearer);

        if (notify && _net.IsServer)
        {
            var popupTarget = wearer is { } w && Exists(w) ? w : ent.Owner;
            _popup.PopupEntity(Loc.GetString("clockwork-robe-speed-ended"), popupTarget, popupTarget);
        }
    }

    /// <summary>
    /// Завершает активное усиление закалки кирасы и восстанавливает модификаторы брони.
    /// </summary>
    public void EndCuirassHardenBuff(Entity<ClockworkCuirassHardenBuffComponent> ent, bool deductCharge = true, bool notify = true)
    {
        var wearer = ent.Comp.Wearer;
        if (!RemComp<ClockworkCuirassHardenBuffComponent>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: wearer);

        if (notify && _net.IsServer)
        {
            var popupTarget = wearer is { } w && Exists(w) ? w : ent.Owner;
            _popup.PopupEntity(Loc.GetString("clockwork-cuirass-harden-ended"), popupTarget, popupTarget);
        }
    }

    /// <summary>
    /// Завершает активное усиление быстрых ударов на перчатках.
    /// </summary>
    public void EndGlovesFastpunchBuff(Entity<ClockworkGlovesFastpunchBuffComponent> ent, bool deductCharge = true, bool notify = true)
    {
        var wearer = ent.Comp.Wearer;
        if (!RemComp<ClockworkGlovesFastpunchBuffComponent>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: wearer);

        if (notify && _net.IsServer)
        {
            var popupTarget = wearer is { } w && Exists(w) ? w : ent.Owner;
            _popup.PopupEntity(Loc.GetString("clockwork-gloves-fastpunch-ended"), popupTarget, popupTarget);
        }
    }

    /// <summary>
    /// Завершает активное огненное усиление на перчатках.
    /// </summary>
    public void EndGlovesFireBuff(Entity<ClockworkGlovesFireBuffComponent> ent, bool deductCharge = true, bool notify = true)
    {
        var wearer = ent.Comp.Wearer;
        if (!RemComp<ClockworkGlovesFireBuffComponent>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: wearer);

        if (notify && _net.IsServer)
        {
            var popupTarget = wearer is { } w && Exists(w) ? w : ent.Owner;
            _popup.PopupEntity(Loc.GetString("clockwork-gloves-fire-ended"), popupTarget, popupTarget);
        }
    }
}
