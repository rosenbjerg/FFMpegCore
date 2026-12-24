using System.IO.Pipes;
using FFMpegCore.Pipes;

namespace FFMpegCore.Arguments;

public class OutputPipeArgument : PipeArgument, IOutputArgument
{
    public readonly IPipeSink Reader;

    public OutputPipeArgument(IPipeSink reader) : base(PipeDirection.In)
    {
        Reader = reader;
    }

    public override string Text
    {
        get
        {
            var streamArguments = Reader.GetStreamArguments();
            return string.IsNullOrEmpty(streamArguments) ? $"\"{PipePath}\" -y" : $"{streamArguments} \"{PipePath}\" -y";
        }
    }

    protected override Task ProcessDataAsync(CancellationToken token)
    {
        return ProcessDataAsync(token, token);
    }

    private protected override async Task ProcessDataAsync(CancellationToken exited, CancellationToken aborted)
    {
        // Don't cancel the wait on exited: ffmpeg may have connected, written and exited without the connection being noticed yet
        var connected = Pipe.WaitForConnectionAsync(aborted);
        using (exited.Register(EndConnectionWait))
        {
            await connected.ConfigureAwait(false);
        }

        if (!Pipe.IsConnected)
        {
            throw new TaskCanceledException();
        }

        // Don't pass exited: ffmpeg exits while the sink is still writing its last block, which would be dropped
        await Reader.ReadAsync(Pipe, aborted).ConfigureAwait(false);
    }

    private void EndConnectionWait()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(0);
        }
        catch (Exception e) when (e is TimeoutException or IOException)
        {
            // ffmpeg holds the pipe's only connection, so the wait ends with that one
        }
    }
}
