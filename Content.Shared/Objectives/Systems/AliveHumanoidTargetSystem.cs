using System.Diagnostics.CodeAnalysis;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared._Sunrise.DmArena;

namespace Content.Shared.Objectives.Systems;

public sealed partial class AliveHumanoidTargetSystem : MindTargetSystem<MindComponent>
{
    [Dependency] private MobStateSystem _mobState = default!;

    protected override bool ValidateEntity(Entity<MindComponent> entity, [NotNullWhen(true)] out Entity<MindComponent>? mind)
    {
        mind = entity;
        if (entity.Comp.CurrentEntity is not { } humanoid)
            return false;

        // Sunrise added start - бойцы ДМ арены не цели
        if (HasComp<DmArenaFighterComponent>(humanoid))
            return false;
        // Sunrise added end

        return _mobState.IsAlive(humanoid) && HasComp<HumanoidProfileComponent>(humanoid);
    }
}

public sealed partial class AliveHumansPool : MindPool<AliveHumanoidTargetSystem>;
