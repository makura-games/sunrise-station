using System.IO;
using System.Text;
using Content.Client._Sunrise;
using Content.Shared._Sunrise.NetTextures;
using NUnit.Framework;

namespace Content.Tests._Sunrise.NetTextures;

[TestFixture]
public sealed class NetTexturesDiskCacheTest
{
    [Test]
    public void Sha256MatchesStandardVectors()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                NetTextureHash.ComputeHex([]),
                Is.EqualTo("E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855"));

            Assert.That(
                NetTextureHash.ComputeHex("abc"u8),
                Is.EqualTo("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD"));

            Assert.That(
                NetTextureHash.ComputeHex("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq"u8),
                Is.EqualTo("248D6A61D20638B8E5C026930C3E6039A33CE45964FF2167F6ECEDD419DB06C1"));
        });
    }

    [Test]
    public void Sha256StreamMatchesSpanAcrossMultipleChunks()
    {
        var payload = new byte[40 * 1024 + 37];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte) ((i * 31 + 17) & 0xFF);
        }

        using var stream = new MemoryStream(payload, writable: false);
        var streamHex = NetTextureHash.ComputeHex(stream);
        var spanHex = NetTextureHash.ComputeHex(payload);

        Assert.Multiple(() =>
        {
            Assert.That(streamHex, Is.EqualTo(spanHex));
            Assert.That(NetTextureHash.IsValidHex(streamHex), Is.True);
            Assert.That(NetTextureHash.IsValidHex(streamHex.ToLowerInvariant()), Is.False);
            Assert.That(NetTextureHash.IsValidHex("ABC"), Is.False);
        });
    }

    [Test]
    public void IsLobbyResourceKeyClassifiesLobbyAndInGamePaths()
    {
        Assert.Multiple(() =>
        {
            Assert.That(NetTexturesManager.IsLobbyResourceKey("/NetTextures/Lobby/Animations/world_map.rsi"), Is.True);
            Assert.That(NetTexturesManager.IsLobbyResourceKey("/NetTextures/_Scp/Lobby/Animations/pc.rsi"), Is.True);
            Assert.That(NetTexturesManager.IsLobbyResourceKey("/NetTextures/Lobby/Arts/art.png"), Is.True);
            Assert.That(NetTexturesManager.IsLobbyResourceKey("/NetTextures/Parallaxes/layer1.png"), Is.False);
            Assert.That(NetTexturesManager.IsLobbyResourceKey("/NetTextures/Messenger/photo_42.png"), Is.False);
            Assert.That(NetTexturesManager.IsLobbyResourceKey("/NetTextures/Logo/logo.png"), Is.False);
        });
    }
}
