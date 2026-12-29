[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace FFMpegCore.Test;

[TestClass]
public class AssemblySetup
{
    // Don't lower this to the processor count: MSTest's workers block that many pool threads, and pipe tests then time out
    private const int MinWorkerThreads = 64;

    [AssemblyInitialize]
    public static void ReserveThreadPoolThreads(TestContext context)
    {
        ThreadPool.GetMinThreads(out var minWorker, out var minIo);
        ThreadPool.SetMinThreads(Math.Max(minWorker, MinWorkerThreads), minIo);
    }
}
