namespace FFMpegCore.Arguments;

internal interface IDrainingArgument
{
    Task During(CancellationToken exited, CancellationToken aborted);
}

internal static class InputOutputArgumentExtensions
{
    public static Task During(this IInputOutputArgument argument, CancellationToken exited, CancellationToken aborted)
    {
        return argument is IDrainingArgument draining ? draining.During(exited, aborted) : argument.During(exited);
    }
}
