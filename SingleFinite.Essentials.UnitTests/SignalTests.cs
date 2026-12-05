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
public class SignalTests(TestContext testContext)
{
    [TestMethod]
    public async Task Concurrent_Resets_Keep_All_Watchers_On_The_Same_Signal()
    {
        const int attempts = 512;
        var signal = new Signal();
        var cancellationToken = testContext.CancellationToken;
        using var barrier = new Barrier(2);
        var firstWatch = new Task[attempts];
        var secondWatch = new Task[attempts];
        signal.Set();

        var resetter = Task.Factory.StartNew(
            () => ResetAndWatch(firstWatch),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );
        ResetAndWatch(secondWatch);
        await resetter.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            Assert.AreSame(firstWatch[attempt], secondWatch[attempt]);
            Assert.IsTrue(firstWatch[attempt].IsCompletedSuccessfully);
        }

        void ResetAndWatch(Task[] watches)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                Synchronize();
                signal.Reset();
                watches[attempt] = signal.WatchAsync();
                Synchronize();
                signal.Set();
                Synchronize();
            }
        }

        void Synchronize()
        {
            if (!barrier.SignalAndWait(TimeSpan.FromSeconds(5), cancellationToken))
                throw new TimeoutException("The reset workers did not meet at the barrier.");
        }
    }

    [TestMethod]
    public async Task Set_Returns_While_A_Watcher_Continuation_Is_Blocked()
    {
        var signal = new Signal();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationToken = testContext.CancellationToken;
        var timeout = TimeSpan.FromSeconds(5);
        var watcher = WatchAndBlockAsync();
        var setter = Task.Run(signal.Set, cancellationToken);

        try
        {
            await entered.Task.WaitAsync(timeout, cancellationToken);
            await setter.WaitAsync(timeout, cancellationToken);
            Assert.IsFalse(watcher.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        await watcher.WaitAsync(timeout, cancellationToken);

        async Task WatchAndBlockAsync()
        {
            await signal.WatchAsync().ConfigureAwait(false);
            entered.SetResult();
            release.Task.GetAwaiter().GetResult();
        }
    }
}
