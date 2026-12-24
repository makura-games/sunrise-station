using Robust.Shared.Serialization;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

public sealed partial class ParallaxLayerConfig : ISerializationHooks
{
    /// <summary>
    /// Rotation of the layer around its center, in degrees.
    /// Supported only for non-tiled layers: rotated tiles leave gaps between each other.
    /// </summary>
    [DataField]
    public Angle Rotation { get; set; }

    void ISerializationHooks.AfterDeserialization()
    {
        // Ошибка уровня Error роняет интеграционные тесты, поэтому некорректный прототип не пройдёт CI.
        if (Tiled && Rotation != Angle.Zero && !Fullscreen)
        {
            Logger.GetSawmill("parallax").Error(
                $"Parallax layer with texture {Texture?.GetType().Name ?? "null"} is tiled and rotated by {Rotation.Degrees} degrees. " +
                "Rotated tiles leave gaps; set tiled: false or remove rotation.");
        }
    }
}
