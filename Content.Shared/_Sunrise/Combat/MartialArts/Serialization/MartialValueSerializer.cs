using System.Globalization;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Shared._Sunrise.Combat.MartialArts.Serialization;

[TypeSerializer]
public sealed class MartialValueSerializer : ITypeReader<MartialValue, ValueDataNode>
{
    public ValidationNode Validate(ISerializationManager manager, ValueDataNode node,
        IDependencyCollection dependencies, ISerializationContext? context = null)
        => Parse(node) != null ? new ValidatedValueNode(node) : new ErrorNode(node, "Invalid MartialValue");

    public MartialValue Read(ISerializationManager manager, ValueDataNode node, IDependencyCollection dependencies,
        SerializationHookContext hookCtx, ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<MartialValue>? instanceProvider = null)
        => Parse(node) ?? throw new ArgumentException($"Invalid MartialValue '{node.Value}'", nameof(node));

    private static MartialValue? Parse(ValueDataNode node)
        => float.TryParse(node.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number)
            ? new MartialValue { Constant = number }
            : null;
}
