using Content.Server._Sunrise.WorldConversion;
using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Body;
using Content.Shared.Chat;
using Content.Shared.EntityEffects;
using Content.Shared.Gibbing;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.EntityEffects.Effects;

public sealed partial class SunriseReplaceBodyEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseReplaceBody>
{
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseReplaceBody> args)
    {
        if (TerminatingOrDeleted(entity) || EntityManager.IsQueuedForDeletion(entity) ||
            args.Effect.Prototypes.Length == 0)
            return;
        var hasMind = _minds.TryGetMind(entity, out var mindId, out var mind);
        if (hasMind && mind!.VisitingEntity != null)
            return;
        var critical = _mobs.IsCritical(entity);
        if ((_mobs.IsAlive(entity) || critical) && hasMind && mind != null)
        {
            var prototype = _random.Pick(args.Effect.Prototypes);
            if (!_prototypes.HasIndex(prototype))
                return;
            var replacement = Spawn(prototype, _transform.GetMoverCoordinates(entity));
            _minds.TransferTo(mindId, replacement, mind: mind);
            if (mind.OwnedEntity != replacement)
            {
                QueueDel(replacement);
                return;
            }
            _effects.TryApplyEffects(replacement, args.Effect.ReplacementEffects, args.Scale, args.User);
        }
        else if (critical || !args.Effect.DestroyWithoutMind)
            return;
        _effects.TryApplyEffects(entity, args.Effect.OriginalEffects, args.Scale, args.User);
        if (TerminatingOrDeleted(entity) || EntityManager.IsQueuedForDeletion(entity))
            return;
        if (args.Effect.GibOriginal && HasComp<BodyComponent>(entity))
            _gibbing.Gib(entity);
        else
            QueueDel(entity);
    }
}

public sealed partial class SunriseAddMindRoleEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseAddMindRole>
{
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedRoleSystem _roles = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseAddMindRole> args)
    {
        if (!_minds.TryGetMind(entity, out var mindId, out var mind))
            return;
        foreach (var role in mind.MindRoleContainer.ContainedEntities)
        {
            if (MetaData(role).EntityPrototype?.ID == args.Effect.Role.Id)
                return;
        }
        _roles.MindAddRole(mindId, args.Effect.Role, mind);
    }
}

public sealed partial class SunriseConvertMobEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseConvertMob>
{
    [Dependency] private WorldConversionSystem _conversion = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseConvertMob> args)
    {
        if (_conversion.TryConvertMobEntity(entity, args.Effect.ConversionMap, out var replacement))
            _effects.TryApplyEffects(replacement, args.Effect.SuccessEffects, args.Scale, args.User);
    }
}

public sealed partial class SunriseServerMessageEntityEffectSystem : EntityEffectSystem<ActorComponent, SunriseServerMessage>
{
    [Dependency] private IChatManager _chat = default!;

    protected override void Effect(Entity<ActorComponent> entity, ref EntityEffectEvent<SunriseServerMessage> args)
    {
        var message = Loc.GetString(args.Effect.Message);
        _chat.ChatMessageToOne(ChatChannel.Server, message,
            Loc.GetString("chat-manager-server-wrap-message", ("message", message)), entity,
            false, entity.Comp.PlayerSession.Channel, colorOverride: args.Effect.Color);
    }
}
