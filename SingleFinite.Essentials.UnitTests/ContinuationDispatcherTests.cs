namespace SingleFinite.Essentials.UnitTests;

[TestClass]
public class ContinuationDispatcherTests
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task RunAsync_WithCanceledToken_ReturnsCanceledTask()
    {
        using var scope = new TaskScope();
        var dispatcher = new ContinuationDispatcher();
        var token = new CancellationToken(canceled: true);
        var invoked = false;

        var task = dispatcher.RunAsync(
            function: () =>
            {
                invoked = true;
                return Task.FromResult(0);
            },
            scope: scope,
            cancellationToken: token
        );

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => task.WaitAsync(
                timeout: TimeSpan.FromSeconds(5),
                cancellationToken: TestContext.CancellationToken
            )
        );
        Assert.AreEqual(token, exception.CancellationToken);
        Assert.IsTrue(task.IsCanceled);
        Assert.IsFalse(invoked);
    }
}
