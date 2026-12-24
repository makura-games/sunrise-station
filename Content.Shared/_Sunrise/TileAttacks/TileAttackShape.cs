namespace Content.Shared._Sunrise.TileAttacks;

/// <summary>
/// Форма атаки: какие тайлы бьются и как они поделены на шаги.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class TileAttackShape
{
}

/// <summary>
/// Квадрат вокруг центра, сплошной или кольцом.
/// </summary>
public sealed partial class TileAttackSquare : TileAttackShape
{
    /// <summary>
    /// Радиус в тайлах: 0 — один тайл, 1 — квадрат 3x3.
    /// </summary>
    [DataField(required: true)]
    public int Radius;

    /// <summary>
    /// Сколько тайлов прибавляет к радиусу полная ярость, дробная часть отбрасывается.
    /// </summary>
    [DataField]
    public float RadiusPerRage;

    /// <summary>
    /// Радиус безопасной середины: 0 — свободен центр, 1 — квадрат 3x3, -1 — середины нет.
    /// </summary>
    [DataField]
    public int InnerRadius = -1;

    /// <summary>
    /// Каждое кольцо — отдельный шаг, от середины наружу. Иначе бьётся весь квадрат сразу.
    /// </summary>
    [DataField]
    public bool Expand;
}

/// <summary>
/// Прямые линии из центра. Сам центр тоже бьётся.
/// </summary>
public sealed partial class TileAttackLines : TileAttackShape
{
    /// <summary>
    /// Число тайлов в линии без центрального. Косая линия из того же числа тайлов достаёт дальше.
    /// </summary>
    [DataField(required: true)]
    public int Length;

    /// <summary>
    /// Сколько тайлов прибавляет к длине полная ярость, дробная часть отбрасывается.
    /// </summary>
    [DataField]
    public float LengthPerRage;

    /// <summary>
    /// Направления линий в градусах против часовой стрелки: 0 — восток сетки, 90 — север.
    /// </summary>
    [DataField(required: true)]
    public List<Angle> Angles = new();

    /// <summary>
    /// Отсчитывать направления не от востока, а от направления на цель.
    /// </summary>
    [DataField]
    public bool RelativeToTarget;

    /// <summary>
    /// До какого шага округлять направление на цель, 0 — не округлять.
    /// </summary>
    [DataField]
    public Angle SnapAngle;

    /// <summary>
    /// Линия обрывается перед стеной, окном или закрытой дверью.
    /// </summary>
    [DataField]
    public bool StopAtWalls;

    /// <summary>
    /// Линии растут на тайл за шаг. Иначе бьются целиком сразу.
    /// </summary>
    [DataField]
    public bool Stepped;
}

/// <summary>
/// Случайные тайлы квадрата вокруг центра.
/// </summary>
public sealed partial class TileAttackScatter : TileAttackShape
{
    /// <summary>
    /// Радиус квадрата в тайлах.
    /// </summary>
    [DataField(required: true)]
    public int Radius;

    /// <summary>
    /// Какая доля тайлов квадрата бьётся.
    /// </summary>
    [DataField]
    public float Chance = 0.1f;

    /// <summary>
    /// Сколько тайлов прибавляет каждый противник сверх первого.
    /// </summary>
    [DataField]
    public float TilesPerExtraTarget;

    /// <summary>
    /// Предел числа тайлов.
    /// </summary>
    [DataField]
    public int MaxTiles = 25;
}
