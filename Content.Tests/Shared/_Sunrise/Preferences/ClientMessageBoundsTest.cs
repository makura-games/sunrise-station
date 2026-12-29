using System;
using System.Collections.Generic;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Eui;
using Content.Shared.Preferences;
using Lidgren.Network;
using NUnit.Framework;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Tests.Shared._Sunrise.Preferences;

/// <summary>
/// Крошечный пакет с огромной заявленной длиной должен отклоняться до выделения памяти.
/// </summary>
[TestFixture]
public sealed class ClientMessageBoundsTest
{
    // Прочитать столько строк до отказа тест не успеет, поэтому пропажа проверки сразу заметна.
    private const int HugeLength = 500_000_000;

    [TestCase(HugeLength)]
    [TestCase(-1)]
    [TestCase(int.MaxValue)]
    public void ConstructionFavoritesRejectFakeLength(int length)
    {
        var message = new MsgUpdateConstructionFavorites();

        Assert.Throws<InvalidOperationException>(() =>
            message.ReadFromBuffer(Incoming(buffer => buffer.WriteVariableInt32(length)), null!));
        Assert.That(message.Favorites, Is.Empty);
    }

    [Test]
    public void ConstructionFavoritesRejectTooManyEntries()
    {
        const int count = MsgUpdateConstructionFavorites.MaxFavorites + 1;
        var message = new MsgUpdateConstructionFavorites();

        Assert.Throws<InvalidOperationException>(() => message.ReadFromBuffer(Incoming(buffer =>
        {
            buffer.WriteVariableInt32(count);
            for (var i = 0; i < count; i++)
                buffer.Write(string.Empty);
        }), null!));
        Assert.That(message.Favorites, Is.Empty);
    }

    [Test]
    public void ConstructionFavoritesStillRead()
    {
        var favorites = new List<ProtoId<ConstructionPrototype>> { "Girder", "Table" };
        var message = new MsgUpdateConstructionFavorites();

        message.ReadFromBuffer(Incoming(buffer =>
        {
            buffer.WriteVariableInt32(favorites.Count);
            foreach (var favorite in favorites)
                buffer.Write(favorite.Id);
        }), null!);

        Assert.That(message.Favorites, Is.EqualTo(favorites));
    }

    [TestCase(HugeLength)]
    [TestCase(-1)]
    public void CharacterRejectsFakeLength(int length)
    {
        Assert.Throws<InvalidOperationException>(() => new MsgUpdateCharacter().ReadFromBuffer(Incoming(buffer =>
        {
            buffer.Write(0);
            buffer.WriteVariableInt32(length);
        }), null!));
    }

    [TestCase(HugeLength)]
    [TestCase(-1)]
    public void EuiMessageRejectsFakeLength(int length)
    {
        Assert.Throws<InvalidOperationException>(() => new MsgEuiMessage().ReadFromBuffer(Incoming(buffer =>
        {
            buffer.Write(0u);
            buffer.WriteVariableInt32(length);
        }), null!));
    }

    private static NetIncomingMessage Incoming(Action<NetBuffer> write)
    {
        var source = new NetBuffer();
        write(source);

        // Конструктор закрыт: обычно такие сообщения создаёт только сама сетевая библиотека.
        var message = (NetIncomingMessage) Activator.CreateInstance(typeof(NetIncomingMessage), nonPublic: true)!;
        message.Data = source.Data;
        message.LengthBits = source.LengthBits;
        return message;
    }
}
