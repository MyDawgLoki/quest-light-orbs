using System;
using System.Collections.Generic;
using LightOrbs.Home.Core;
using Xunit;

public class CommandThrottleTests
{
    long now = 1_000_000;
    CommandThrottle<string> Make() => new CommandThrottle<string>(DeakoProtocol.MinCommandIntervalMs, () => now);

    [Fact] public void Deako_interval_is_800ms() => Assert.Equal(800, DeakoProtocol.MinCommandIntervalMs);

    [Fact] public void First_item_is_immediate_then_gated_for_800ms()
    {
        var t = Make();
        t.Enqueue("a"); t.Enqueue("b");
        Assert.True(t.TryDequeue(out var x)); Assert.Equal("a", x);
        Assert.Equal(800, t.MsUntilReady());
        now += 799; Assert.False(t.TryDequeue(out _)); Assert.Equal(1, t.MsUntilReady());
        now += 1; Assert.True(t.TryDequeue(out x)); Assert.Equal("b", x);
        Assert.Equal(-1, t.MsUntilReady());
    }

    [Fact] public void Never_sends_two_within_800ms_under_load()
    {
        var t = Make();
        for (int i = 0; i < 20; i++) t.Enqueue("c" + i);
        var sendTimes = new List<long>();
        for (int step = 0; step < 20_000 && t.Count > 0; step++) { now += 7; if (t.TryDequeue(out _)) sendTimes.Add(now); }
        Assert.Equal(20, sendTimes.Count);
        for (int i = 1; i < sendTimes.Count; i++) Assert.True(sendTimes[i] - sendTimes[i - 1] >= 800);
    }

    [Fact] public void Coalesces_same_key_latest_wins_keeps_position()
    {
        var t = Make();
        t.Enqueue("kitchen dim 10", "kitchen");
        t.Enqueue("porch on", "porch");
        t.Enqueue("kitchen dim 60", "kitchen");
        t.Enqueue("kitchen dim 90", "kitchen");
        Assert.Equal(2, t.Count);
        Assert.True(t.TryDequeue(out var a)); Assert.Equal("kitchen dim 90", a);
        now += 800; Assert.True(t.TryDequeue(out var b)); Assert.Equal("porch on", b);
    }

    [Fact] public void Key_free_after_dequeue()
    {
        var t = Make();
        t.Enqueue("k1", "k"); Assert.True(t.TryDequeue(out _));
        t.Enqueue("k2", "k"); now += 800; Assert.True(t.TryDequeue(out var x)); Assert.Equal("k2", x);
    }

    [Fact] public void Empty_queue_does_not_consume_slot()
    {
        var t = Make();
        Assert.False(t.TryDequeue(out _));
        t.Enqueue("a"); Assert.True(t.TryDequeue(out _));
    }

    [Fact] public void Clear_empties() { var t = Make(); t.Enqueue("a", "k"); t.Clear(); Assert.Equal(0, t.Count); t.Enqueue("b", "k"); Assert.Equal(1, t.Count); }

    [Fact] public void Rejects_bad_args()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new CommandThrottle<int>(-1, () => 0));
        Assert.Throws<ArgumentNullException>(() => new CommandThrottle<int>(800, null));
    }
}

public class MiniJsonTests
{
    [Fact] public void Round_trips_nested()
    {
        var s = "{\"a\":[1,2.5,\"x\\\"y\",true,null],\"b\":{\"c\":-3}}";
        Assert.Equal(s, MiniJson.Serialize(MiniJson.Parse(s)));
    }
    [Fact] public void Escapes_control_chars() => Assert.Equal("\"a\\nb\\u0001\"", MiniJson.Serialize("a\nb\u0001"));
    [Fact] public void Unicode_escape() => Assert.Equal("é", MiniJson.Parse("\"\\u00e9\""));
    [Theory, InlineData("{"), InlineData("{\"a\" 1}"), InlineData("[1,]"), InlineData("tru"), InlineData("{} x")]
    public void Malformed_throws(string s) => Assert.False(MiniJson.TryParse(s, out _));
}
