using Content.Shared.DoAfter;
using Content.Shared.Defects.Systems;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.Wieldable;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.Weapons.Ranged.Systems;

// Обрабатывает шанс клина для оружия с GunJamDefectComponent.
// Клин устраняется через действие оружия (Z / Use In Hand) или отдельную клавишу затвора (C / CockGun).
public sealed partial class GunJamSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DefectSystem _defectSystem = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGunSystem _gun = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GunJamDefectComponent, AttemptShootEvent>(OnAttemptShoot);
        SubscribeLocalEvent<GunJamDefectComponent, GunShotEvent>(OnGunShot);
        SubscribeLocalEvent<GunJamDefectComponent, UseInHandEvent>(OnUseInHand, before: [typeof(SharedGunSystem), typeof(BeltFeedSystem), typeof(SharedWieldableSystem)]);
        SubscribeLocalEvent<GunJamDefectComponent, GunCockedEvent>(OnGunCocked);
        SubscribeLocalEvent<GunJamDefectComponent, GunJamClearDoAfterEvent>(OnJamClearDoAfter);
    }

    private void OnAttemptShoot(Entity<GunJamDefectComponent> ent, ref AttemptShootEvent args)
    {
        if (!ent.Comp.IsJammed)
            return;

        args.Cancelled = true;

        // Rate-limit the popup to avoid flooding the screen when the player holds the trigger.
        if (_timing.CurTime < ent.Comp.NextPopupTime)
            return;

        ent.Comp.NextPopupTime = _timing.CurTime + ent.Comp.PopupCooldown;
        _popup.PopupEntity(Loc.GetString("gun-jam-blocked"), ent, args.User, PopupType.SmallCaution);
    }

    private void OnGunShot(Entity<GunJamDefectComponent> ent, ref GunShotEvent args)
    {
        if (ent.Comp.IsJammed)
            return;

        var jamChance = Math.Clamp(ent.Comp.JamChance * _defectSystem.GetDefectSeverityMultiplier(ent.Owner), 0f, 1f);
        if (!SharedRandomExtensions.PredictedProb(_timing, jamChance, GetNetEntity(ent)))
            return;

        ent.Comp.IsJammed = true;
        Dirty(ent, ent.Comp);

        _audio.PlayPredicted(ent.Comp.SoundJamRack, ent.Owner, args.User);
        _popup.PopupEntity(Loc.GetString("gun-jam-jammed"), ent, args.User, PopupType.SmallCaution);
    }

    private void OnUseInHand(Entity<GunJamDefectComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !ent.Comp.IsJammed)
            return;

        args.Handled = true;
        StartJamClearDoAfter(ent, args.User);
    }

    private void OnGunCocked(Entity<GunJamDefectComponent> ent, ref GunCockedEvent args)
    {
        if (!ent.Comp.IsJammed)
            return;

        args.Cancelled = true;
        StartJamClearDoAfter(ent, args.User);
    }

    private void StartJamClearDoAfter(Entity<GunJamDefectComponent> ent, EntityUid user)
    {
        _doAfter.TryStartDoAfter(new DoAfterArgs(
            EntityManager,
            user,
            ent.Comp.ClearJamDelay,
            new GunJamClearDoAfterEvent(),
            ent.Owner,
            used: ent.Owner)
        {
            NeedHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            BreakOnDropItem = true,
        });
    }

    private void OnJamClearDoAfter(Entity<GunJamDefectComponent> ent, ref GunJamClearDoAfterEvent args)
    {
        if (args.Cancelled || !ent.Comp.IsJammed)
            return;

        ClearJam(ent, args.User);
    }

    private void ClearJam(Entity<GunJamDefectComponent> ent, EntityUid user)
    {
        ent.Comp.IsJammed = false;
        Dirty(ent, ent.Comp);
        _audio.PlayPredicted(_gun.GetRackSound(ent.Owner) ?? ent.Comp.SoundJamRack, ent.Owner, user);

        if (_timing.CurTime < ent.Comp.NextPopupTime)
            return;

        ent.Comp.NextPopupTime = _timing.CurTime + ent.Comp.PopupCooldown;
        _popup.PopupEntity(Loc.GetString("gun-jam-cleared"), ent, user);
    }

    /// <summary>
    /// Снимает клин серверным поведением NPC, не требуя пользовательского действия и рук.
    /// </summary>
    public bool TryClearJam(EntityUid gun, EntityUid user)
    {
        if (!TryComp<GunJamDefectComponent>(gun, out var jam) || !jam.IsJammed)
            return false;

        ClearJam(new Entity<GunJamDefectComponent>(gun, jam), user);
        return true;
    }
}
