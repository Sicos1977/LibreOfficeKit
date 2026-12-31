using System.Diagnostics;
using System.IO.Pipes;
using LibreOfficeKit;
using LibreOfficeKit.Protocols;

namespace LibreOfficeTest;

[TestClass]
public class WorkerHandleTimeoutTests
{
    [TestMethod]
    public Task PingTimesOutWhenWorkerDoesNotReadThePipe() => WithHungWorkerAsync(async handle =>
    {
        var ping = handle.PingAsync(TimeSpan.FromSeconds(1));

        Assert.AreSame(ping, await Task.WhenAny(ping, Task.Delay(TimeSpan.FromSeconds(10))), "Ping ignored its timeout");
        Assert.IsFalse(await ping);
    });

    [TestMethod]
    public Task ConvertTimeoutKillsTheWorker() => WithHungWorkerAsync(async handle =>
    {
        var request = new ConvertRequest("input.docx", "output.pdf", null, null, null, null);

        await Assert.ThrowsExactlyAsync<LibreOfficeKit.Exceptions.TimeoutException>(
            () => handle.ConvertAsync(request, TimeSpan.FromSeconds(1)).WaitAsync(TimeSpan.FromSeconds(10)));

        // The converter only returns a worker to the pool while it is alive
        Assert.IsFalse(handle.IsAlive);
    });

    private static async Task WithHungWorkerAsync(Func<WorkerHandle, Task> test)
    {
        var pipeName = $"lok_test_{Guid.NewGuid():N}";
        var server = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(), client.ConnectAsync());

        // Stands in for a hung worker: it is alive but never reads its requests
        var startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("ping", "-n 60 127.0.0.1")
            : new ProcessStartInfo("sleep", "60");
        startInfo.CreateNoWindow = true;
        startInfo.RedirectStandardOutput = true;
        var process = Process.Start(startInfo)!;

        var handle = new WorkerHandle(pipeName, process, server);
        try
        {
            await test(handle);
        }
        finally
        {
            handle.Kill();
            client.Close();
            await handle.DisposeAsync();
        }
    }
}
