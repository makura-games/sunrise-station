using Content.Server.NPC;
using Content.Server.NPC.HTN.Preconditions;

namespace Content.Server._Sunrise.BodyVault;

/// <summary>
/// Есть ли в хранилище самого моба место для ещё одного тела.
/// </summary>
public sealed partial class BodyVaultRoomPrecondition : HTNPrecondition
{
    [Dependency] private IEntityManager _entManager = default!;

    public override bool IsMet(NPCBlackboard blackboard)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        return _entManager.TryGetComponent<BodyVaultComponent>(owner, out var vault) &&
               _entManager.System<BodyVaultSystem>().HasRoom((owner, vault));
    }
}
