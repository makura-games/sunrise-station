using System.Diagnostics.CodeAnalysis;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Disguise;

/// <summary>
/// Manages entity disguise states, appearance/metadata swapping, strap blocking while disguised,
/// and reveal triggers.
/// </summary>
public sealed partial class DisguiseSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;

    [Dependency] private EntityQuery<DisguisableComponent> _disguisableQuery = default!;
    [Dependency] private EntityQuery<StrapComponent> _strapQuery = default!;

    private static readonly SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DisguisableComponent, DamageDealtEvent>(OnDamageDealt);
        SubscribeLocalEvent<DisguisableComponent, AnchorStateChangedEvent>(OnAnchorChanged);
        SubscribeLocalEvent<DisguisableComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<DisguisableComponent, StrapAttemptEvent>(OnStrapAttempt);
        if (_net.IsServer)
            SubscribeLocalEvent<DisguisableComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnShutdown(Entity<DisguisableComponent> ent, ref ComponentShutdown args)
    {
        if (_net.IsServer && !TerminatingOrDeleted(ent) && ent.Comp.ActiveDisguise != null)
            DoRevealDisguise(ent);
    }

    private void OnStrapAttempt(Entity<DisguisableComponent> ent, ref StrapAttemptEvent args)
    {
        if (IsDisguised(ent))
            args.Cancelled = true;
    }

    private void OnInteractUsing(Entity<DisguisableComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!ent.Comp.RevealOnInteractUsing || !IsDisguised(ent))
            return;

        if (TryRevealDisguise(ent, args.User))
            args.Handled = true;
    }

    private void OnDamageDealt(Entity<DisguisableComponent> ent, ref DamageDealtEvent args)
    {
        if (!ent.Comp.RevealOnDamage || !args.Damage.AnyPositive())
            return;

        if (ent.Comp.ActiveDisguise != null)
            TryRevealDisguise(ent);
    }

    private void OnAnchorChanged(Entity<DisguisableComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (!args.Anchored && ent.Comp.RevealOnUnanchor)
        {
            if (ent.Comp.ActiveDisguise != null)
                TryRevealDisguise(ent);
        }
    }

    /// <summary>
    /// Returns whether the entity currently has an active disguise.
    /// </summary>
    public bool IsDisguised(Entity<DisguisableComponent> ent) => ent.Comp.ActiveDisguise != null;

    /// <summary>
    /// Returns whether the entity currently has an active disguise.
    /// </summary>
    public bool IsDisguised(EntityUid uid, DisguisableComponent? comp = null)
    {
        if (!_disguisableQuery.Resolve(uid, ref comp, false))
            return false;

        return comp.ActiveDisguise != null;
    }

    /// <summary>
    /// Outputs the currently active disguise prototype ID if the entity is disguised.
    /// </summary>
    public bool TryGetActiveDisguise(EntityUid uid, [NotNullWhen(true)] out EntProtoId? disguiseProto, DisguisableComponent? comp = null)
    {
        if (_disguisableQuery.Resolve(uid, ref comp, false) && comp.ActiveDisguise is { } active)
        {
            disguiseProto = active;
            return true;
        }

        disguiseProto = null;
        return false;
    }

    /// <summary>
    /// Checks whether <paramref name="ent"/> may disguise as <paramref name="disguiseProto"/>.
    /// </summary>
    public bool CanDisguise(Entity<DisguisableComponent> ent, EntProtoId disguiseProto)
    {
        return CanDisguise(ent.Owner, disguiseProto, ent.Comp);
    }

    /// <summary>
    /// Checks whether <paramref name="uid"/> may disguise as <paramref name="disguiseProto"/>.
    /// </summary>
    public bool CanDisguise(EntityUid uid, EntProtoId disguiseProto, DisguisableComponent? comp = null)
    {
        if (!_disguisableQuery.Resolve(uid, ref comp, false))
            return false;

        if (!comp.DisguisePrototypes.Contains(disguiseProto))
            return false;

        return _proto.HasIndex(disguiseProto);
    }

    /// <summary>
    /// Disguises <paramref name="ent"/> as <paramref name="disguiseProto"/> if permitted.
    /// </summary>
    public bool TryDisguise(Entity<DisguisableComponent> ent, EntProtoId disguiseProto)
    {
        return TryDisguise(ent.Owner, disguiseProto, ent.Comp);
    }

    /// <summary>
    /// Disguises <paramref name="uid"/> as <paramref name="disguiseProto"/> if permitted.
    /// </summary>
    public bool TryDisguise(EntityUid uid, EntProtoId disguiseProto, DisguisableComponent? comp = null)
    {
        if (!_disguisableQuery.Resolve(uid, ref comp, false))
            return false;

        if (!CanDisguise((uid, comp), disguiseProto))
            return false;

        DoDisguise((uid, comp), disguiseProto);
        return true;
    }

    private void DoDisguise(Entity<DisguisableComponent> ent, EntProtoId disguiseProto)
    {
        if (!_net.IsServer)
            return;

        if (!_proto.TryIndex(disguiseProto, out var proto))
            return;

        if (_strapQuery.TryGetComponent(ent.Owner, out var strap))
        {
            ent.Comp.OriginalStrapEnabled ??= strap.Enabled;
            _buckle.StrapSetEnabled(ent.Owner, false, strap);
        }

        var meta = MetaData(ent.Owner);
        ent.Comp.OriginalName ??= meta.EntityName;
        ent.Comp.OriginalDescription ??= meta.EntityDescription;

        ent.Comp.ActiveDisguise = disguiseProto;
        Dirty(ent);

        _metaData.SetEntityName(ent.Owner, proto.Name, meta);
        _metaData.SetEntityDescription(ent.Owner, proto.Description, meta);

        _appearance.SetData(ent.Owner, DisguiseVisuals.Disguised, true);
        _appearance.SetData(ent.Owner, DisguiseVisuals.PrototypeId, disguiseProto.Id);

        var ev = new DisguiseStateChangedEvent(true);
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    /// <summary>
    /// Returns whether <paramref name="ent"/> can currently have its disguise revealed.
    /// </summary>
    public bool CanRevealDisguise(Entity<DisguisableComponent> ent)
    {
        return ent.Comp.ActiveDisguise != null;
    }

    /// <summary>
    /// Reveals an active disguise on <paramref name="ent"/>.
    /// </summary>
    public bool TryRevealDisguise(Entity<DisguisableComponent> ent, EntityUid? user = null)
    {
        if (!CanRevealDisguise(ent))
            return false;

        DoRevealDisguise(ent, user);
        return true;
    }

    /// <summary>
    /// Reveals an active disguise on <paramref name="uid"/>.
    /// </summary>
    public bool TryRevealDisguise(EntityUid uid, DisguisableComponent? comp = null, EntityUid? user = null)
    {
        if (!_disguisableQuery.Resolve(uid, ref comp, false))
            return false;

        return TryRevealDisguise((uid, comp), user);
    }

    private void DoRevealDisguise(Entity<DisguisableComponent> ent, EntityUid? user = null)
    {
        if (!_net.IsServer)
            return;

        var meta = MetaData(ent.Owner);
        if (ent.Comp.OriginalName != null)
            _metaData.SetEntityName(ent.Owner, ent.Comp.OriginalName, meta);

        if (ent.Comp.OriginalDescription != null)
            _metaData.SetEntityDescription(ent.Owner, ent.Comp.OriginalDescription, meta);

        ent.Comp.OriginalName = null;
        ent.Comp.OriginalDescription = null;

        ent.Comp.ActiveDisguise = null;
        Dirty(ent);

        if (ent.Comp.OriginalStrapEnabled is { } enabled && _strapQuery.TryGetComponent(ent.Owner, out var strap))
            _buckle.StrapSetEnabled(ent.Owner, enabled, strap);
        ent.Comp.OriginalStrapEnabled = null;

        _appearance.SetData(ent.Owner, DisguiseVisuals.Disguised, false);

        _audio.PlayPvs(SparkSound, ent.Owner);

        if (user != null)
        {
            _popup.PopupEntity(
                Loc.GetString("disguise-revealed", ("entity", ent.Owner)),
                ent.Owner,
                user.Value);
        }

        var ev = new DisguiseStateChangedEvent(false);
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    /// <summary>
    /// Toggles the specified disguise prototype on <paramref name="ent"/>.
    /// </summary>
    public bool TryToggleDisguise(Entity<DisguisableComponent> ent, EntProtoId disguiseProto)
    {
        if (ent.Comp.ActiveDisguise == disguiseProto)
            return TryRevealDisguise(ent);

        return TryDisguise(ent, disguiseProto);
    }
}

/// <summary>
/// Raised on an entity when its disguise state changes.
/// </summary>
[ByRefEvent]
public readonly record struct DisguiseStateChangedEvent(bool Disguised);
