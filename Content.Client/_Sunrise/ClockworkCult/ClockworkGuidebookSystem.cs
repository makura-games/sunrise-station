using Content.Client.Guidebook;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Verbs;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Скрывает культовую справку замаскированных предметов и построек от посторонних.
/// </summary>
public sealed partial class ClockworkGuidebookSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DisguisableComponent, GetVerbsEvent<ExamineVerb>>(OnDisguisedGetVerbs,
            after: [typeof(GuidebookSystem)]);
    }

    private void OnDisguisedGetVerbs(Entity<DisguisableComponent> ent, ref GetVerbsEvent<ExamineVerb> args)
    {
        if (ent.Comp.ActiveDisguise == null || HasComp<ClockworkCultistComponent>(args.User) ||
            (!HasComp<ClockworkSlabComponent>(ent) && !HasComp<ClockworkStructureComponent>(ent)))
            return;

        // Справка не должна выдавать чужаку плиту-игрушку или замаскированную культовую мебель.
        var help = Loc.GetString("guide-help-verb");
        args.Verbs.RemoveWhere(verb => verb.Text == help);
    }
}
