namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

public enum MartialReset : byte { TargetChange, WeaponHit, LeaveCombat, Death, Miss }
public enum MartialConsume : byte { All, Matched, None }
public enum MartialTargetPolicy : byte { Same, Any, Held, Self }
public enum MartialPhase : byte { After, Before }
public enum MartialAbility : byte { HardGrab, MimeStunner, MimeWall, MimeChucks }
public enum MartialTrigger : byte
{
    UnarmedHit, WeaponHit, Disarm, Grab, GrabRepeat, Hug, Miss, IncomingAttack,
    SelfDisarm,
}
