using System.Linq;

namespace Content.Shared._Sunrise.Options;

/// <summary>
/// Общий конечный словарь основных клавиш и стандартных модификаторов.
/// Названия устройств, локализованные строки и пользовательские команды не передаются.
/// </summary>
public static class SettingsKeyBindingEncoding
{
    private static readonly string[] Keys = (
        "MouseLeft MouseRight MouseMiddle MouseButton4 MouseButton5 MouseButton6 MouseButton7 MouseButton8 MouseButton9 " +
        "A B C D E F G H I J K L M N O P Q R S T U V W X Y Z " +
        "Num0 Num1 Num2 Num3 Num4 Num5 Num6 Num7 Num8 Num9 " +
        "NumpadNum0 NumpadNum1 NumpadNum2 NumpadNum3 NumpadNum4 NumpadNum5 NumpadNum6 NumpadNum7 NumpadNum8 NumpadNum9 " +
        "Escape Control Shift Alt LSystem RSystem Menu LBracket RBracket SemiColon Comma Period Apostrophe Slash BackSlash Tilde Equal " +
        "Space Return NumpadEnter BackSpace Tab PageUp PageDown End Home Insert Delete Minus " +
        "NumpadAdd NumpadSubtract NumpadDivide NumpadMultiply NumpadDecimal Left Right Up Down " +
        "F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 F13 F14 F15 F16 F17 F18 F19 F20 F21 F22 F23 F24 " +
        "Pause World1 CapsLock ScrollLock Help Stop Again Props Undo Cut Copy Open Paste Find").Split(' ');

    // default/custom сохраняются для чтения снимков прежнего формата, но больше не отправляются клиентом.
    public static readonly string[] Labels = new[] { "unknown", "default", "custom", "unbound", "other" }
        .Concat(Keys.SelectMany(key => Enumerable.Range(0, 16).Select(mask => Prefix(mask) + key)))
        .ToArray();

    private static readonly Dictionary<string, ushort> Codes = Labels
        .Select((label, index) => (label, index)).ToDictionary(item => item.label, item => (ushort) item.index);

    /// <summary>
    /// Кодирует основную комбинацию, объединяя повторные модификаторы и отбрасывая произвольные строки.
    /// </summary>
    public static ushort Encode(string? key, string? mod1 = null, string? mod2 = null, string? mod3 = null)
    {
        if (key is null or "Unknown")
            return 3;

        var first = Modifier(mod1);
        var second = Modifier(mod2);
        var third = Modifier(mod3);
        if (first < 0 || second < 0 || third < 0)
            return 4;

        return Codes.TryGetValue(Prefix(first | second | third) + key, out var code) ? code : (ushort) 4;
    }

    /// <summary>
    /// Проверяет значение из сохранённого снимка, включая метки прежнего формата.
    /// </summary>
    public static bool IsKnownLabel(string label) => Codes.ContainsKey(label);

    private static int Modifier(string? key) => key switch
    {
        null or "Unknown" => 0,
        "Control" => 1,
        "Alt" => 2,
        "Shift" => 4,
        "LSystem" or "RSystem" => 8,
        _ => -1,
    };

    private static string Prefix(int mask) =>
        ((mask & 1) != 0 ? "Ctrl+" : "") +
        ((mask & 2) != 0 ? "Alt+" : "") +
        ((mask & 4) != 0 ? "Shift+" : "") +
        ((mask & 8) != 0 ? "Super+" : "");
}
