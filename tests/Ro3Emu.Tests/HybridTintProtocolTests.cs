using Ro3Emu.ClientHooks;
using Xunit;

namespace Ro3Emu.Tests;

public sealed class HybridTintProtocolTests
{
    [Fact]
    public void ColorsRoundTripAndMalformedFramesAreRefused()
    {
        HybridTintEntry[] sent = [new(1_234_567_890_123, 3, 0), new(42, 0, 8)];
        byte[] frame = HybridTintProtocol.Encode(sent);
        Assert.Equal(2 + 2 * 10, frame.Length);
        Assert.True(HybridTintProtocol.TryDecode(frame, out var got));
        Assert.Equal(sent, got);

        Assert.True(HybridTintProtocol.TryDecode(HybridTintProtocol.Encode([]), out var none));
        Assert.Empty(none);
        Assert.False(HybridTintProtocol.TryDecode(frame[..^1], out _));
        Assert.False(HybridTintProtocol.TryDecode([1], out _));
    }
}
