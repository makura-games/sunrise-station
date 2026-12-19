using System.IO;
using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Surveys;

/// <summary>
/// Типизированный ответ интерфейса опросов без привязки к тику игрового мира.
/// Группа сохраняет надёжную доставку и порядок ответов, но сообщение не проходит очередь MsgEntity.
/// </summary>
public abstract class SurveyMessage<T> : NetMessage where T : EntityEventArgs
{
    private const int MaxPayload = 4 * 1024 * 1024;

    public override MsgGroups MsgGroup => MsgGroups.EntityEvent;
    public T Data { get; set; } = default!;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        var length = buffer.ReadVariableInt32();
        if (length < 0 || length > MaxPayload || length > buffer.LengthBytes - buffer.PositionInBytes)
            throw new InvalidDataException("Invalid survey message length");

        using var stream = new MemoryStream(buffer.ReadBytes(length));
        serializer.DeserializeDirect(stream, out T? data);
        Data = data ?? throw new InvalidDataException("Missing survey message data");
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        using var stream = new MemoryStream();
        serializer.SerializeDirect(stream, Data);
        if (stream.Length > MaxPayload)
            throw new InvalidDataException("Survey message is too large");

        buffer.WriteVariableInt32((int) stream.Length);
        buffer.Write(stream.ToArray());
    }
}

/// <summary>Каталог доступных опросов.</summary>
public sealed class MsgSurveyCatalog : SurveyMessage<AvailableSurveysEvent> { }

/// <summary>История прохождения или опубликованный отчёт.</summary>
public sealed class MsgSurveyLibrary : SurveyMessage<SurveyLibraryEvent> { }

/// <summary>Состояние петиций после просмотра или изменения.</summary>
public sealed class MsgSurveyPetitions : SurveyMessage<PetitionResponseEvent> { }

/// <summary>Результат отправки ответов.</summary>
public sealed class MsgSurveySubmission : SurveyMessage<SurveySubmissionResultEvent> { }
