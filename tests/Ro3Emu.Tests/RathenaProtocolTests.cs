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

    [Theory]
    [InlineData(0x08C8, 34)]
    [InlineData(0x0977, 14)]
    [InlineData(0x00B0, 8)]
    [InlineData(0x00B1, 8)]
    [InlineData(0x00B3, 3)]
    [InlineData(0x0139, 16)]
    [InlineData(0x013A, 4)]
    [InlineData(0x0148, 8)]
    public void RoPacketTableEmptyKnowsPhase2CombatPacketLengths(ushort opcode, int expectedLength) =>
        Assert.Equal(expectedLength, RoPacketTable.Empty.Length(opcode));

    [Fact]
    public void TryParseActionPacketDecodesCombatAndNonCombatVariantsAndRejectsInvalidBuffers()
    {
        byte[] dual = FakeRathenaServer.BuildCombatAction(2_000_001, 110001001, damage: 40, actionType: 0, div: 1, damage2: 25,
            srcSpeed: 420, dmgSpeed: 360, serverTick: 9999, isSpDamage: false);
        var parsed = RathenaPlayer.TryParseActionPacket(dual);
        Assert.NotNull(parsed);
        Assert.Equal(2_000_001u, parsed.SrcId);
        Assert.Equal(110001001u, parsed.TargetId);
        Assert.Equal(9999u, parsed.ServerTick);
        Assert.Equal(420, parsed.SrcSpeed);
        Assert.Equal(360, parsed.DmgSpeed);
        Assert.Equal(40, parsed.Damage);
        Assert.Equal(25, parsed.Damage2);
        Assert.Equal((short)1, parsed.Div);
        Assert.Equal((byte)0, parsed.ActionType);
        Assert.False(parsed.IsSpDamage);

        byte[] crit = FakeRathenaServer.BuildCombatAction(2_000_001, 110001001, damage: 95, actionType: RathenaEvents.DmgCritical, div: 2);
        var parsedCrit = RathenaPlayer.TryParseActionPacket(crit);
        Assert.NotNull(parsedCrit);
        Assert.Equal(RathenaEvents.DmgCritical, parsedCrit.ActionType);
        Assert.Equal((short)2, parsedCrit.Div);

        Assert.Null(RathenaPlayer.TryParseActionPacket(new byte[33]));
        Assert.Null(RathenaPlayer.TryParseActionPacket(FakeRathenaServer.BuildMonsterHp(110001001, 50, 50)));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(8, true)]
    [InlineData(10, true)]
    [InlineData(11, true)]
    [InlineData(13, true)]
    [InlineData(1, false)]  // DMG_PICKUP_ITEM
    [InlineData(2, false)]  // DMG_SIT_DOWN
    [InlineData(3, false)]  // DMG_STAND_UP
    [InlineData(12, false)] // DMG_TOUCH
    public void IsCombatActionFiltersOutNonCombatActionTypes(byte actionType, bool expected) =>
        Assert.Equal(expected, RathenaEvents.IsCombatAction(actionType));

    [Fact]
    public void TryParseMonsterHpAndParChangeDecodeAndRejectTruncatedBuffers()
    {
        var hp = RathenaPlayer.TryParseMonsterHpPacket(FakeRathenaServer.BuildMonsterHp(110001001, 35, 50));
        Assert.NotNull(hp);
        Assert.Equal(110001001u, hp.Aid);
        Assert.Equal(35, hp.Hp);
        Assert.Equal(50, hp.MaxHp);
        Assert.Null(RathenaPlayer.TryParseMonsterHpPacket(new byte[13]));
        Assert.Null(RathenaPlayer.TryParseMonsterHpPacket(new byte[14])); // wrong opcode 0x0000

        var par = RathenaPlayer.TryParseParChangePacket(FakeRathenaServer.BuildParChange(RathenaEvents.SpHp, 1800));
        Assert.NotNull(par);
        Assert.Equal(RathenaEvents.SpHp, par.VarId);
        Assert.Equal(1800, par.Value);
        Assert.Null(RathenaPlayer.TryParseParChangePacket(new byte[7]));
        Assert.Null(RathenaPlayer.TryParseParChangePacket(new byte[8])); // wrong opcode 0x0000
    }

    [Theory]
    [InlineData(true, 10, 4, true)]  // stop never forwarded while attacking
    [InlineData(false, 0, 4, true)]  // inside attack chase radius
    [InlineData(false, 4, 4, true)]  // on boundary of chase radius
    [InlineData(false, 5, 4, false)] // deliberate walk away cancels attack
    public void ShouldSuppressWalkForAttackHoldsStopsAndNearbyStepsOnly(bool stop, int cellsToTarget, int radius, bool suppressed) =>
        Assert.Equal(suppressed, RathenaPlayer.ShouldSuppressWalkForAttack(stop, cellsToTarget, radius));

    [Fact]
    public void ChatReplyPacketsCarryRathenaAnswersAndRefuseOthers()
    {
        byte[] text = System.Text.Encoding.Latin1.GetBytes("Stats reset.");
        var plain = Pkt.Make(4 + text.Length + 1, 0x008E);
        Pkt.W16(plain, 2, (ushort)plain.Length);
        text.CopyTo(plain, 4);
        Assert.Equal("Stats reset.", RathenaPlayer.TryParseChatReplyPacket(plain)?.Text);

        var colored = Pkt.Make(12 + text.Length + 1, 0x02C1);
        Pkt.W16(colored, 2, (ushort)colored.Length);
        text.CopyTo(colored, 12);
        Assert.Equal("Stats reset.", RathenaPlayer.TryParseChatReplyPacket(colored)?.Text);

        Assert.Null(RathenaPlayer.TryParseChatReplyPacket(Pkt.Make(5, 0x008E))); // empty line
        Assert.Null(RathenaPlayer.TryParseChatReplyPacket(Pkt.Make(8, 0x00B0)));
    }
}
