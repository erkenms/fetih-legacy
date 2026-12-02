namespace Fetih.Network.Sockets;

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Fetih.Network.Packets;
using Fetih.Network.Security;
using Serilog;

public abstract class TcpServerActor
{
    public readonly Memory<byte> Buffer;
    public readonly ICipher Cipher;
    public readonly Socket Socket;
    public readonly string IPAddress;
    public readonly byte[] PacketFooter;
    public readonly uint Partition;
    private readonly object SendLock;

    // Sends queue here and a writer drains them, so a client that stops reading never
    // blocks the thread that sent to it. Past the cap it's disconnected instead.
    public const int MaxQueuedBytes = 1024 * 1024;
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(5);
    private readonly Channel<byte[]> Outbox;
    private readonly Task Writing;
    private int queuedBytes;
    private bool overflowed;

    // 0 until the connection logs in
    public uint AccountID { get; set; }

    private static long NextConnId;
    public readonly long ConnId;
    public readonly DateTime ConnectedAt;
    private string disconnectReason;

    // The first reason set wins, so a reason like "replaced" isn't overwritten by the socket
    // error it causes.
    public string DisconnectReason => this.disconnectReason;

    public TcpServerActor(
        Socket socket,
        Memory<byte> buffer,
        ICipher cipher,
        uint partition = 0,
        string packetFooter = "")
    {
        this.Buffer = buffer;
        this.Cipher = cipher;
        this.Socket = socket;
        this.IPAddress = (socket.RemoteEndPoint as IPEndPoint).Address.MapToIPv4().ToString();
        this.PacketFooter = Encoding.ASCII.GetBytes(packetFooter);
        this.Partition = partition;
        this.SendLock = new object();
        this.ConnId = Interlocked.Increment(ref NextConnId);
        this.ConnectedAt = DateTime.UtcNow;
        this.Outbox = Channel.CreateUnbounded<byte[]>(
            new UnboundedChannelOptions { SingleReader = true });
        this.Writing = Task.Run(this.WritingAsync);
    }

    // Cancelled by Disconnect, which ends the receive loop
    public CancellationTokenSource Closing { get; } = new CancellationTokenSource();

    public bool Connected => !this.Closing.IsCancellationRequested && this.Socket.Connected;

    public CancellationTokenSource LoginDeadline { get; } = new CancellationTokenSource();

    public void LoggedIn()
    {
        try { this.LoginDeadline.CancelAfter(Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { }
    }

    public void SetDisconnectReason(string reason) =>
        Interlocked.CompareExchange(ref this.disconnectReason, reason, null);

    public virtual Task SendAsync(byte[] packet) => this.SendAsync(packet, null);

    private Task SendAsync(byte[] packet, IPacket source)
    {
        var encrypted = new byte[packet.Length + this.PacketFooter.Length];
        packet.CopyTo(encrypted, 0);

        BitConverter.TryWriteBytes(encrypted, (ushort)packet.Length);
        Array.Copy(this.PacketFooter, 0, encrypted, packet.Length, this.PacketFooter.Length);
        PacketTrace.Out(this, encrypted.AsSpan(0, packet.Length), source);

        // The cipher is a stream, so encrypting and queueing happen together in send order
        lock (SendLock)
        {
            if (this.Closing.IsCancellationRequested)
            {
                Log.ForContext<TcpServerActor>().Debug(
                    "Dropped {Length} byte send to closing connection {ConnId}",
                    packet.Length, this.ConnId);
                return Task.CompletedTask;
            }

            if (this.queuedBytes + encrypted.Length <= MaxQueuedBytes)
            {
                this.Cipher.Encrypt(encrypted, encrypted);
                Interlocked.Add(ref this.queuedBytes, encrypted.Length);
                this.Outbox.Writer.TryWrite(encrypted);
                return Task.CompletedTask;
            }

            this.overflowed = true;
        }

        Log.ForContext<TcpServerActor>().Warning(
            "Connection {ConnId} from {IP} stopped reading with {Queued} bytes queued",
            this.ConnId, this.IPAddress, Volatile.Read(ref this.queuedBytes));
        this.Disconnect(DisconnectReasons.SlowClient);
        return Task.CompletedTask;
    }

    private async Task WritingAsync()
    {
        try
        {
            await foreach (var packet in this.Outbox.Reader.ReadAllAsync())
            {
                for (int sent = 0; sent < packet.Length;)
                    sent += await this.Socket.SendAsync(packet.AsMemory(sent), SocketFlags.None);
                Interlocked.Add(ref this.queuedBytes, -packet.Length);
            }
        }
        catch (SocketException e) when (e.SocketErrorCode is
            SocketError.ConnectionAborted or
            SocketError.ConnectionReset or
            SocketError.NotConnected or
            SocketError.Shutdown or
            SocketError.OperationAborted)
        {
            Log.ForContext<TcpServerActor>().Debug(
                "Send to connection {ConnId} stopped ({SocketError})", this.ConnId, e.SocketErrorCode);
            this.Disconnect(DisconnectReasons.Reset);
        }
        catch (SocketException e)
        {
            Log.ForContext<TcpServerActor>().Error(e, "Send failed for connection {ConnId}", this.ConnId);
            this.Disconnect(DisconnectReasons.SocketError);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // Waits a little for queued sends, so a packet sent just before Disconnect (a login
    // rejection, a kick) still arrives. Skipped for a client that stopped reading.
    internal async Task FlushAsync()
    {
        this.Outbox.Writer.TryComplete();
        if (this.overflowed)
            return;
        try { await this.Writing.WaitAsync(FlushTimeout); }
        catch (TimeoutException) { }
    }

    public virtual async Task SendAsync(IPacket packet)
    {
        await this.SendAsync(packet.Encode(), packet);
    }

    // Ends the connection once queued sends are flushed; the listener closes the socket
    public virtual void Disconnect(string reason = DisconnectReasons.Server)
    {
        this.SetDisconnectReason(reason);
        this.Outbox.Writer.TryComplete();
        // Async, so the receive loop's cleanup never runs inline on the caller's thread
        _ = this.Closing.CancelAsync();
    }
}
