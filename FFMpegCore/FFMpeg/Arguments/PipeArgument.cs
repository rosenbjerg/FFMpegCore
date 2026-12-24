using System.Diagnostics;
using System.IO.Pipes;
using FFMpegCore.Pipes;

namespace FFMpegCore.Arguments;

public abstract class PipeArgument : IInputOutputArgument, IDrainingArgument
{
    private readonly PipeDirection _direction;
    private readonly object _pipeLock = new();

    protected PipeArgument(PipeDirection direction)
    {
        PipeName = PipeHelpers.GetUniquePipeName();
        _direction = direction;
    }

    private protected string PipeName { get; }
    public string PipePath => PipeHelpers.GetPipePath(PipeName);

    protected NamedPipeServerStream Pipe { get; private set; } = null!;
    public abstract string Text { get; }

    public void Pre(FFOptions options)
    {
        lock (_pipeLock)
        {
            if (Pipe != null)
            {
                throw new InvalidOperationException("Pipe already has been opened");
            }

            Pipe = new NamedPipeServerStream(PipeName, _direction, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        }
    }

    public void Post()
    {
        Debug.WriteLine($"Disposing NamedPipeServerStream on {GetType().Name}");
        lock (_pipeLock)
        {
            Pipe?.Dispose();
            Pipe = null!;
        }
    }

    public Task During(CancellationToken cancellationToken = default)
    {
        return ((IDrainingArgument)this).During(cancellationToken, cancellationToken);
    }

    async Task IDrainingArgument.During(CancellationToken exited, CancellationToken aborted)
    {
        try
        {
            await ProcessDataAsync(exited, aborted).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Debug.WriteLine($"ProcessDataAsync on {GetType().Name} cancelled");
        }
        finally
        {
            Debug.WriteLine($"Disconnecting NamedPipeServerStream on {GetType().Name}");
            lock (_pipeLock)
            {
                if (Pipe is { IsConnected: true })
                {
                    Pipe.Disconnect();
                }
            }
        }
    }

    protected abstract Task ProcessDataAsync(CancellationToken token);

    private protected virtual Task ProcessDataAsync(CancellationToken exited, CancellationToken aborted)
    {
        return ProcessDataAsync(exited);
    }
}
