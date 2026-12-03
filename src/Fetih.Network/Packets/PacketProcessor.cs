namespace Fetih.Network.Packets;

using System.Threading.Channels;
using System.Collections.Concurrent;
using Fetih.Network.Sockets;
using Microsoft.Extensions.Hosting;

public class PacketProcessor<TClient> : BackgroundService
    where TClient : TcpServerActor
{
    protected readonly Partition[] Partitions;
    protected readonly Func<TClient, byte[], Task> Process;
    private readonly ConcurrentDictionary<TClient, Lazy<Channel<Message>>> Mailboxes = new();

    public PacketProcessor(
        Func<TClient, byte[], Task> process,
        int count = 0)
    {
        count = count == 0 ? Environment.ProcessorCount : count;
        this.Partitions = new Partition[count];
        this.Process = process;
        for (int i = 0; i < count; i++)
        {
            this.Partitions[i] = new Partition { ID = (uint)i };
        }
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        return Task.CompletedTask;
    }

    public void Queue(TClient actor, byte[] packet)
    {
        this.Enqueue(actor, new Message
        {
            Actor = actor,
            Packet = packet
        });
    }

    // Work for the actor that runs in order with its packets, so it never runs alongside
    // them. The caller should catch the work's exceptions to log them with its context.
    public void Queue(TClient actor, Func<Task> work)
    {
        this.Enqueue(actor, new Message
        {
            Actor = actor,
            Work = work
        });
    }

    private void Enqueue(TClient actor, Message message)
    {
        var mailbox = this.Mailboxes.GetOrAdd(actor, client => new Lazy<Channel<Message>>(() =>
        {
            var channel = Channel.CreateUnbounded<Message>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });
            _ = this.DequeueAsync(channel);
            return channel;
        })).Value;
        mailbox.Writer.TryWrite(message);
    }

    private async Task DequeueAsync(Channel<Message> channel)
    {
        await foreach (var msg in channel.Reader.ReadAllAsync())
        {
            try
            {
                if (msg.Work != null)
                    await msg.Work().ConfigureAwait(false);
                else
                    await this.Process(msg.Actor, msg.Packet).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                Serilog.Log.ForContext(this.GetType()).Error(e,
                    "Queued message for connection {ConnId} threw", msg.Actor?.ConnId);
            }
        }
    }

    public uint SelectPartition()
    {
        uint partition = this.Partitions.Aggregate((aggr, next) =>
            next.Weight.CompareTo(aggr.Weight) < 0 ? next : aggr).ID;
        Interlocked.Increment(ref this.Partitions[partition].Weight);
        return partition;
    }

    public void DeselectPartition(uint partition)
    {
        Interlocked.Decrement(ref this.Partitions[partition].Weight);
    }

    public void Remove(TClient actor)
    {
        if (this.Mailboxes.TryRemove(actor, out var mailbox) && mailbox.IsValueCreated)
            mailbox.Value.Writer.TryComplete();
        this.DeselectPartition(actor.Partition);
    }

    protected class Message
    {
        public TClient Actor;
        public byte[] Packet;
        public Func<Task> Work;
    }

    protected class Partition
    {
        public uint ID;
        public int Weight;
    }
}
