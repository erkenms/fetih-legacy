namespace Fetih.Network.Sockets.Tests;

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Fetih.Network.Security;
using Xunit;

public class SendQueueTests
{
    private sealed class PlainCipher : ICipher
    {
        public void GenerateKeys(object[] seeds) { }
        public void Decrypt(Span<byte> src, Span<byte> dst) => src.CopyTo(dst);
        public void Encrypt(Span<byte> src, Span<byte> dst) => src.CopyTo(dst);
    }

    private sealed class Actor : TcpServerActor
    {
        public Actor(Socket socket, Memory<byte> buffer) : base(socket, buffer, new PlainCipher()) { }
    }

    // Answers every packet with one packet, then disconnects
    private sealed class ReplyOnce : TcpServerListener<Actor>
    {
        public ReplyOnce() : base(maxConn: 4) { }

        protected override Task<Actor> AcceptedAsync(Socket socket, Memory<byte> buffer) =>
            Task.FromResult(new Actor(socket, buffer));

        protected override void Received(Actor actor, ReadOnlySpan<byte> packet)
        {
            actor.SendAsync(Packet(16));
            actor.Disconnect(DisconnectReasons.Kicked);
        }
    }

    private static byte[] Packet(int length)
    {
        var packet = new byte[length];
        BitConverter.TryWriteBytes(packet, (ushort)length);
        return packet;
    }

    [Fact]
    public async Task ClientThatStopsReadingIsDroppedWithoutBlockingTheSender()
    {
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen();
        using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        client.ReceiveBufferSize = 4096;
        await client.ConnectAsync(listener.LocalEndPoint);
        using var server = await listener.AcceptAsync();
        server.SendBufferSize = 4096;
        var actor = new Actor(server, Memory<byte>.Empty);

        var watch = Stopwatch.StartNew();
        var packet = Packet(60000);
        for (int i = 0; i < 2 * TcpServerActor.MaxQueuedBytes / packet.Length; i++)
            await actor.SendAsync(packet);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2));
        Assert.Equal(DisconnectReasons.SlowClient, actor.DisconnectReason);
        Assert.False(actor.Connected);
    }

    [Fact]
    public async Task PacketSentBeforeDisconnectArrives()
    {
        int port;
        using (var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
        {
            probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            port = ((IPEndPoint)probe.LocalEndPoint).Port;
        }

        var server = new ReplyOnce();
        _ = server.StartAsync(port, "127.0.0.1");
        try
        {
            using var client = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await client.ConnectAsync(IPAddress.Loopback, port);
            await client.SendAsync(Packet(8), SocketFlags.None);

            var received = new List<byte>();
            var buffer = new byte[64];
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            int read;
            while ((read = await client.ReceiveAsync(buffer, SocketFlags.None, timeout.Token)) > 0)
                received.AddRange(buffer[..read]);

            Assert.Equal(Packet(16), received);
        }
        finally
        {
            server.Stop();
        }
    }
}
