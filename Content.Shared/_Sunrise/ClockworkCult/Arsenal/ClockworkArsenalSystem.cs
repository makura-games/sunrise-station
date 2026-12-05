using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Actions;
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
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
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
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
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
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StutteringSystem _stutter = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    [Dependency]
    private Content.Shared._Sunrise.ClockworkCult.ItemEnchant.ClockworkItemEnchantSystem _enchant = default!;

    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private ExamineSystemShared _examine = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<MeleeWeaponComponent> _meleeQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownItemQuery = default!;
    [Dependency] private EntityQuery<EmbeddableProjectileComponent> _embedQuery = default!;
    [Dependency] private EntityQuery<StealthComponent> _stealthQuery = default!;
    [Dependency] private EntityQuery<ReflectComponent> _reflectQuery = default!;
    [Dependency] private EntityQuery<ClockworkSwordsmanBuffComponent> _swordsmanBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkRobeInvisBuffComponent> _robeInvisBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkRobeSpeedBuffComponent> _robeSpeedBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkCuirassHardenBuffComponent> _hardenBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkGlovesFastpunchBuffComponent> _fastpunchBuffQuery = default!;
    [Dependency] private EntityQuery<ClockworkGlovesFireBuffComponent> _fireBuffQuery = default!;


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
    public void EndSwordsmanBuff(Entity<ClockworkSwordsmanBuffComponent> ent,
        bool deductCharge = true,
        bool notify = true)
    {
        EndBuff(ent, ent.Comp.Holder, "clockwork-sword-swordsman-ended", deductCharge, notify);
    }

    /// <summary>
    /// Завершает активное усиление маскировки мантии и раскрывает владельца.
    /// </summary>
    public void EndRobeInvisBuff(Entity<ClockworkRobeInvisBuffComponent> ent,
        bool deductCharge = true,
        bool notify = true)
    {
        EndBuff(ent, ent.Comp.Wearer, "clockwork-robe-invis-ended", deductCharge, notify);
    }

    /// <summary>
    /// Завершает активное усиление ускорения мантии и обновляет скорость передвижения владельца.
    /// </summary>
    public void EndRobeSpeedBuff(Entity<ClockworkRobeSpeedBuffComponent> ent,
        bool deductCharge = true,
        bool notify = true)
    {
        EndBuff(ent, ent.Comp.Wearer, "clockwork-robe-speed-ended", deductCharge, notify);
    }

    /// <summary>
    /// Завершает активное усиление закалки кирасы.
    /// </summary>
    public void EndCuirassHardenBuff(Entity<ClockworkCuirassHardenBuffComponent> ent,
        bool deductCharge = true,
        bool notify = true)
    {
        EndBuff(ent, ent.Comp.Wearer, "clockwork-cuirass-harden-ended", deductCharge, notify);
    }

    /// <summary>
    /// Завершает активное усиление быстрых ударов на перчатках.
    /// </summary>
    public void EndGlovesFastpunchBuff(Entity<ClockworkGlovesFastpunchBuffComponent> ent,
        bool deductCharge = true,
        bool notify = true)
    {
        EndBuff(ent, ent.Comp.Wearer, "clockwork-gloves-fastpunch-ended", deductCharge, notify);
    }

    /// <summary>
    /// Завершает активное огненное усиление на перчатках.
    /// </summary>
    public void EndGlovesFireBuff(Entity<ClockworkGlovesFireBuffComponent> ent,
        bool deductCharge = true,
        bool notify = true)
    {
        EndBuff(ent, ent.Comp.Wearer, "clockwork-gloves-fire-ended", deductCharge, notify);
    }

    private void EndBuff<T>(Entity<T> ent, EntityUid? user, string endedMessage, bool deductCharge, bool notify)
        where T : Component
    {
        if (!RemComp<T>(ent.Owner))
            return;

        if (deductCharge && _activeEnchantQuery.TryGetComponent(ent.Owner, out var active))
            _enchant.DeductCharge((ent.Owner, active), user: user);

        if (notify && _net.IsServer)
        {
            var popupTarget = user is { } recipient && Exists(recipient) ? recipient : ent.Owner;
            _popup.PopupEntity(Loc.GetString(endedMessage), popupTarget, popupTarget);
        }
    }
}
