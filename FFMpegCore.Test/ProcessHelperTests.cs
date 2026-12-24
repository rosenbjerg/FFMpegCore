using FFMpegCore.Helpers;

namespace FFMpegCore.Test;

[TestClass]
public class ProcessHelperTests
{
    [TestMethod]
    public void CreateStartInfo_RedirectsEveryStream_SoExitDoesNotDependOnTheTerminal()
    {
        var startInfo = ProcessHelper.CreateStartInfo("ffmpeg", "-version");

        Assert.IsTrue(startInfo.RedirectStandardInput);
        Assert.IsTrue(startInfo.RedirectStandardOutput);
        Assert.IsTrue(startInfo.RedirectStandardError);
    }
}
