using System.Linq;

namespace Content.Shared._Sunrise.Options;

/// <summary>
/// Конечный словарь основных клавиш и стандартных модификаторов.
/// Названия устройств, локализованные строки и пользовательские команды не передаются.
/// </summary>
public static class SettingsKeyBindingEncoding
{
    public const string UnboundLabel = "unbound";
    public const string OtherLabel = "other";

    private const string UnknownKey = "Unknown";

    private static readonly HashSet<string> Keys = (
        "MouseLeft MouseRight MouseMiddle MouseButton4 MouseButton5 MouseButton6 MouseButton7 MouseButton8 MouseButton9 " +
        "A B C D E F G H I J K L M N O P Q R S T U V W X Y Z " +
        "Num0 Num1 Num2 Num3 Num4 Num5 Num6 Num7 Num8 Num9 " +
        "NumpadNum0 NumpadNum1 NumpadNum2 NumpadNum3 NumpadNum4 NumpadNum5 NumpadNum6 NumpadNum7 NumpadNum8 NumpadNum9 " +
        "Escape Control Shift Alt LSystem RSystem Menu LBracket RBracket SemiColon Comma Period Apostrophe Slash BackSlash Tilde Equal " +
        "Space Return NumpadEnter BackSpace Tab PageUp PageDown End Home Insert Delete Minus " +
        "NumpadAdd NumpadSubtract NumpadDivide NumpadMultiply NumpadDecimal Left Right Up Down " +
        "F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 F13 F14 F15 F16 F17 F18 F19 F20 F21 F22 F23 F24 " +
        "Pause World1 CapsLock ScrollLock Help Stop Again Props Undo Cut Copy Open Paste Find").Split(' ').ToHashSet();

    // Порядок задаёт единственную запись комбинации независимо от порядка нажатия модификаторов.
    private static readonly (string Prefix, string[] Keys)[] Modifiers =
    [
        ("Ctrl+", ["Control"]),
        ("Alt+", ["Alt"]),
        ("Shift+", ["Shift"]),
        ("Super+", ["LSystem", "RSystem"]),
    ];

    /// <summary>
    /// Возвращает подпись комбинации. Неизвестные клавиши и модификаторы учитываются как <see cref="OtherLabel"/>.
    /// </summary>
    public static string GetLabel(string? key, params string?[] modifiers)
    {
        if (key is null or UnknownKey)
            return UnboundLabel;

        var pressed = modifiers.Where(modifier => modifier is not (null or UnknownKey)).ToArray();
        if (!Keys.Contains(key) || pressed.Any(modifier => !Modifiers.Any(known => known.Keys.Contains(modifier))))
            return OtherLabel;

        return string.Concat(Modifiers.Where(known => known.Keys.Any(pressed.Contains)).Select(known => known.Prefix)) + key;
    }

    /// <summary>
    /// Проверяет, что подпись могла быть получена из <see cref="GetLabel"/>.
    /// </summary>
    public static bool IsKnownLabel(string label)
    {
        if (label is UnboundLabel or OtherLabel)
            return true;

        foreach (var (prefix, _) in Modifiers)
        {
            if (label.StartsWith(prefix, StringComparison.Ordinal))
                label = label[prefix.Length..];
        }

        return Keys.Contains(label);
    }
}
