using System.Globalization;
using System.IO.Pipes;
using FFMpegCore.Arguments;
using FFMpegCore.Enums;
using FFMpegCore.Exceptions;
using FFMpegCore.Pipes;
using FFMpegCore.Test.Resources;

namespace FFMpegCore.Test;

[TestClass]
public class FFMpegArgumentProcessorTest
{
    private const int BaseTimeoutMilliseconds = 60_000;

    private static FFMpegArgumentProcessor CreateArgumentProcessor()
    {
        return FFMpegArguments
            .FromFileInput("")
            .OutputToFile("");
    }

    [TestMethod]
    public void Processor_SeededOptions_ApplyWhenTheRunIsGivenNone()
    {
        var seeded = new FFOptions { WorkingDirectory = "seeded", BinaryFolder = "seeded" };
        var processor = CreateArgumentProcessor().WithOptions(seeded);

        var options = processor.GetConfiguredOptions(null);

        Assert.AreEqual("seeded", options.WorkingDirectory);
        Assert.AreEqual("seeded", options.BinaryFolder);
    }

    [TestMethod]
    public void Processor_SeededOptions_LoseToOptionsPassedToTheRun()
    {
        var processor = CreateArgumentProcessor().WithOptions(new FFOptions { WorkingDirectory = "seeded" });

        var options = processor.GetConfiguredOptions(new FFOptions { WorkingDirectory = "override" });

        Assert.AreEqual("override", options.WorkingDirectory);
    }

    [TestMethod]
    public void Processor_SeededOptions_SurviveConfigurationOfAnEarlierRun()
    {
        var seeded = new FFOptions { WorkingDirectory = "seeded" };
        var processor = CreateArgumentProcessor()
            .WithOptions(seeded)
            .Configure(options => options.WorkingDirectory = "configured");

        processor.GetConfiguredOptions(null);

        Assert.AreEqual("seeded", seeded.WorkingDirectory);
    }

    [TestMethod]
    [DoNotParallelize]
    public void Processor_GlobalOptions_GetUsed()
    {
        var globalWorkingDir = "Whatever";
        var processor = CreateArgumentProcessor();

        try
        {
            GlobalFFOptions.Configure(new FFOptions { WorkingDirectory = globalWorkingDir });

            var options = processor.GetConfiguredOptions(null);

            Assert.AreEqual(globalWorkingDir, options.WorkingDirectory);
        }
        finally
        {
            GlobalFFOptions.Configure(new FFOptions());
        }
    }

    [TestMethod]
    public void Processor_SessionOptions_GetUsed()
    {
        var sessionWorkingDir = "./CurrentRunWorkingDir";

        var processor = CreateArgumentProcessor();
        processor.Configure(options => options.WorkingDirectory = sessionWorkingDir);
        var options = processor.GetConfiguredOptions(null);

        Assert.AreEqual(sessionWorkingDir, options.WorkingDirectory);
    }

