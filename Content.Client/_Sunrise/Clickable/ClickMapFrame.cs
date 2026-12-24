namespace Content.Client.Clickable;

/// <summary>
/// Область одного кадра в карте прозрачности атласа.
/// </summary>
internal readonly record struct ClickMapFrame(ClickMapManager.ClickMap Map, Vector2i Offset, Vector2i Size);
