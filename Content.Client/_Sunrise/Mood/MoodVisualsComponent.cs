using Content.Shared._Sunrise.Mood;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Mood;

[RegisterComponent]
public sealed partial class MoodVisualsComponent : Component
{
    [DataField(required: true)]
    public ProtoId<MarkingPrototype> Marking;

    /// <summary>
    /// Показывать исходный спрайт, если данных о настроении нет.
    /// </summary>
    [DataField]
    public bool VisibleWithoutMood;

    /// <summary>
    /// Пороги, которых нет в словаре, скрывают маркировку.
    /// </summary>
    [DataField]
    public Dictionary<MoodThreshold, string> MoodStates = new();
}