    [TestMethod]
    [DoNotParallelize]
    public void Processor_Options_CanBeOverridden_And_Configured()
    {
        var globalConfig = "Whatever";

        try
        {
            var processor = CreateArgumentProcessor();

            var sessionTempDir = "./CurrentRunWorkingDir";
            processor.Configure(options => options.TemporaryFilesFolder = sessionTempDir);

            var overrideOptions = new FFOptions { WorkingDirectory = "override" };

            GlobalFFOptions.Configure(new FFOptions { WorkingDirectory = globalConfig, TemporaryFilesFolder = globalConfig, BinaryFolder = globalConfig });
            var options = processor.GetConfiguredOptions(overrideOptions);

            Assert.AreEqual(options.WorkingDirectory, overrideOptions.WorkingDirectory);
            Assert.AreEqual(options.TemporaryFilesFolder, overrideOptions.TemporaryFilesFolder);
            Assert.AreEqual(options.BinaryFolder, overrideOptions.BinaryFolder);

            Assert.AreEqual(sessionTempDir, options.TemporaryFilesFolder);
            Assert.AreNotEqual(globalConfig, options.BinaryFolder);
        }
        finally
        {
            GlobalFFOptions.Configure(new FFOptions());
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void Options_Global_And_Session_Options_Can_Differ()
    {
        var globalWorkingDir = "Whatever";

        try
        {
            var processor1 = CreateArgumentProcessor();
            var sessionWorkingDir = "./CurrentRunWorkingDir";
            processor1.Configure(options => options.WorkingDirectory = sessionWorkingDir);
            var options1 = processor1.GetConfiguredOptions(null);
            Assert.AreEqual(sessionWorkingDir, options1.WorkingDirectory);

            var processor2 = CreateArgumentProcessor();
            GlobalFFOptions.Configure(new FFOptions { WorkingDirectory = globalWorkingDir });
            var options2 = processor2.GetConfiguredOptions(null);
            Assert.AreEqual(globalWorkingDir, options2.WorkingDirectory);
        }
        finally
        {
            GlobalFFOptions.Configure(new FFOptions());
        }
    }

    private static FFMpegArgumentProcessor CreateCopyProcessor(string output)
    {
        return FFMpegArguments
            .FromFileInput(TestResources.Mp4Video)
            .OutputToFile(output, true, options => options.CopyStreams());
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_WithLogLevel_ControlsStderrVolume()
    {
        using var output = new TemporaryFile("out.mp4");
        var quietLines = new List<string>();
        var infoLines = new List<string>();

        CreateCopyProcessor(output).WithLogLevel(FFMpegLogLevel.Quiet).NotifyOnStandardError(quietLines.Add).ProcessSynchronously();
        CreateCopyProcessor(output).WithLogLevel(FFMpegLogLevel.Info).NotifyOnStandardError(infoLines.Add).ProcessSynchronously();

        Assert.IsEmpty(quietLines);
        Assert.IsNotEmpty(infoLines);
    }

    [TestMethod]
    [DoNotParallelize]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_WithLogLevel_IsLowercasedInvariantly()
    {
        using var output = new TemporaryFile("out.mp4");
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            var result = CreateCopyProcessor(output).WithLogLevel(FFMpegLogLevel.Info).ProcessSynchronously(false);

            Assert.IsTrue(result.Success, string.Join("\n", result.StandardError));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_LogLevel_FromOptions_IsNotStickyAcrossRuns()
    {
        using var output = new TemporaryFile("out.mp4");
        var lines = new List<string>();
        var processor = CreateCopyProcessor(output).NotifyOnStandardError(lines.Add);

        processor.ProcessSynchronously(true, new FFOptions { LogLevel = FFMpegLogLevel.Quiet });
        Assert.IsEmpty(lines);

        processor.ProcessSynchronously(true, new FFOptions { LogLevel = FFMpegLogLevel.Info });
        Assert.IsNotEmpty(lines);
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_ExplicitLogLevel_OverridesOptions()
    {
        using var output = new TemporaryFile("out.mp4");
        var lines = new List<string>();

        CreateCopyProcessor(output)
            .WithLogLevel(FFMpegLogLevel.Quiet)
            .NotifyOnStandardError(lines.Add)
            .ProcessSynchronously(true, new FFOptions { LogLevel = FFMpegLogLevel.Info });

        Assert.IsEmpty(lines);
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_NotifyOnProgress_ReportsAtQuietLogLevel()
    {
        using var output = new TemporaryFile("out.mp4");
        var times = new List<TimeSpan>();

        CreateCopyProcessor(output)
            .WithLogLevel(FFMpegLogLevel.Quiet)
            .NotifyOnProgress(times.Add)
            .ProcessSynchronously();

        Assert.IsNotEmpty(times);
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public async Task Processor_NotifyOnStandardOutput_ReceivesStdout()
    {
        using var output = new TemporaryFile("out.mp4");
        var lines = new List<string>();

        var success = await FFMpegArguments
            .FromFileInput(TestResources.Mp4Video, true, options => options.WithCustomArgument("-progress pipe:1"))
            .OutputToFile(output, true, options => options.CopyStreams())
            .NotifyOnStandardOutput(lines.Add)
            .CancellableThrough(TestContext.CancellationToken)
            .ProcessAsynchronously();

        Assert.IsTrue(success.Success);
        Assert.Contains("progress=end", lines);
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_Result_CarriesExitCodeAndStderr_WhenNotThrowing()
    {
        using var output = new TemporaryFile("out.mp4");

        var result = FFMpegArguments
            .FromFileInput(TestResources.Mp4Video, true, options => options.WithCustomArgument("--not-an-option"))
            .OutputToFile(output)
            .ProcessSynchronously(false);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.Cancelled);
        Assert.AreNotEqual(0, result.ExitCode);
        Assert.IsTrue(result.StandardError.Any(line => line.Contains("Unrecognized option")));
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_Result_IsSuccessful_OnZeroExit()
    {
        using var output = new TemporaryFile("out.mp4");

        var result = CreateCopyProcessor(output).ProcessSynchronously();

        Assert.IsTrue(result.Success);
        Assert.AreEqual(0, result.ExitCode);
        Assert.IsFalse(result.Cancelled);
    }

    private sealed class CollectingProgress<T> : IProgress<T>
    {
        public List<T> Reports { get; } = [];

        public void Report(T value)
        {
            lock (Reports)
            {
                Reports.Add(value);
            }
        }
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public void Processor_Progress_FromHelper_NeedsNoDuration()
    {
        using var output = new TemporaryFile("out.mp4");
        var percentages = new List<double>();

        FFMpeg.RemoveAudio(TestResources.Mp4Video, output)
            .NotifyOnPercentageProgress(percentages.Add)
            .CancellableThrough(TestContext.CancellationToken)
            .ProcessSynchronously();

        Assert.IsNotEmpty(percentages);
        Assert.AreEqual(100.0, percentages.Last());
        Assert.IsTrue(percentages.All(percentage => percentage is >= 0 and <= 100));
    }

    [TestMethod]
    public void Processor_Progress_WithoutKnownDuration_Throws()
    {
        var processor = FFMpegArguments.FromFileInput(TestResources.Mp4Video).OutputToFile("out.mp4");

        Assert.ThrowsExactly<InvalidOperationException>(() => processor.NotifyOnPercentageProgress(_ => { }));
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task Processor_Progress_ReportsThroughIProgress()
    {
        using var output = new TemporaryFile("out.mp4");
        var percentages = new CollectingProgress<double>();
        var times = new CollectingProgress<TimeSpan>();
        var duration = FFProbe.Analyse(TestResources.Mp4Video).Duration;

        await FFMpegArguments
            .FromFileInput(TestResources.Mp4Video)
            .OutputToFile(output, true, options => options.WithVideoCodec(VideoCodec.LibX264).WithSpeedPreset(EncoderPreset.UltraFast))
            .NotifyOnPercentageProgress(percentages, duration)
            .NotifyOnProgress(times)
            .CancellableThrough(TestContext.CancellationToken)
            .ProcessAsynchronously();

        Assert.AreEqual(100.0, percentages.Reports.Last());
        Assert.AreEqual(duration, times.Reports.Last());
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public void Processor_CanRunAgain_AfterCancelThroughAction()
    {
        using var output = new TemporaryFile("out.mp4");
        var processor = CreateCopyProcessor(output).CancellableThrough(out var cancel);

        cancel();
        Assert.ThrowsExactly<OperationCanceledException>(() => processor.ProcessSynchronously());

        Assert.IsTrue(processor.ProcessSynchronously().Success);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public void Processor_CancelledToken_CancelsEveryLaterRun()
    {
        using var output = new TemporaryFile("out.mp4");
        using var cts = new CancellationTokenSource();
        var processor = CreateCopyProcessor(output).CancellableThrough(cts.Token);

        Assert.IsTrue(processor.ProcessSynchronously().Success);
        cts.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => processor.ProcessSynchronously());
        Assert.ThrowsExactly<OperationCanceledException>(() => processor.ProcessSynchronously());
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task Processor_CancelledMidPipeInput_ReportsCancellation()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        var result = await EndlessPipeInput(cts).ProcessAsynchronously(false, cancellationToken: cts.Token);

        Assert.IsTrue(result.Cancelled);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task Processor_CancelledMidPipeInput_ThrowsOperationCanceled()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => EndlessPipeInput(cts).ProcessAsynchronously(cancellationToken: cts.Token));
    }

    private static FFMpegArgumentProcessor EndlessPipeInput(CancellationTokenSource cancelOnProgress)
    {
        return FFMpegArguments
            .FromPipeInput(new RawAudioPipeSource(Silence(), 48000, 2))
            .OutputToNull()
            .NotifyOnProgress(_ => cancelOnProgress.Cancel());

        static IEnumerable<IAudioSample> Silence()
        {
            var block = new byte[48000 * 2 * 2 / 10];
            while (true)
            {
                yield return new PcmAudioSampleWrapper(block);
            }
        }
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_MissingInput_ThrowsBeforeStartingFFMpeg()
    {
        using var output = new TemporaryFile("out.mp4");
        var missing = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mp4");

        Assert.ThrowsExactly<FileNotFoundException>(() => FFMpegArguments.FromFileInput(missing).OutputToFile(output).ProcessSynchronously());
        Assert.ThrowsExactly<FileNotFoundException>(() => FFMpegArguments.FromFileInputs([TestResources.Mp4Video, missing]).OutputToFile(output).ProcessSynchronously());
    }

    [TestMethod]
    [Timeout(10000, CooperativeCancellation = true)]
    public void Processor_ExistingOutput_ThrowsWhenOverwriteDisabled()
    {
        using var output = new TemporaryFile("out.mp4");
        File.WriteAllText(output, string.Empty);

        var exception = Assert.ThrowsExactly<IOException>(() =>
            FFMpegArguments.FromFileInput(TestResources.Mp4Video).OutputToFile(output, false).ProcessSynchronously());

        StringAssert.Contains(exception.Message, output);
    }

    // Don't shrink the output format - ffmpeg must still be writing when the sink throws, or the pipe never breaks
    private static FFMpegArgumentProcessor CreateProcessorWithFailingSink()
    {
        var sink = new StreamPipeSink(async (stream, token) =>
        {
            var buffer = new byte[1024];
            await stream.ReadAsync(buffer, 0, buffer.Length, token);
            throw new IOException("sink gave up");
        });

        return FFMpegArguments
            .FromFileInput(TestResources.Mp4Video)
            .OutputToPipe(sink, options => options.ForceFormat("rawvideo"));
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public void Processor_BrokenOutputPipe_ReportsFFMpegsFailure_NotThePipeException()
    {
        var result = CreateProcessorWithFailingSink().ProcessSynchronously(false);

        Assert.IsFalse(result.Success);
        Assert.IsFalse(result.Cancelled);
        Assert.AreNotEqual(0, result.ExitCode);
        Assert.IsNotEmpty(result.StandardError);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task Processor_BrokenOutputPipe_ThrowsFFMpegProcessException_NotThePipeException()
    {
        var exception = await Assert.ThrowsExactlyAsync<FFMpegProcessException>(() => CreateProcessorWithFailingSink().ProcessAsynchronously());

        Assert.AreNotEqual(0, exception.Result.ExitCode);
        Assert.IsFalse(exception.Result.Success);
        Assert.IsNotEmpty(exception.Result.StandardError);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    [DataRow(1, 0, DisplayName = "one frame, destination writes immediately")]
    [DataRow(1, 1000, DisplayName = "one frame, last write outlasts ffmpeg")]
    [DataRow(3, 1000, DisplayName = "three frames, last write outlasts ffmpeg")]
    public async Task Processor_OutputPipe_KeepsTheLastWriteWhenFFmpegExits(int frames, int lastWriteDelay)
    {
        var expectedLength = 64 * 36 * frames;
        using var destination = new SlowLastWriteStream(expectedLength, lastWriteDelay);

        var result = await FFMpegArguments
            .FromFileInput("color=c=gray:s=64x36", false, options => options.ForceFormat("lavfi"))
            .OutputToPipe(new StreamPipeSink(destination), options => options
                .ForceFormat("rawvideo")
                .WithPixelFormat("gray")
                .WithFrameCount(frames))
            .ProcessAsynchronously(cancellationToken: TestContext.CancellationToken);

        Assert.IsTrue(result.Success);
        Assert.AreEqual(expectedLength, destination.Length);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task Processor_OutputToTee_KeepsTheLastWriteToAPipeWhenFFmpegExits()
    {
        const int expectedLength = 64 * 36;
        using var destination = new SlowLastWriteStream(expectedLength, 1000);

        await FFMpegArguments
            .FromFileInput("color=c=gray:s=64x36", false, options => options.ForceFormat("lavfi"))
            .OutputToTee(outputs => outputs
                    .OutputToPipe(new StreamPipeSink(destination), target => target.ForceFormat("rawvideo")),
                options => options.WithMap(0).WithVideoCodec("rawvideo").WithPixelFormat("gray").WithFrameCount(1))
            .ProcessAsynchronously(cancellationToken: TestContext.CancellationToken);

        Assert.AreEqual(expectedLength, destination.Length);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    [DataRow(1, DisplayName = "ffmpeg has exited")]
    [DataRow(100_000, DisplayName = "ffmpeg is still running")]
    public async Task Processor_OutputPipe_CancelEndsARunWhoseDestinationHasStalled(int frames)
    {
        using var destination = new StalledStream();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        var result = await FFMpegArguments
            .FromFileInput("color=c=gray:s=64x36", false, options => options.ForceFormat("lavfi"))
            .OutputToPipe(new StreamPipeSink(destination), options => options
                .ForceFormat("rawvideo")
                .WithPixelFormat("gray")
                .WithFrameCount(frames))
            .CancellableThrough(cancellation.Token, TimeSpan.FromMilliseconds(500))
            .ProcessAsynchronously(false)
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken);

        Assert.IsTrue(result.Cancelled);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task OutputPipe_KeepsWhatWasWrittenBeforeTheConnectionWasNoticed()
    {
        using var destination = new MemoryStream();
        var argument = new OutputPipeArgument(new StreamPipeSink(destination));
        argument.Pre(new FFOptions());
        try
        {
            var pipeName = argument.PipePath.Replace("unix:", string.Empty).Replace(@"\\.\pipe\", string.Empty);
            using var ffmpeg = new NamedPipeClientStream(".", pipeName, PipeDirection.Out);
            await ffmpeg.ConnectAsync(TestContext.CancellationToken);

            // Don't await the write before During: a Windows pipe has no buffer, so it only completes once the sink reads
            var write = ffmpeg.WriteAsync(new byte[100], TestContext.CancellationToken);
            var during = argument.During(new CancellationToken(true), CancellationToken.None);
            await write;
            ffmpeg.Dispose();
            await during;
        }
        finally
        {
            argument.Post();
        }

        Assert.AreEqual(100, destination.Length);
    }

    [TestMethod]
    [Timeout(BaseTimeoutMilliseconds, CooperativeCancellation = true)]
    public async Task OutputPipe_StopsWaitingWhenFFmpegExitsWithoutConnecting()
    {
        using var destination = new MemoryStream();
        using var exited = new CancellationTokenSource();
        var argument = new OutputPipeArgument(new StreamPipeSink(destination));
        argument.Pre(new FFOptions());
        try
        {
            var during = argument.During(exited.Token, CancellationToken.None);
            exited.Cancel();
            await during.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken);
        }
        finally
        {
            argument.Post();
        }

        Assert.AreEqual(0, destination.Length);
    }

    private sealed class SlowLastWriteStream(int expectedLength, int lastWriteDelay) : MemoryStream
    {
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Length + buffer.Length >= expectedLength)
            {
                await Task.Delay(lastWriteDelay, CancellationToken.None);
            }

            await base.WriteAsync(buffer, cancellationToken);
        }
    }

    private sealed class StalledStream : MemoryStream
    {
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
    }

    public TestContext TestContext { get; set; }
}
