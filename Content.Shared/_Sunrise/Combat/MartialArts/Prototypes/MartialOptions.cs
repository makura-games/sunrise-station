namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

public enum MartialReset : byte { TargetChange, WeaponHit, LeaveCombat, Death, Miss }
public enum MartialConsume : byte { All, Matched, None, Keep = None }
public enum MartialMatchMode : byte { Immediate, WaitForLonger }
public enum MartialTargetPolicy : byte { Same, Any, Held, Self }
public enum MartialPhase : byte { After, Before }
public enum MartialTrigger : byte
{
    UnarmedHit, WeaponHit, Disarm, Grab, GrabRepeat, Hug, Miss, IncomingAttack,
    Stationary, Movement, Throw, Shoot, StateChanged, Combo, StatusEnded, SelfDisarm,
}
