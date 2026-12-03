using Content.Shared.EntityEffects;
using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Заменяет тело случайным прототипом, переносит разум и применяет эффекты к новому телу.</summary>
public sealed partial class SunriseReplaceBody : EntityEffectBase<SunriseReplaceBody>
{
    [DataField(required: true)] public EntProtoId[] Prototypes = [];
    [DataField] public bool GibOriginal;
    [DataField] public bool DestroyWithoutMind;
    [DataField] public EntityEffect[] OriginalEffects = [];
    [DataField] public EntityEffect[] ReplacementEffects = [];
}

/// <summary>Добавляет разуму цели роль, если такой прототип роли ещё не назначен.</summary>
public sealed partial class SunriseAddMindRole : EntityEffectBase<SunriseAddMindRole>
{
    [DataField(required: true)] public EntProtoId Role;
}

/// <summary>Обращает моба по карте замен и применяет эффекты к полученной сущности.</summary>
public sealed partial class SunriseConvertMob : EntityEffectBase<SunriseConvertMob>
{
    [DataField(required: true)] public ProtoId<WorldConversionMapPrototype> ConversionMap;
    [DataField] public EntityEffect[] SuccessEffects = [];
}

/// <summary>Показывает управляющему целью игроку серверное сообщение заданного цвета.</summary>
public sealed partial class SunriseServerMessage : EntityEffectBase<SunriseServerMessage>
{
    [DataField(required: true)] public LocId Message;
    [DataField] public Color Color = Color.White;
}
