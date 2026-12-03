// MIT License
// Copyright (c) 2026 Single Finite
//
// Permission is hereby granted, free of charge, to any person obtaining a copy 
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights 
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell 
// copies of the Software, and to permit persons to whom the Software is 
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in 
// all copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR 
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, 
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE 
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER 
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

namespace SingleFinite.Essentials.UnitTests;

[TestClass]
public class DebouncerTests(TestContext testContext)
{
    [TestMethod]
    public async Task Debounce_Works_As_Expected()
    {
        var observedNames = new List<string>();
        var debouncer = new Debouncer();

        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken,
            dispatcher: new DedicatedThreadDispatcher()
        );

        debouncer.Debounce(
            action: () => observedNames.Add("One"),
            delay: TimeSpan.FromMilliseconds(100),
            scope: scope
        );

        debouncer.Debounce(
            action: () => observedNames.Add("Two"),
            delay: TimeSpan.FromMilliseconds(100),
            scope: scope
        );

        debouncer.Debounce(
            action: () => observedNames.Add("Three"),
            delay: TimeSpan.FromMilliseconds(100),
            scope: scope
        );

        Assert.IsEmpty(observedNames);

        await Task.Delay(
            delay: TimeSpan.FromMilliseconds(200),
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(1, observedNames);
        Assert.AreEqual("Three", observedNames[0]);
    }

    [TestMethod]
    public async Task Debounce_With_Default_Dispatcher()
    {
        var observedNames = new List<string>();
        var debouncer = new Debouncer();

        debouncer.Debounce(
            action: () => observedNames.Add($"One"),
            delay: TimeSpan.FromMilliseconds(100)
        );

        debouncer.Debounce(
            action: () => observedNames.Add($"Two"),
            delay: TimeSpan.FromMilliseconds(100)
        );

        debouncer.Debounce(
            action: () => observedNames.Add("Three"),
            delay: TimeSpan.FromMilliseconds(100)
        );

        Assert.IsEmpty(observedNames);

        await Task.Delay(
            delay: TimeSpan.FromMilliseconds(200),
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(1, observedNames);
        Assert.AreEqual("Three", observedNames[0]);
    }

    [TestMethod]
    public async Task Cancel_Ends_Debounce()
    {
        var observedNames = new List<string>();
        var debouncer = new Debouncer();

        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken,
            dispatcher: new DedicatedThreadDispatcher()
        );

        debouncer.Debounce(
            action: () => observedNames.Add("One"),
            delay: TimeSpan.FromMilliseconds(100),
            scope: scope
        );

        Assert.IsEmpty(observedNames);

        debouncer.Cancel();

        await Task.Delay(
            delay: TimeSpan.FromMilliseconds(200),
            cancellationToken: testContext.CancellationToken
        );

        Assert.IsEmpty(observedNames);
    }

    [TestMethod]
    public async Task Replacing_Debounce_During_Old_Scope_Cancellation_Keeps_Replacement()
    {
        using var debouncer = new Debouncer();
        using var oldScope = new TaskScope();
        using var newScope = new TaskScope();
        using var releaseCancellation = new ManualResetEventSlim();
        var cancellationStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var replacementRan = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(5);

        debouncer.Debounce(() => Assert.Fail("The replaced callback ran."),
            Timeout.InfiniteTimeSpan, oldScope);

        // Cancellation invokes the newest registration first.
        using var registration = oldScope.CancellationToken.Register(() =>
        {
            cancellationStarted.SetResult();
            releaseCancellation.Wait(
                timeout: timeout,
                cancellationToken: testContext.CancellationToken
            );
        });
        var cancellation = Task.Run(
            action: oldScope.Cancel,
            cancellationToken: testContext.CancellationToken
        );

        try
        {
            await cancellationStarted.Task.WaitAsync(timeout, testContext.CancellationToken);
            debouncer.Debounce(replacementRan.SetResult, TimeSpan.Zero, newScope);
        }
        finally
        {
            releaseCancellation.Set();
        }

        await cancellation.WaitAsync(timeout, testContext.CancellationToken);
        await replacementRan.Task.WaitAsync(timeout, testContext.CancellationToken);
    }

    [TestMethod]
    public async Task Dispose_Ends_Debounce()
    {
        var observedNames = new List<string>();
        var debouncer = new Debouncer();

        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken,
            dispatcher: new DedicatedThreadDispatcher()
        );

        debouncer.Debounce(
            action: () => observedNames.Add("One"),
            delay: TimeSpan.FromMilliseconds(100),
            scope: scope
        );

        Assert.IsEmpty(observedNames);

        (debouncer as IDisposable)?.Dispose();

        await Task.Delay(
            delay: TimeSpan.FromMilliseconds(200),
            cancellationToken: testContext.CancellationToken
        );

        Assert.IsEmpty(observedNames);
    }
}
