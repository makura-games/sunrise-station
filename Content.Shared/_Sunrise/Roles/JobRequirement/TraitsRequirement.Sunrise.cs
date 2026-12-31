using System.Diagnostics.CodeAnalysis;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Roles;

public sealed partial class TraitsRequirement
{
    /// <summary>
    /// Проверяет отсутствие запрещённых черт у персонажа и формирует подсказку со списком выбранных запрещённых черт.
    /// </summary>
    /// <returns>True, если ни одна из запрещённых черт не выбрана у персонажа.</returns>
    private bool CheckBlacklistedTraits(
        IPrototypeManager protoManager,
        HumanoidCharacterProfile profile,
        [NotNullWhen(false)] out FormattedMessage? reason)
    {
        reason = null;
        var blockedTraits = new List<string>();

        foreach (var trait in Traits)
        {
            if (profile.TraitPreferences.Contains(trait))
                blockedTraits.Add($"[color=yellow]{Loc.GetString(protoManager.Index(trait).Name)}[/color]");
        }

        if (blockedTraits.Count == 0)
            return true;

        reason = FormattedMessage.FromMarkupPermissive(
            $"{Loc.GetString("role-timer-blacklisted-traits")}\n{string.Join(", ", blockedTraits)}");
        return false;
    }
}
