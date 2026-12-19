using Robust.Shared.Prototypes;

namespace Content.Shared.Chat.TypingIndicator;

public abstract partial class SharedTypingIndicatorSystem
{
    /// <summary>Меняет пресет штатного индикатора и синхронизирует его с клиентами.</summary>
    public void SetIndicatorPrototype(EntityUid uid, ProtoId<TypingIndicatorPrototype> prototype)
    {
        var indicator = EnsureComp<TypingIndicatorComponent>(uid);
        if (indicator.TypingIndicatorPrototype == prototype)
            return;

        indicator.TypingIndicatorPrototype = prototype;
        Dirty(uid, indicator);
    }
}
