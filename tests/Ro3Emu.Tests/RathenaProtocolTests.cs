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

    [Fact]
    public void TryParseSkillDamagePacketReadsASkillHitAsAnAction()
    {
        var hit = RathenaPlayer.TryParseSkillDamagePacket(FakeRathenaServer.BuildSkillDamage(653, 110001001, 2_000_001, damage: 1234,
            level: 5, count: 3, action: 8, attackMt: 300, attackedMt: 250));
        Assert.NotNull(hit);
        Assert.Equal((ushort)653, hit.SkillId);
        Assert.Equal(110001001u, hit.SrcId);
        Assert.Equal(2_000_001u, hit.TargetId);
        Assert.Equal(300, hit.SrcSpeed);
        Assert.Equal(250, hit.DmgSpeed);
        Assert.Equal(1234, hit.Damage);
        Assert.Equal((short)3, hit.Div);
        Assert.Equal((byte)8, hit.ActionType);
        Assert.Null(RathenaPlayer.TryParseSkillDamagePacket(new byte[32]));
        Assert.Null(RathenaPlayer.TryParseSkillDamagePacket(FakeRathenaServer.BuildCombatAction(1, 2, 3)));
    }

    [Theory]
    [InlineData(0x01DE, 33)]
    [InlineData(0x0A41, 18)] // ZC_SKILL_SCALE: a mob's ground skill cast broke the link before
    [InlineData(0x0AE4, 89)]
    [InlineData(0x0AE5, -1)]
    [InlineData(0x0A82, 46)]
    [InlineData(0x0A83, 46)]
    public void EnumHeaderPacketsHaveTheirLengthsWithoutTheGeneratedTable(int id, int length) =>
        Assert.Equal(length, RoPacketTable.Empty.Length((ushort)id));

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

    [Theory]
    [InlineData(0x00BD, 44)]
    [InlineData(0x00BE, 5)]
    [InlineData(0x00BC, 6)]
    [InlineData(0x0141, 14)]
    [InlineData(0x0ACB, 12)]
    [InlineData(0x019B, 10)]
    [InlineData(0x008E, -1)]
    [InlineData(0x02C1, -1)]
    public void RoPacketTableEmptyKnowsPhase3ProgressionPacketLengths(ushort opcode, int expectedLength) =>
        Assert.Equal(expectedLength, RoPacketTable.Empty.Length(opcode));

    [Fact]
    public void TryParseFullStatusPacketDecodes44ByteStatusAndRejectsInvalidBuffers()
    {
        byte[] frame = FakeRathenaServer.BuildFullStatus(
            statusPoints: 48,
            str: 12, neededStr: 3, agi: 15, neededAgi: 3, vit: 8, neededVit: 2,
            @int: 9, neededInt: 2, dex: 21, neededDex: 4, luk: 5, neededLuk: 2,
            atk1: 28, atk2: 14, matk1: 22, matk2: 11, def1: 7, def2: 9,
            mdef1: 4, mdef2: 6, hit: 31, flee1: 27, flee2: 3, crit: 5, aspd: 647);

        var parsed = RathenaPlayer.TryParseFullStatusPacket(frame);
        Assert.NotNull(parsed);
        Assert.Equal((ushort)48, parsed.StatusPoints);
        Assert.Equal((byte)12, parsed.Str);
        Assert.Equal((byte)3, parsed.NeededStr);
        Assert.Equal((byte)15, parsed.Agi);
        Assert.Equal((byte)3, parsed.NeededAgi);
        Assert.Equal((byte)8, parsed.Vit);
        Assert.Equal((byte)2, parsed.NeededVit);
        Assert.Equal((byte)9, parsed.Int);
        Assert.Equal((byte)2, parsed.NeededInt);
        Assert.Equal((byte)21, parsed.Dex);
        Assert.Equal((byte)4, parsed.NeededDex);
        Assert.Equal((byte)5, parsed.Luk);
        Assert.Equal((byte)2, parsed.NeededLuk);
        Assert.Equal((short)28, parsed.Atk1);
        Assert.Equal((short)14, parsed.Atk2);
        Assert.Equal((short)22, parsed.Matk1);
        Assert.Equal((short)11, parsed.Matk2);
        Assert.Equal((short)7, parsed.Def1);
        Assert.Equal((short)9, parsed.Def2);
        Assert.Equal((short)4, parsed.Mdef1);
        Assert.Equal((short)6, parsed.Mdef2);
        Assert.Equal((short)31, parsed.Hit);
        Assert.Equal((short)27, parsed.Flee1);
        Assert.Equal((short)3, parsed.Flee2);
        Assert.Equal((short)5, parsed.Crit);
        Assert.Equal((short)647, parsed.Aspd);

        Assert.Null(RathenaPlayer.TryParseFullStatusPacket(new byte[43]));
        Assert.Null(RathenaPlayer.TryParseFullStatusPacket(new byte[44])); // wrong opcode 0x0000
    }

    [Fact]
    public void TryParseCoupleStatusPacketDecodes4ByteStatusTypeAndBonus()
    {
        var parsed = RathenaPlayer.TryParseCoupleStatusPacket(FakeRathenaServer.BuildCoupleStatus(RathenaEvents.SpStr, 25, 4));
        Assert.NotNull(parsed);
        Assert.Equal((uint)RathenaEvents.SpStr, parsed.StatusType);
        Assert.Equal(25, parsed.BaseValue);
        Assert.Equal(4, parsed.BonusValue);

        // Live PACKETVER 20200401 layout: uint32 statusType at 2, int32 base at 6, int32 bonus at 10
        byte[] live = [0x41, 0x01, 0x0D, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00];
        var liveParsed = RathenaPlayer.TryParseCoupleStatusPacket(live);
        Assert.NotNull(liveParsed);
        Assert.Equal((uint)RathenaEvents.SpStr, liveParsed.StatusType);
        Assert.Equal(1, liveParsed.BaseValue);
        Assert.Equal(3, liveParsed.BonusValue);

        Assert.Null(RathenaPlayer.TryParseCoupleStatusPacket(new byte[13]));
        Assert.Null(RathenaPlayer.TryParseCoupleStatusPacket(new byte[14])); // wrong opcode
    }

    [Fact]
    public void TryParseUpgradeCostAckLongExpAndUnitEffectDecodeAndRejectInvalidBuffers()
    {
        var cost = RathenaPlayer.TryParseStatusUpgradeCostPacket(FakeRathenaServer.BuildStatusUpgradeCost(RathenaEvents.SpUStr, 5));
        Assert.NotNull(cost);
        Assert.Equal(RathenaEvents.SpUStr, cost.StatusId);
        Assert.Equal((byte)5, cost.NeededPoints);
        Assert.Null(RathenaPlayer.TryParseStatusUpgradeCostPacket(new byte[4]));
        Assert.Null(RathenaPlayer.TryParseStatusUpgradeCostPacket(new byte[5]));

        var ackOk = RathenaPlayer.TryParseStatusChangeAckPacket(FakeRathenaServer.BuildStatusChangeAck(RathenaEvents.SpAgi, true, 12));
        Assert.NotNull(ackOk);
        Assert.Equal(RathenaEvents.SpAgi, ackOk.StatusId);
        Assert.True(ackOk.Ok);
        Assert.Equal((byte)12, ackOk.Value);

        var ackFail = RathenaPlayer.TryParseStatusChangeAckPacket(FakeRathenaServer.BuildStatusChangeAck(RathenaEvents.SpStr, false, 30));
        Assert.NotNull(ackFail);
        Assert.False(ackFail.Ok);
        Assert.Equal((byte)30, ackFail.Value);
        Assert.Null(RathenaPlayer.TryParseStatusChangeAckPacket(new byte[5]));
        Assert.Null(RathenaPlayer.TryParseStatusChangeAckPacket(new byte[6]));

        var longPar = RathenaPlayer.TryParseLongParChangePacket(FakeRathenaServer.BuildLongParChange(RathenaEvents.SpBaseExp, 123_456));
        Assert.NotNull(longPar);
        Assert.Equal(RathenaEvents.SpBaseExp, longPar.VarId);
        Assert.Equal(123_456L, longPar.Value);
        Assert.Null(RathenaPlayer.TryParseLongParChangePacket(new byte[7]));
        Assert.Null(RathenaPlayer.TryParseLongParChangePacket(new byte[8]));

        var longLong = RathenaPlayer.TryParseLongLongParChangePacket(FakeRathenaServer.BuildLongLongParChange(RathenaEvents.SpBaseExp, 5_000_000_000L));
        Assert.NotNull(longLong);
        Assert.Equal(RathenaEvents.SpBaseExp, longLong.VarId);
        Assert.Equal(5_000_000_000L, longLong.Value);
        Assert.Null(RathenaPlayer.TryParseLongLongParChangePacket(new byte[11]));
        Assert.Null(RathenaPlayer.TryParseLongLongParChangePacket(new byte[12]));

        var fx = RathenaPlayer.TryParseUnitEffectPacket(FakeRathenaServer.BuildUnitEffect(2_000_001, RathenaEvents.EffectBaseLevelUp));
        Assert.NotNull(fx);
        Assert.Equal(2_000_001u, fx.Aid);
        Assert.Equal(RathenaEvents.EffectBaseLevelUp, fx.EffectId);
        Assert.Null(RathenaPlayer.TryParseUnitEffectPacket(new byte[9]));
        Assert.Null(RathenaPlayer.TryParseUnitEffectPacket(new byte[10]));
    }

    /// <summary>clif.cpp clif_status_change_sub: 0x0983 efst 2, aid 4, state 8, total 9, remain 13, val1 17; 0x0196 ends.</summary>
    [Fact]
    public void StatusIconAndSpriteChangePacketsParse()
    {
        var on = new byte[29];
        BinaryPrimitives.WriteUInt16LittleEndian(on, 0x0983);
        BinaryPrimitives.WriteUInt16LittleEndian(on.AsSpan(2), 10); // EFST_BLESSING
        BinaryPrimitives.WriteUInt32LittleEndian(on.AsSpan(4), 2_000_001);
        on[8] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(on.AsSpan(9), 600_000);
        BinaryPrimitives.WriteInt32LittleEndian(on.AsSpan(13), 599_000);
        BinaryPrimitives.WriteInt32LittleEndian(on.AsSpan(17), 10);
        var icon = RathenaPlayer.TryParseStatusIconPacket(on);
        Assert.Equal(new StatusIconEvent(10, 2_000_001, true, 599_000, 10), icon);
        Assert.Null(RathenaPlayer.TryParseStatusIconPacket(on[..28]));

        var off = new byte[9];
        BinaryPrimitives.WriteUInt16LittleEndian(off, 0x0196);
        BinaryPrimitives.WriteUInt16LittleEndian(off.AsSpan(2), 12); // EFST_INC_AGI
        BinaryPrimitives.WriteUInt32LittleEndian(off.AsSpan(4), 2_000_001);
        Assert.Equal(new StatusIconEvent(12, 2_000_001, false, 0, 0), RathenaPlayer.TryParseStatusIconPacket(off));

        var look = new byte[15];
        BinaryPrimitives.WriteUInt16LittleEndian(look, 0x01D7);
        BinaryPrimitives.WriteUInt32LittleEndian(look.AsSpan(2), 2_000_001);
        look[6] = RathenaEvents.LookHair;
        BinaryPrimitives.WriteInt32LittleEndian(look.AsSpan(7), 7);
        Assert.Equal(new SpriteChangedEvent(2_000_001, RathenaEvents.LookHair, 7, 0), RathenaPlayer.TryParseSpriteChangePacket(look));
        Assert.Null(RathenaPlayer.TryParseSpriteChangePacket(look[..14]));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(10, 2)]
    [InlineData(11, 3)]
    [InlineData(20, 3)]
    [InlineData(21, 4)]
    [InlineData(30, 4)]
    [InlineData(31, 5)]
    [InlineData(80, 9)]
    [InlineData(81, 10)]
    [InlineData(90, 10)]
    [InlineData(91, 11)]
    [InlineData(98, 11)]
    [InlineData(99, 0)]
    public void Ro1StatRulesStepCostMatchesPreRenewalTiers(int current, int expectedCost) =>
        Assert.Equal(expectedCost, Ro1StatRules.StepCost(current));

    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(10, 5, 0)]
    [InlineData(10, 12, 5)]   // 2 + 3
    [InlineData(30, 35, 24)]  // 4 + 5 + 5 + 5 + 5 (vs RO3 flat 4 * 5 = 20)
    [InlineData(98, 99, 11)]
    public void Ro1StatRulesRaiseCostSumsAcrossTierBoundaries(int from, int to, int expected) =>
        Assert.Equal(expected, Ro1StatRules.RaiseCost(from, to));

    [Fact]
    public void Ro1StatRulesTotalSpentScaleExpAndAmotionWorkAcrossEdges()
    {
        Assert.Equal(0, Ro1StatRules.TotalSpent([1, 1, 1, 1, 1, 1]));
        Assert.Equal(20, Ro1StatRules.TotalSpent([11, 1, 1, 1, 1, 1]));
        Assert.Equal(23, Ro1StatRules.TotalSpent([12, 1, 1, 1, 1, 1]));

        Assert.Equal(0L, Ro1StatRules.ScaleExp(0, 100, 14));
        Assert.Equal(1L, Ro1StatRules.ScaleExp(1, 10_000, 6));
        Assert.Equal(7L, Ro1StatRules.ScaleExp(50, 100, 14));
        Assert.Equal(12L, Ro1StatRules.ScaleExp(5_000_000_000L, 10_000_000_000L, 25));
        Assert.Equal(42L, Ro1StatRules.ScaleExp(42, 0, 14));
        Assert.Equal(42L, Ro1StatRules.ScaleExp(42, 100, 0));
        Assert.Equal(14L, Ro1StatRules.ScaleExp(150, 100, 14));

        Assert.Equal(135, Ro1StatRules.AmotionToAspd(647));
        Assert.Equal(190, Ro1StatRules.AmotionToAspd(100));
        Assert.Equal(1, Ro1StatRules.AmotionToAspd(2500));
    }

    [Theory]
    [InlineData(0x0ADD, 24)]
    [InlineData(0x00A1, 6)]
    [InlineData(0x0B08, -1)]
    [InlineData(0x0B09, -1)]
    [InlineData(0x0B0A, -1)]
    [InlineData(0x0B0B, 4)]
    [InlineData(0x0A37, 69)]
    [InlineData(0x07FA, 8)]
    [InlineData(0x00AF, 6)]
    [InlineData(0x01C8, 15)]
    [InlineData(0x0999, 11)]
    [InlineData(0x099A, 9)]
    public void RoPacketTableEmptyKnowsPhase4ItemPacketLengths(ushort opcode, int expectedLength) =>
        Assert.Equal(expectedLength, RoPacketTable.Empty.Length(opcode));

    [Fact]
    public void RoPacketTableManualOverridesStale01C8LengthFromGeneratedTable()
    {
        var table = new RoPacketTable(new Dictionary<ushort, int> { [0x01C8] = 13 });
        Assert.Equal(15, table.Length(0x01C8));

        string file = Path.Combine(Path.GetTempPath(), $"ro3emu-pkt-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(file, "0x01C8 13\n0x0E05 9\n");
            var loaded = RoPacketTable.Load(file);
            Assert.Equal(15, loaded.Length(0x01C8));
            Assert.Equal(9, loaded.Length(0x0E05));
        }
        finally
        {
            if (File.Exists(file)) File.Delete(file);
        }
    }

    [Fact]
    public void TryParseFloorItemAndDisappearPacketsDecodeAndRejectInvalidBuffers()
    {
        byte[] drop = FakeRathenaServer.BuildFloorItem(
            itemAid: 500_123, itemId: 909, x: 142, y: 185, count: 3, viewType: RathenaEvents.ItEtc,
            identified: true, subX: 9, subY: 3);
        var parsed = RathenaPlayer.TryParseFloorItemPacket(drop, "prt_fild08");
        Assert.NotNull(parsed);
        Assert.Equal("prt_fild08", parsed.Map);
        Assert.Equal(500_123u, parsed.ItemAid);
        Assert.Equal(909u, parsed.ItemId);
        Assert.Equal((ushort)RathenaEvents.ItEtc, parsed.ViewType);
        Assert.True(parsed.Identified);
        Assert.Equal((short)142, parsed.X);
        Assert.Equal((short)185, parsed.Y);
        Assert.Equal((byte)9, parsed.SubX);
        Assert.Equal((byte)3, parsed.SubY);
        Assert.Equal((short)3, parsed.Count);

        Assert.Null(RathenaPlayer.TryParseFloorItemPacket(new byte[23], "prt_fild08"));
        Assert.Null(RathenaPlayer.TryParseFloorItemPacket(new byte[24], "prt_fild08"));

        var gone = RathenaPlayer.TryParseFloorItemDisappearPacket(FakeRathenaServer.BuildFloorItemDisappear(500_123));
        Assert.NotNull(gone);
        Assert.Equal(500_123u, gone.ItemAid);
        Assert.Null(RathenaPlayer.TryParseFloorItemDisappearPacket(new byte[5]));
        Assert.Null(RathenaPlayer.TryParseFloorItemDisappearPacket(new byte[6]));
    }

    [Fact]
    public void TryParseInventoryListPacketsDecodeStartNormalEquipEndAndIgnorePartialTrailingEntries()
    {
        var start = RathenaPlayer.TryParseInventoryStartPacket(FakeRathenaServer.BuildInventoryStart(2, "Storage"));
        Assert.NotNull(start);
        Assert.Equal((byte)2, start.InvType);
        Assert.Null(RathenaPlayer.TryParseInventoryStartPacket(new byte[4]));
        Assert.Null(RathenaPlayer.TryParseInventoryStartPacket(new byte[5]));

        RathenaNormalItem[] normals =
        [
            new(Index: 2, ItemId: 501, ItemType: RathenaEvents.ItHealing, Count: 15, WearState: 0, Identified: true),
            new(Index: 3, ItemId: 909, ItemType: RathenaEvents.ItEtc, Count: 4, WearState: 0, Identified: false),
        ];
        byte[] normalBuf = FakeRathenaServer.BuildInventoryNormalList(RathenaEvents.InvTypeInventory, normals);
        var parsedNormal = RathenaPlayer.TryParseInventoryNormalListPacket(normalBuf);
        Assert.NotNull(parsedNormal);
        Assert.Equal(RathenaEvents.InvTypeInventory, parsedNormal.InvType);
        Assert.Equal(2, parsedNormal.Items.Count);
        Assert.Equal(normals[0], parsedNormal.Items[0]);
        Assert.Equal(normals[1], parsedNormal.Items[1]);

        // Trailing partial entry beyond complete 34-byte strides is ignored cleanly
        byte[] normalWithTrail = [.. normalBuf, .. new byte[10]];
        Pkt.W16(normalWithTrail, 2, (ushort)normalWithTrail.Length);
        var parsedNormalTrail = RathenaPlayer.TryParseInventoryNormalListPacket(normalWithTrail);
        Assert.NotNull(parsedNormalTrail);
        Assert.Equal(2, parsedNormalTrail.Items.Count);
        Assert.Null(RathenaPlayer.TryParseInventoryNormalListPacket(new byte[4]));
        Assert.Null(RathenaPlayer.TryParseInventoryNormalListPacket(new byte[5]));

        RathenaEquipItem[] equips =
        [
            new(Index: 4, ItemId: 1201, ItemType: RathenaEvents.ItWeapon, Location: 0x02, WearState: 0x02, Refine: 7, Identified: true, Damaged: false),
            new(Index: 5, ItemId: 2301, ItemType: RathenaEvents.ItArmor, Location: 0x10, WearState: 0, Refine: 0, Identified: false, Damaged: true),
        ];
        byte[] equipBuf = FakeRathenaServer.BuildInventoryEquipList(RathenaEvents.InvTypeInventory, equips);
        var parsedEquip = RathenaPlayer.TryParseInventoryEquipListPacket(equipBuf);
        Assert.NotNull(parsedEquip);
        Assert.Equal(RathenaEvents.InvTypeInventory, parsedEquip.InvType);
        Assert.Equal(2, parsedEquip.Items.Count);
        Assert.Equal(equips[0], parsedEquip.Items[0]);
        Assert.Equal(equips[1], parsedEquip.Items[1]);

        byte[] equipWithTrail = [.. equipBuf, .. new byte[15]];
        Pkt.W16(equipWithTrail, 2, (ushort)equipWithTrail.Length);
        var parsedEquipTrail = RathenaPlayer.TryParseInventoryEquipListPacket(equipWithTrail);
        Assert.NotNull(parsedEquipTrail);
        Assert.Equal(2, parsedEquipTrail.Items.Count);
        Assert.Null(RathenaPlayer.TryParseInventoryEquipListPacket(new byte[4]));
        Assert.Null(RathenaPlayer.TryParseInventoryEquipListPacket(new byte[5]));

        var end = RathenaPlayer.TryParseInventoryEndPacket(FakeRathenaServer.BuildInventoryEnd(RathenaEvents.InvTypeInventory, flag: 1));
        Assert.NotNull(end);
        Assert.Equal(RathenaEvents.InvTypeInventory, end.InvType);
        Assert.Equal((byte)1, end.Flag);
        Assert.Null(RathenaPlayer.TryParseInventoryEndPacket(new byte[3]));
        Assert.Null(RathenaPlayer.TryParseInventoryEndPacket(new byte[4]));
    }

    [Fact]
    public void TryParseItemDeltaAndUseAckPacketsDecodeAndRejectInvalidBuffers()
    {
        var added = RathenaPlayer.TryParseItemPickupAckPacket(FakeRathenaServer.BuildItemPickupAck(
            index: 6, count: 2, itemId: 909, itemType: RathenaEvents.ItEtc, location: 0, refine: 0, result: 0, identified: true, damaged: false));
        Assert.NotNull(added);
        Assert.Equal((ushort)6, added.Index);
        Assert.Equal((ushort)2, added.Count);
        Assert.Equal(909u, added.ItemId);
        Assert.Equal(RathenaEvents.ItEtc, added.ItemType);
        Assert.Equal((byte)0, added.Result);
        Assert.True(added.Identified);
        Assert.False(added.Damaged);
        Assert.Null(RathenaPlayer.TryParseItemPickupAckPacket(new byte[68]));
        Assert.Null(RathenaPlayer.TryParseItemPickupAckPacket(new byte[69]));

        var deleted = RathenaPlayer.TryParseItemDeletePacket(FakeRathenaServer.BuildItemDelete(deleteType: 1, index: 6, count: 2));
        Assert.NotNull(deleted);
        Assert.Equal((ushort)6, deleted.Index);
        Assert.Equal((short)2, deleted.Count);
        Assert.Equal((short)1, deleted.DeleteType);
        Assert.Null(RathenaPlayer.TryParseItemDeletePacket(new byte[7]));
        Assert.Null(RathenaPlayer.TryParseItemDeletePacket(new byte[8]));

        var thrown = RathenaPlayer.TryParseItemThrowAckPacket(FakeRathenaServer.BuildItemThrowAck(index: 6, count: 1));
        Assert.NotNull(thrown);
        Assert.Equal((ushort)6, thrown.Index);
        Assert.Equal((short)1, thrown.Count);
        Assert.Equal((short)-1, thrown.DeleteType);
        Assert.Null(RathenaPlayer.TryParseItemThrowAckPacket(new byte[5]));
        Assert.Null(RathenaPlayer.TryParseItemThrowAckPacket(new byte[6]));

        var usedOk = RathenaPlayer.TryParseUseItemAckPacket(FakeRathenaServer.BuildUseItemAck(
            index: 2, itemId: 501, aid: 2_000_001, remainingCount: 14, ok: true));
        Assert.NotNull(usedOk);
        Assert.Equal((ushort)2, usedOk.Index);
        Assert.Equal(501u, usedOk.ItemId);
        Assert.Equal(2_000_001u, usedOk.Aid);
        Assert.Equal((short)14, usedOk.RemainingCount);
        Assert.True(usedOk.Ok);

        var usedFail = RathenaPlayer.TryParseUseItemAckPacket(FakeRathenaServer.BuildUseItemAck(
            index: 2, itemId: 501, aid: 2_000_001, remainingCount: 14, ok: false));
        Assert.NotNull(usedFail);
        Assert.False(usedFail.Ok);
        Assert.Null(RathenaPlayer.TryParseUseItemAckPacket(new byte[14]));
        Assert.Null(RathenaPlayer.TryParseUseItemAckPacket(new byte[15]));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(500_001u)]
    [InlineData(uint.MaxValue)]
    public void HybridUidFloorItemStaysBelowDoublePrecisionLimitAndIsDisjointFromUnits(uint itemAid)
    {
        long uid = HybridUid.FromFloorItem(itemAid);
        Assert.True(uid > 0 && uid < (1L << 53), $"Floor UID {uid:X} must stay strictly below 2^53");
        Assert.True(HybridUid.IsHybrid(uid));
        Assert.True(HybridUid.IsFloorItem(uid));
        Assert.False(HybridUid.IsUnit(uid));
        Assert.Equal(itemAid, HybridUid.ToItemAid(uid));

        long unitUid = HybridUid.FromAid(itemAid);
        Assert.True(HybridUid.IsUnit(unitUid));
        Assert.False(HybridUid.IsFloorItem(unitUid));
    }

    [Theory]
    [InlineData((ushort)2, 501u)]
    [InlineData((ushort)105, 13041u)]
    [InlineData((ushort)ushort.MaxValue, 0xFF_FFFFu)]
    public void HybridUidItemGuidStaysBelowDoublePrecisionLimitAndRoundTripsSlotIndex(ushort index, uint itemId)
    {
        long guid = HybridUid.MakeItemGuid(index, itemId);
        Assert.True(guid > 0 && guid < (1L << 53), $"Item GUID {guid:X} must stay strictly below 2^53");
        Assert.True(HybridUid.IsItemGuid(guid));
        Assert.Equal(index, HybridUid.ItemGuidIndex(guid));
        Assert.False(HybridUid.IsItemGuid(42));
        Assert.False(HybridUid.IsItemGuid(HybridUid.FromFloorItem(itemId)));
    }

    [Theory]
    [InlineData(0x02u, 1)]   // EQP_HAND_R -> MainHand
    [InlineData(0x20u, 2)]   // EQP_HAND_L -> ViceHand
    [InlineData(0x22u, 1)]   // Two-handed weapon -> MainHand
    [InlineData(0x10u, 3)]   // EQP_ARMOR -> Armor
    [InlineData(0x04u, 4)]   // EQP_GARMENT -> Cloak
    [InlineData(0x40u, 5)]   // EQP_SHOES -> Shoes
    [InlineData(0x80u, 6)]   // EQP_ACC_L -> LeftAccessory
    [InlineData(0x08u, 7)]   // EQP_ACC_R -> RightAccessory
    [InlineData(0x0100u, 0)] // Headgear -> no RO3 grid
    public void HybridInventoryGridOfMapsRo1EquipPosBitsToRo3Grids(uint wearState, int expectedGrid) =>
        Assert.Equal(expectedGrid, HybridInventory.GridOf(wearState));

    [Theory]
    [InlineData(0x00B4, -1)]
    [InlineData(0x00B5, 6)]
    [InlineData(0x00B6, 6)]
    [InlineData(0x00B7, -1)]
    [InlineData(0x0142, 6)]
    [InlineData(0x01D4, 6)]
    [InlineData(0x08D6, 6)]
    [InlineData(0x01B3, 67)]
    [InlineData(0x00C4, 6)]
    [InlineData(0x00C6, -1)]
    [InlineData(0x00C7, -1)]
    [InlineData(0x00CA, 3)]
    [InlineData(0x00CB, 3)]
    [InlineData(0x00F2, 6)]
    [InlineData(0x0A0A, 57)]
    [InlineData(0x00F6, 8)]
    [InlineData(0x00F8, 2)]
    public void RoPacketTableEmptyKnowsPhase5NpcShopAndStoragePacketLengths(ushort opcode, int expectedLength) =>
        Assert.Equal(expectedLength, RoPacketTable.Empty.Length(opcode));

    [Fact]
    public void TryParseNpcDialogPacketsDecodeLatin1ClampLengthAndRejectInvalidBuffers()
    {
        // 0x00B4 with Latin-1 Portuguese accents + trailing bytes beyond declared packet length
        byte[] say = FakeRathenaServer.BuildNpcSay(110_000_010, "Olá Poção!");
        var parsedSay = RathenaPlayer.TryParseNpcSayPacket(say);
        Assert.NotNull(parsedSay);
        Assert.Equal(110_000_010u, parsedSay.NpcId);
        Assert.Equal("Olá Poção!", parsedSay.Message);

        byte[] sayClamped = [.. say, (byte)'X', (byte)'Y'];
        Pkt.W16(sayClamped, 2, (ushort)(8 + 3)); // clamp to "Ol\xE1" (3 Latin-1 bytes)
        Assert.Equal("Olá", RathenaPlayer.TryParseNpcSayPacket(sayClamped)?.Message);
        Assert.Null(RathenaPlayer.TryParseNpcSayPacket(new byte[7]));
        Assert.Null(RathenaPlayer.TryParseNpcSayPacket(new byte[8]));

        // 0x00B5, 0x00B6, 0x0142, 0x01D4, 0x08D6
        Assert.Equal(110_000_010u, RathenaPlayer.TryParseNpcWaitNextPacket(FakeRathenaServer.BuildNpcWaitNext(110_000_010))?.NpcId);
        Assert.Null(RathenaPlayer.TryParseNpcWaitNextPacket(new byte[5]));
        Assert.Null(RathenaPlayer.TryParseNpcWaitNextPacket(new byte[6]));

        Assert.Equal(110_000_010u, RathenaPlayer.TryParseNpcClosePromptPacket(FakeRathenaServer.BuildNpcClosePrompt(110_000_010))?.NpcId);
        Assert.Null(RathenaPlayer.TryParseNpcClosePromptPacket(new byte[5]));

        Assert.Equal(110_000_010u, RathenaPlayer.TryParseNpcInputIntPacket(FakeRathenaServer.BuildNpcInputInt(110_000_010))?.NpcId);
        Assert.Null(RathenaPlayer.TryParseNpcInputIntPacket(new byte[5]));

        Assert.Equal(110_000_010u, RathenaPlayer.TryParseNpcInputStrPacket(FakeRathenaServer.BuildNpcInputStr(110_000_010))?.NpcId);
        Assert.Null(RathenaPlayer.TryParseNpcInputStrPacket(new byte[5]));

        Assert.Equal(110_000_010u, RathenaPlayer.TryParseNpcClearDialogPacket(FakeRathenaServer.BuildNpcClearDialog(110_000_010))?.NpcId);
        Assert.Null(RathenaPlayer.TryParseNpcClearDialogPacket(new byte[5]));

        // 0x00B7 menu with Latin-1 + length clamping
        byte[] menu = FakeRathenaServer.BuildNpcMenuList(110_000_010, "Salvar:Armazém::Sair:");
        var parsedMenu = RathenaPlayer.TryParseNpcMenuListPacket(menu);
        Assert.NotNull(parsedMenu);
        Assert.Equal(110_000_010u, parsedMenu.NpcId);
        Assert.Equal("Salvar:Armazém::Sair:", parsedMenu.RawMenu);

        byte[] menuClamped = [.. menu, (byte)'Z'];
        Pkt.W16(menuClamped, 2, (ushort)(8 + 6));
        Assert.Equal("Salvar", RathenaPlayer.TryParseNpcMenuListPacket(menuClamped)?.RawMenu);
        Assert.Null(RathenaPlayer.TryParseNpcMenuListPacket(new byte[7]));
        Assert.Null(RathenaPlayer.TryParseNpcMenuListPacket(new byte[8]));

        // 0x01B3 cutin (67 bytes, NUL-trimmed 64-byte image name + type)
        var cutin = RathenaPlayer.TryParseNpcCutinPacket(FakeRathenaServer.BuildNpcCutin("kafra_01", 2));
        Assert.NotNull(cutin);
        Assert.Equal("kafra_01", cutin.ImageName);
        Assert.Equal((byte)2, cutin.CutinType);
        Assert.Null(RathenaPlayer.TryParseNpcCutinPacket(new byte[66]));
        Assert.Null(RathenaPlayer.TryParseNpcCutinPacket(new byte[67]));
    }

    [Fact]
    public void TryParseShopAndStoragePacketsDecodeClampLengthAndRejectInvalidBuffers()
    {
        Assert.Equal(110_000_020u, RathenaPlayer.TryParseShopDealTypePacket(FakeRathenaServer.BuildShopDealType(110_000_020))?.NpcId);
        Assert.Null(RathenaPlayer.TryParseShopDealTypePacket(new byte[5]));

        // 0x00C6 buy list (13-byte entries) + declared length clamping
        RathenaShopBuyEntry[] buys =
        [
            new(Price: 50, DiscountPrice: 38, ItemType: RathenaEvents.ItHealing, ItemId: 501),
            new(Price: 60, DiscountPrice: 45, ItemType: RathenaEvents.ItUsable, ItemId: 601),
        ];
        byte[] buyFrame = FakeRathenaServer.BuildShopBuyList(buys);
        var parsedBuys = RathenaPlayer.TryParseShopBuyListPacket(buyFrame);
        Assert.NotNull(parsedBuys);
        Assert.Equal(2, parsedBuys.Items.Count);
        Assert.Equal(buys[0], parsedBuys.Items[0]);
        Assert.Equal(buys[1], parsedBuys.Items[1]);

        byte[] buyClamped = [.. buyFrame];
        Pkt.W16(buyClamped, 2, 4 + 13 + 5); // only 1 full 13B entry fits before declared end
        var parsedBuyClamped = RathenaPlayer.TryParseShopBuyListPacket(buyClamped);
        Assert.NotNull(parsedBuyClamped);
        Assert.Single(parsedBuyClamped.Items);
        Assert.Null(RathenaPlayer.TryParseShopBuyListPacket(new byte[3]));
        Assert.Null(RathenaPlayer.TryParseShopBuyListPacket(new byte[4]));

        // 0x00C7 sell list (10-byte entries) + declared length clamping
        RathenaShopSellEntry[] sells =
        [
            new(Index: 2, Price: 25, OverchargePrice: 31),
            new(Index: 3, Price: 3, OverchargePrice: 4),
        ];
        byte[] sellFrame = FakeRathenaServer.BuildShopSellList(sells);
        var parsedSells = RathenaPlayer.TryParseShopSellListPacket(sellFrame);
        Assert.NotNull(parsedSells);
        Assert.Equal(2, parsedSells.Items.Count);
        Assert.Equal(sells[0], parsedSells.Items[0]);
        Assert.Equal(sells[1], parsedSells.Items[1]);

        byte[] sellClamped = [.. sellFrame];
        Pkt.W16(sellClamped, 2, 4 + 10 + 4);
        Assert.Single(RathenaPlayer.TryParseShopSellListPacket(sellClamped)!.Items);
        Assert.Null(RathenaPlayer.TryParseShopSellListPacket(new byte[3]));
        Assert.Null(RathenaPlayer.TryParseShopSellListPacket(new byte[4]));

        // 0x00CA / 0x00CB
        Assert.Equal(ShopBuyResultEvent.FailMoney, RathenaPlayer.TryParseShopBuyResultPacket(FakeRathenaServer.BuildShopBuyResult(1))?.Result);
        Assert.Null(RathenaPlayer.TryParseShopBuyResultPacket(new byte[2]));
        Assert.Equal((byte)0, RathenaPlayer.TryParseShopSellResultPacket(FakeRathenaServer.BuildShopSellResult(0))?.Result);
        Assert.Null(RathenaPlayer.TryParseShopSellResultPacket(new byte[2]));

        // 0x00F2 storage count
        var count = RathenaPlayer.TryParseStorageCountPacket(FakeRathenaServer.BuildStorageCount(12, 600));
        Assert.NotNull(count);
        Assert.Equal(((ushort)12, (ushort)600), (count.Used, count.Max));
        Assert.Null(RathenaPlayer.TryParseStorageCountPacket(new byte[5]));
        Assert.Null(RathenaPlayer.TryParseStorageCountPacket(new byte[6]));

        // 0x0A0A 57B storage item added
        var added = RathenaPlayer.TryParseStorageItemAddedPacket(FakeRathenaServer.BuildStorageItemAdded(
            index: 1, amount: 50, itemId: 501, itemType: RathenaEvents.ItHealing, refine: 4, identified: true, damaged: false));
        Assert.NotNull(added);
        Assert.Equal(((ushort)1, 50, 501u, RathenaEvents.ItHealing, (byte)4, true, false),
            (added.Index, added.Amount, added.ItemId, added.ItemType, added.Refine, added.Identified, added.Damaged));
        Assert.Null(RathenaPlayer.TryParseStorageItemAddedPacket(new byte[56]));
        Assert.Null(RathenaPlayer.TryParseStorageItemAddedPacket(new byte[57]));

        // 0x00F6 storage item removed & 0x00F8 storage closed
        var removed = RathenaPlayer.TryParseStorageItemRemovedPacket(FakeRathenaServer.BuildStorageItemRemoved(1, 20));
        Assert.NotNull(removed);
        Assert.Equal(((ushort)1, 20u), (removed.Index, removed.Amount));
        Assert.Null(RathenaPlayer.TryParseStorageItemRemovedPacket(new byte[7]));

        Assert.NotNull(RathenaPlayer.TryParseStorageClosedPacket(FakeRathenaServer.BuildStorageClosed()));
        Assert.Null(RathenaPlayer.TryParseStorageClosedPacket(new byte[1]));
        Assert.Null(RathenaPlayer.TryParseStorageClosedPacket(new byte[2]));
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(110_000_001u)]
    [InlineData(uint.MaxValue)]
    public void HybridUidSkillUnitIsDisjointFromUnitsAndFloorItemsAndBelowTwoTo53(uint unitAid)
    {
        long skillUid = HybridUid.FromSkillUnit(unitAid);
        long unitUid = HybridUid.FromAid(unitAid);
        long floorUid = HybridUid.FromFloorItem(unitAid);

        Assert.True(HybridUid.IsHybrid(skillUid));
        Assert.True(HybridUid.IsSkillUnit(skillUid));
        Assert.False(HybridUid.IsUnit(skillUid));
        Assert.False(HybridUid.IsFloorItem(skillUid));
        Assert.Equal(unitAid, HybridUid.ToSkillUnitAid(skillUid));
        Assert.True(skillUid > 0 && skillUid < (1L << 53));

        Assert.NotEqual(unitUid, skillUid);
        Assert.NotEqual(floorUid, skillUid);
        Assert.False(HybridUid.IsSkillUnit(unitUid));
        Assert.False(HybridUid.IsSkillUnit(floorUid));
    }

    [Fact]
    public void StepTowardAndChooseWalkCellClampLongWalksAndSpiralOnRejection()
    {
        // Short walks stay exact
        Assert.Equal((55, 82), RathenaPlayer.StepToward(51, 79, 55, 82, RathenaPlayer.MaxWalkStepCells));

        // 28-cell straight and diagonal walks clamp strictly within MaxWalkStepCells (12 <= OFFICIAL_WALKPATH 14 < max_walk_path 17)
        Assert.Equal((63, 79), RathenaPlayer.StepToward(51, 79, 79, 79, RathenaPlayer.MaxWalkStepCells));
        Assert.Equal((32, 32), RathenaPlayer.StepToward(20, 20, 40, 40, RathenaPlayer.MaxWalkStepCells));

        // Unacknowledged destination retries spiral through nearby cells instead of repeating the blocked cell
        var primary = RathenaPlayer.ChooseWalkCell(51, 79, 54, 79, rejectedAttempts: 0);
        var retry1 = RathenaPlayer.ChooseWalkCell(51, 79, 54, 79, rejectedAttempts: 1);
        var retry2 = RathenaPlayer.ChooseWalkCell(51, 79, 54, 79, rejectedAttempts: 2);
        Assert.Equal((54, 79), primary);
        Assert.NotEqual(primary, retry1);
        Assert.NotEqual(retry1, retry2);

        // SP_SPEED conversion matches RO1 ms/cell cadence and stays strictly below RO3's 875 run-animation threshold
        Assert.Equal(667, Ro1StatRules.WalkSpeedToRo3(150));
        Assert.Equal(833, Ro1StatRules.WalkSpeedToRo3(120));
        Assert.Equal(Ro1StatRules.MaxRo3WalkSpeed, Ro1StatRules.WalkSpeedToRo3(112));
        Assert.Equal(333, Ro1StatRules.WalkSpeedToRo3(300));
        Assert.Equal(Ro1StatRules.MaxRo3WalkSpeed, Ro1StatRules.WalkSpeedToRo3(50));
        Assert.Equal(200, Ro1StatRules.WalkSpeedToRo3(900));
    }

    [Theory]
    [InlineData(4f, 0f, 150, 600)] // straight steps at the speed
    [InlineData(3f, 3f, 150, 630)] // diagonal ones at speed * 14 / 10
    [InlineData(-5f, 2f, 100, 580)] // 3 straight + 2 diagonal
    public void AMirroredWalkTakesRathenasTime(float dx, float dz, int msPerCell, long expected) =>
        Assert.Equal(expected, HybridWorldMirror.WalkMs(dx, dz, msPerCell));

    private static readonly (uint Cid, string Name, int Slot)[] AccountChars = [(150_001, "Veteran", 0), (150_002, "Sidekick", 1)];

    private static CharChoice Choice(string name, uint? linked = null, uint[]? taken = null, string[]? others = null) =>
        new(name, linked, new HashSet<uint>(taken ?? []), new HashSet<string>(others ?? [], StringComparer.OrdinalIgnoreCase));

    [Fact]
    public void EachRoleOfAnAccountPlaysItsOwnRathenaCharacter()
    {
        // linked: its own character, whatever its name now
        Assert.Equal(1, RathenaPlayer.PickChar(AccountChars, Choice("Renamed", linked: 150_002)));
        // a character of its name that no other role plays
        Assert.Equal(1, RathenaPlayer.PickChar(AccountChars, Choice("sidekick")));
        // one another role plays is never shared, even of its name: a new one
        Assert.Equal(-1, RathenaPlayer.PickChar(AccountChars, Choice("Sidekick", taken: [150_002], others: ["Veteran"])));
        // a role from before the links keeps the account's first character, the one every such role played
        Assert.Equal(0, RathenaPlayer.PickChar(AccountChars, Choice("Newcomer", others: ["Sidekick"])));
        // but not once another role plays it or it bears another role's name, nor any other character: a new one
        Assert.Equal(-1, RathenaPlayer.PickChar(AccountChars, Choice("Newcomer", taken: [150_001], others: ["Sidekick"])));
        Assert.Equal(-1, RathenaPlayer.PickChar(AccountChars, Choice("Newcomer", others: ["Veteran"])));
        // a linked role whose character is gone gets a new one, not another role's
        Assert.Equal(-1, RathenaPlayer.PickChar(AccountChars, Choice("Lost", linked: 150_009)));
    }

    [Fact]
    public void RoleCharacterLinksSurviveARestart()
    {
        string dir = Path.Combine(Path.GetTempPath(), "ro3emu-charlinks-" + Guid.NewGuid().ToString("N"));
        try
        {
            var links = new RathenaCharLinks(dir);
            Assert.True(links.Set(1_000_000_101, 150_001));
            Assert.True(links.Set(1_000_000_102, 150_002));
            var again = new RathenaCharLinks(dir);
            Assert.Equal(150_001u, again.Of(1_000_000_101));
            Assert.Null(again.Of(1_000_000_103));
            Assert.Equal([150_002u], again.TakenByOthers(1_000_000_101));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
