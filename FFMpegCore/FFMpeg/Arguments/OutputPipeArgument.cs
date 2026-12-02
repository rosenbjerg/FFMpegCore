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

    protected override async Task ProcessDataAsync(CancellationToken token)
    {
        await Pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
        if (!Pipe.IsConnected)
        {
            throw new TaskCanceledException();
        }

        // The run cancels the token as soon as ffmpeg exits, which can be while the sink is still writing out what it read
        // last. The read needs no token to end: ffmpeg closing its end of the pipe, on exit or when it is killed after a
        // cancel, is the end of the stream.
        await Reader.ReadAsync(Pipe, CancellationToken.None).ConfigureAwait(false);
    }
}
