using Content.Shared.Lathe;

// ReSharper disable once CheckNamespace
namespace Content.Server.Lathe;

public sealed partial class LatheSystem
{
    /// <summary>
    /// Возвращает материалы и дополнительную валюту за всю очередь и текущую печать без записи пользовательских админ-логов.
    /// </summary>
    public void ClearQueueAndAbortProduction(EntityUid uid, LatheComponent? component = null)
    {
        if (!Resolve(uid, ref component, false))
            return;

        foreach (var batch in component.Queue)
            RefundBatch(uid, component, batch);

        component.Queue.Clear();
        AbortProduction(uid, component);
    }
}
