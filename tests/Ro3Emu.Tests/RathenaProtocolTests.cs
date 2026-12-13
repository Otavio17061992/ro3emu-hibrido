using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Ro3Emu.Server.Rathena;
using Ro3Emu.Tests.Fixtures;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class RathenaProtocolTests
{
    [Fact]
    public async Task RoConnectionThrowsEndOfStreamImmediatelyWhenPeerClosesSocket()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var acceptTask = listener.AcceptTcpClientAsync();
        using var conn = await RoConnection.ConnectAsync("127.0.0.1", port, RoPacketTable.Empty);
        using (var peer = await acceptTask)
        {
            peer.Client.Shutdown(SocketShutdown.Both);
        }

        await Assert.ThrowsAsync<EndOfStreamException>(() => conn.ReadPacketAsync(timeoutMs: 5000));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task RoConnectionThrowsInvalidDataOnVariableLengthUnderFour(ushort badLen)
    {
        byte[] payload = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(0, 2), 0x09FF);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(2, 2), badLen);

        using var ms = new MemoryStream(payload);
        using var conn = new RoConnection(ms, RoPacketTable.Empty);

        await Assert.ThrowsAsync<InvalidDataException>(() => conn.ReadPacketAsync(timeoutMs: 2000));
    }

    [Fact]
    public async Task RoConnectionThrowsInvalidDataOnUnknownPacketId()
    {
        byte[] payload = [0xFE, 0x0E, 0x01, 0x02, 0x03, 0x04]; // 0x0EFE not in table
        using var ms = new MemoryStream(payload);
        using var conn = new RoConnection(ms, RoPacketTable.Empty);

        await Assert.ThrowsAsync<InvalidDataException>(() => conn.ReadPacketAsync(timeoutMs: 2000));
    }

    [Fact]
    public async Task RoConnectionReassemblesPacketsSplitAcrossOneByteWrites()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        byte[] p1 = FakeRathenaServer.BuildUnitVanish(aid: 110013318, vanishType: 1);
        byte[] p2 = FakeRathenaServer.BuildStopMove(aid: 110013318, x: 145, y: 180);

        var writerTask = Task.Run(async () =>
        {
            using var peer = await listener.AcceptTcpClientAsync();
            peer.NoDelay = true;
            using var s = peer.GetStream();
            foreach (byte b in p1.Concat(p2))
            {
                await s.WriteAsync(new[] { b });
                await s.FlushAsync();
            }
        });

        using var conn = await RoConnection.ConnectAsync("127.0.0.1", port, RoPacketTable.Empty);
        var r1 = await conn.ReadPacketAsync(timeoutMs: 5000);
        var r2 = await conn.ReadPacketAsync(timeoutMs: 5000);
        await writerTask;

        Assert.NotNull(r1);
        Assert.Equal((ushort)0x0080, r1.Value.Id);
        Assert.Equal(p1, r1.Value.Data);

        Assert.NotNull(r2);
        Assert.Equal((ushort)0x0088, r2.Value.Id);
        Assert.Equal(p2, r2.Value.Data);
    }

    [Fact]
    public void RoPacketTableInstancesStayCompletelyIsolated()
    {
        var tableA = new RoPacketTable(new Dictionary<ushort, int> { [0x0E01] = 12 });
        var tableB = new RoPacketTable(new Dictionary<ushort, int> { [0x0E01] = 28, [0x0E02] = -1 });

        Assert.Equal(12, tableA.Length(0x0E01));
        Assert.Equal(0, tableA.Length(0x0E02));
        Assert.Equal(28, tableB.Length(0x0E01));
        Assert.Equal(-1, tableB.Length(0x0E02));
        Assert.Equal(0, RoPacketTable.Empty.Length(0x0E01));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Poring")]
    [InlineData("Fabre")]
    [InlineData("TwentyFourCharMobName123")]
    public void TryParseUnitPacketDecodes09FE09FF09FDWithShortEmptyAndFullNames(string name)
    {
        byte[] spawn = FakeRathenaServer.BuildSpawnUnit(110000101, RathenaUnitKind.Mob, 1002, 120, 140, 4, name, 400, 1, 50, 55, false);
        var uSpawn = RathenaPlayer.TryParseUnitPacket(0x09FE, spawn);
        Assert.NotNull(uSpawn);
        Assert.Equal(110000101u, uSpawn.Aid);
        Assert.Equal(RathenaUnitKind.Mob, uSpawn.Kind);
        Assert.Equal(1002, uSpawn.Job);
        Assert.Equal(120, uSpawn.X);
        Assert.Equal(140, uSpawn.Y);
        Assert.Equal(4, uSpawn.Dir);
        Assert.Equal(400, uSpawn.Speed);
        Assert.Equal(1, uSpawn.Level);
        Assert.Equal(50, uSpawn.Hp);
        Assert.Equal(55, uSpawn.MaxHp);
        Assert.Equal(name, uSpawn.Name);
        Assert.False(uSpawn.IsWalking);

        byte[] idle = FakeRathenaServer.BuildIdleUnit(110000102, RathenaUnitKind.Npc, 112, 152, 188, 2, name, 200, 1, -1, -1, false, state: 0);
        var uIdle = RathenaPlayer.TryParseUnitPacket(0x09FF, idle);
        Assert.NotNull(uIdle);
        Assert.Equal(110000102u, uIdle.Aid);
        Assert.Equal(RathenaUnitKind.Npc, uIdle.Kind);
        Assert.Equal(112, uIdle.Job);
        Assert.Equal(152, uIdle.X);
        Assert.Equal(188, uIdle.Y);
        Assert.Equal(2, uIdle.Dir);
        Assert.Equal(-1, uIdle.Hp);
        Assert.Equal(-1, uIdle.MaxHp);
        Assert.Equal(name, uIdle.Name);
        Assert.False(uIdle.Dead);

        byte[] walk = FakeRathenaServer.BuildWalkingUnit(110000103, RathenaUnitKind.Mob, 1063, 130, 150, 136, 155, name, 250, 3, 60, 60, true);
        var uWalk = RathenaPlayer.TryParseUnitPacket(0x09FD, walk);
        Assert.NotNull(uWalk);
        Assert.Equal(110000103u, uWalk.Aid);
        Assert.Equal(1063, uWalk.Job);
        Assert.Equal(130, uWalk.X);
        Assert.Equal(150, uWalk.Y);
        Assert.Equal(136, uWalk.ToX);
        Assert.Equal(155, uWalk.ToY);
        Assert.True(uWalk.IsWalking);
        Assert.True(uWalk.IsBoss);
        Assert.Equal(60, uWalk.Hp);
        Assert.Equal(60, uWalk.MaxHp);
        Assert.Equal(name, uWalk.Name);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(110013318u)]
    [InlineData(uint.MaxValue)]
    public void HybridUidIsBelowDoublePrecisionLimitRoundTripsAidAndIsDisjoint(uint aid)
    {
        long uid = HybridUid.FromAid(aid);
        Assert.True(uid > 0 && uid < (1L << 53), $"Hybrid UID {uid:X} must stay strictly below 2^53");
        Assert.True(HybridUid.IsHybrid(uid));
        Assert.Equal(aid, HybridUid.ToAid(uid));

        // Verify zero overlap with all native RO3 UID prefixes (1L << 40 .. 1L << 52)
        for (int bit = 40; bit <= 52; bit++)
        {
            long nativeUid = (1L << bit) | 42L;
            Assert.False(HybridUid.IsHybrid(nativeUid), $"Bit {bit} collided with HybridUid");
        }
        Assert.False(HybridUid.IsHybrid(((1L << 46) | (1L << 45)) | 42L)); // Rift
    }

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(2, 270f)]
    [InlineData(4, 180f)]
    [InlineData(6, 90f)]
    public void Ro1DirToRo3FaceConvertsCounterClockwiseToClockwiseDegrees(int ro1Dir, float expectedFace) =>
        Assert.Equal(expectedFace, HybridUid.Ro1DirToRo3Face(ro1Dir));
}
