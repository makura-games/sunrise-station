using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Enums;

namespace Content.Shared._Sunrise.Xenobiology.Potions;

public sealed partial class SlimeGenderChangePotionSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private HumanoidProfileSystem _humanoidProfileSystem = default!;
    [Dependency] private SharedPopupSystem _sharedPopupSystem = default!;
    
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeGenderChangePotionComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<SlimeGenderChangePotionComponent, GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
    }
    
    private void OnAfterInteract(Entity<SlimeGenderChangePotionComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.Target.HasValue || !args.CanReach) return;
        args.Handled = true;
        if (TryDo(ent, args.Target.Value, args.User))
            PredictedQueueDel(args.Used);
    }

    private bool TryDo(Entity<SlimeGenderChangePotionComponent> potion, EntityUid target, EntityUid user)
    {
        if (!_entityManager.TryGetComponent(target, out HumanoidProfileComponent? profile))
            return false;

        var canDo = CanDo(potion, profile, out var failure);
        Do(potion, target, user, profile, canDo, failure);
        return canDo;
    }

    private bool CanDo(Entity<SlimeGenderChangePotionComponent> potion, HumanoidProfileComponent profile, out GenderPotionFailure failure)
    {
        if (!potion.Comp.Gender.HasValue)
        {
            failure = GenderPotionFailure.GenderNotSelected;
            return false;
        }

        if (potion.Comp.Gender.Value == profile.Gender)
        {
            failure = GenderPotionFailure.GenderAlreadySet;
            return false;
        }

        failure = GenderPotionFailure.None;
        return true;
    }

    private void Do(Entity<SlimeGenderChangePotionComponent> potion, EntityUid target, EntityUid user, HumanoidProfileComponent profile, bool canDo, GenderPotionFailure failure)
    {
        if (!canDo)
        {
            var message = failure switch
            {
                GenderPotionFailure.GenderNotSelected => Loc.GetString("slime-gender-potion-select-first"),
                GenderPotionFailure.GenderAlreadySet => Loc.GetString("slime-gender-potion-already-set", ("gender", Loc.GetString($"comp-gender-change-potion-{potion.Comp.Gender!.Value.ToString().ToLowerInvariant()}"))),
                _ => string.Empty,
            };
            _sharedPopupSystem.PopupPredicted(message, user, user);
            return;
        }

        var gender = potion.Comp.Gender!.Value;
        _humanoidProfileSystem.SetGender((target, profile), gender);
        var genderName = Loc.GetString($"comp-gender-change-potion-{gender.ToString().ToLowerInvariant()}");
        _sharedPopupSystem.PopupPredicted(Loc.GetString("slime-gender-potion-set", ("gender", genderName)), user, user);
    }

    private void OnGetVerbs(Entity<SlimeGenderChangePotionComponent> entity, ref GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess)
            return;

        var setGenderCategory = new VerbCategory(Loc.GetString("comp-gender-change-potion-category"), null, false);

        var setNeuterVerb = new InteractionVerb();
        setNeuterVerb.Text = Loc.GetString("comp-gender-change-potion-neuter");
        setNeuterVerb.Act = () => SetGender(entity, Gender.Neuter);
        setNeuterVerb.Disabled = entity.Comp.Gender == Gender.Neuter;
        setNeuterVerb.Message = setNeuterVerb.Disabled
            ? Loc.GetString("comp-gender-change-potion-neuter-set-already")
            : Loc.GetString("comp-gender-change-potion-neuter-set");
        setNeuterVerb.Category = setGenderCategory;
        
        var setEpiceneVerb = new InteractionVerb();
        setEpiceneVerb.Text = Loc.GetString("comp-gender-change-potion-epicene");
        setEpiceneVerb.Act = () => SetGender(entity, Gender.Epicene);
        setEpiceneVerb.Disabled = entity.Comp.Gender == Gender.Epicene;
        setEpiceneVerb.Message = setEpiceneVerb.Disabled
            ? Loc.GetString("comp-gender-change-potion-epicene-set-already")
            : Loc.GetString("comp-gender-change-potion-epicene-set");
        setEpiceneVerb.Category = setGenderCategory;
        
        var setFemaleVerb = new InteractionVerb();
        setFemaleVerb.Text = Loc.GetString("comp-gender-change-potion-female");
        setFemaleVerb.Act = () => SetGender(entity, Gender.Female);
        setFemaleVerb.Disabled = entity.Comp.Gender == Gender.Female;
        setFemaleVerb.Message = setFemaleVerb.Disabled
            ? Loc.GetString("comp-gender-change-potion-female-set-already")
            : Loc.GetString("comp-gender-change-potion-female-set");
        setFemaleVerb.Category = setGenderCategory;
        
        var setMaleVerb = new InteractionVerb();
        setMaleVerb.Text = Loc.GetString("comp-gender-change-potion-male");
        setMaleVerb.Act = () => SetGender(entity, Gender.Male);
        setMaleVerb.Disabled = entity.Comp.Gender == Gender.Male;
        setMaleVerb.Message = setMaleVerb.Disabled
            ? Loc.GetString("comp-gender-change-potion-male-set-already")
            : Loc.GetString("comp-gender-change-potion-male-set");
        setMaleVerb.Category = setGenderCategory;
        
        args.Verbs.Add(setNeuterVerb);
        args.Verbs.Add(setEpiceneVerb);
        args.Verbs.Add(setFemaleVerb);
        args.Verbs.Add(setMaleVerb);
    }

    private void SetGender(Entity<SlimeGenderChangePotionComponent> entity, Gender gender)
    {
        entity.Comp.Gender = gender;
        Dirty(entity);
    }

    private enum GenderPotionFailure
    {
        None,
        GenderNotSelected,
        GenderAlreadySet,
    }
}
