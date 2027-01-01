using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Shared._Sunrise.Combat.MartialArts.Serialization;

[TypeSerializer]
public sealed class MartialStepSerializer : ITypeReader<MartialStep, ValueDataNode>
{
    public ValidationNode Validate(ISerializationManager manager, ValueDataNode node,
        IDependencyCollection dependencies, ISerializationContext? context = null)
        => Parse(node) != null ? new ValidatedValueNode(node) : new ErrorNode(node, "Invalid MartialStep");

    public MartialStep Read(ISerializationManager manager, ValueDataNode node, IDependencyCollection dependencies,
        SerializationHookContext hookCtx, ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<MartialStep>? instanceProvider = null)
        => Parse(node) ?? throw new ArgumentException($"Invalid MartialStep '{node.Value}'", nameof(node));

    private static MartialStep? Parse(ValueDataNode node)
        => Enum.TryParse<MartialInput>(node.Value, out var input) && Enum.IsDefined(input)
            ? new MartialStep { Kind = input }
            : null;
}
