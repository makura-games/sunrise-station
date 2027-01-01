using System.Numerics;

namespace Content.Client.Chat.UI;

public abstract partial class SpeechBubble
{
    internal Func<Vector2, Vector2>? PreviewProjection { get; set; }
}
