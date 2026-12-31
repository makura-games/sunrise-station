using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Базовый источник процедурного слоя: изображение целиком рисует шейдер поверх backing-текстуры.
/// Наследники задают свой шейдер по умолчанию и переносят типизированные поля прототипа в uniforms.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class ProceduralParallaxTextureSource : IParallaxTextureSource
{
    /// <summary>
    /// Логический размер холста в пикселях. От него зависят размер слоя в мире и в UI.
    /// </summary>
    [DataField]
    public Vector2 Size { get; protected set; } = new(512f, 512f);

    /// <summary>
    /// Явный seed слоя. Если не задан, seed выводится из id прототипа параллакса и индекса слоя,
    /// поэтому одинаковые настройки на разных картах всё равно дают разное небо.
    /// </summary>
    [DataField]
    public float? Seed { get; protected set; }

    /// <summary>
    /// Шейдер, который используется, если в конфиге слоя не указан свой.
    /// </summary>
    public virtual ProtoId<ShaderPrototype>? DefaultShader => null;

    /// <summary>
    /// Удерживать нетайловый слой в пределах видимой области. Нужно небесным объектам:
    /// размер вида у игроков разный, и объект с позицией у края мог оказаться за экраном.
    /// </summary>
    public virtual bool KeepInView => false;

    /// <summary>
    /// Переносит параметры источника в уникальный экземпляр шейдера слоя.
    /// Вызывается один раз после загрузки параллакса.
    /// </summary>
    /// <param name="shader">Уникальный экземпляр шейдера, принадлежащий слою.</param>
    /// <param name="seed">Итоговый seed слоя.</param>
    /// <param name="dependencies">Коллекция зависимостей клиента.</param>
    public virtual void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        shader.SetParameter("seed", seed);
    }

    /// <summary>
    /// Обновляет uniforms, зависящие от кадра: seed раунда и сдвиг оттенка.
    /// </summary>
    /// <param name="shader">Шейдер слоя.</param>
    /// <param name="roundSeed">Seed неба на текущий раунд, ноль — без вариаций.</param>
    /// <param name="hueShift">Сдвиг оттенка в радианах.</param>
    public virtual void ApplyFrameParameters(ShaderInstance shader, int roundSeed, float hueShift)
    {
        shader.SetParameter("roundSeed", (float) roundSeed);
        shader.SetParameter("hueShift", hueShift);
    }

    /// <summary>
    /// Загружает текстуру, поверх которой рисует шейдер. По умолчанию это белая текстура 1x1.
    /// </summary>
    protected virtual Task<Texture> GenerateBackingTexture(CancellationToken cancel)
    {
        return Task.FromResult(Texture.White);
    }

    /// <summary>
    /// Освобождает backing-текстуру, если она загружалась.
    /// </summary>
    protected virtual void UnloadBackingTexture(IDependencyCollection dependencies)
    {
    }

    Task<Texture> IParallaxTextureSource.GenerateTexture(CancellationToken cancel)
    {
        return GenerateBackingTexture(cancel);
    }

    void IParallaxTextureSource.Unload(IDependencyCollection dependencies)
    {
        UnloadBackingTexture(dependencies);
    }
}
