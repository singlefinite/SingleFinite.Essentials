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
public class DedicatedThreadDispatcherTests(TestContext testContext)
{
    [TestMethod]
    public async Task RunAsync_Resumes_Callback_On_The_Dedicated_Thread()
    {
        using var dispatcher = new DedicatedThreadDispatcher();
        using var scope = new TaskScope();
        var cancellationToken = testContext.CancellationToken;

        var dispatch = dispatcher.RunAsync(async () =>
        {
            var worker = Thread.CurrentThread;
            await Task.Yield();
            return (worker, resumed: Thread.CurrentThread);
        }, scope, cancellationToken);

        var (worker, resumed) = await dispatch.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        Assert.AreSame(worker, resumed);
    }

    [TestMethod]
    public async Task Queued_Dispatch_Flows_Execution_Context_Per_Call()
    {
        using var dispatcher = new DedicatedThreadDispatcher();
        using var scope = new TaskScope();
        var ambient = new AsyncLocal<string?>();
        var cancellationToken = testContext.CancellationToken;
        var timeout = TimeSpan.FromSeconds(5);

        ambient.Value = "first";
        var first = dispatcher.RunAsync(ReadAmbientAsync, scope, cancellationToken);
        ambient.Value = "second";
        var second = dispatcher.RunAsync(ReadAmbientAsync, scope, cancellationToken);

        Assert.AreEqual(("first", "first"), await first.WaitAsync(timeout, cancellationToken));
        Assert.AreEqual(("second", "second"), await second.WaitAsync(timeout, cancellationToken));
        Assert.AreEqual("second", ambient.Value);

        async Task<(string?, string?)> ReadAmbientAsync()
        {
            var beforeAwait = ambient.Value;
            await Task.Yield();
            return (beforeAwait, ambient.Value);
        }
    }

    [TestMethod]
    public async Task Nested_Dispatch_Uses_Its_Own_Context_And_Preserves_Outer_Context()
    {
        using var dispatcher = new DedicatedThreadDispatcher();
        using var outerScope = new TaskScope();
        using var innerScope = new TaskScope();
        using var innerCancellation = new CancellationTokenSource();
        var outerToken = outerScope.CancellationToken;
        var innerToken = innerCancellation.Token;

        var dispatch = dispatcher.RunAsync(
            function: async () =>
            {
                var nested = dispatcher.RunAsync(async () =>
                {
                    Assert.AreSame(innerScope, TaskContext.Scope);
                    Assert.AreEqual(innerToken, TaskContext.CancellationToken);
                    Assert.AreSame(dispatcher, TaskContext.Dispatcher);
                    await Task.Yield();
                    Assert.AreSame(innerScope, TaskContext.Scope);
                    Assert.AreEqual(innerToken, TaskContext.CancellationToken);
                    return 42;
                }, innerScope, innerToken);

                Assert.AreSame(outerScope, TaskContext.Scope);
                Assert.AreEqual(outerToken, TaskContext.CancellationToken);
                var result = await nested;
                Assert.AreSame(outerScope, TaskContext.Scope);
                Assert.AreEqual(outerToken, TaskContext.CancellationToken);
                return result;
            },
            scope: outerScope,
            cancellationToken: outerToken
        );

        Assert.AreEqual(42, await dispatch.WaitAsync(
            TimeSpan.FromSeconds(5), testContext.CancellationToken));
    }

    [TestMethod]
    public async Task RunAsync_Canceled_While_Queued_Skips_Delegate()
    {
        using var scope = new TaskScope();
        using var releaseWorker = new ManualResetEventSlim();
        using var cancellation = new CancellationTokenSource();
        using var dispatcher = new DedicatedThreadDispatcher();
        var timeout = TimeSpan.FromSeconds(5);
        var invoked = false;

        var blockingDispatch = dispatcher.RunAsync(
            function: () => Task.FromResult(releaseWorker.Wait(timeout)),
            scope: scope,
            cancellationToken: testContext.CancellationToken
        );
        Task<int> queuedDispatch;
        try
        {
            queuedDispatch = dispatcher.RunAsync(
                function: () =>
                {
                    invoked = true;
                    return Task.FromResult(42);
                },
                scope: scope,
                cancellationToken: cancellation.Token
            );
            cancellation.Cancel();
        }
        finally
        {
            releaseWorker.Set();
        }

        Assert.IsTrue(await blockingDispatch.WaitAsync(timeout, testContext.CancellationToken));
        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => queuedDispatch.WaitAsync(timeout, testContext.CancellationToken));
        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
        Assert.IsTrue(queuedDispatch.IsCanceled);
        Assert.IsFalse(invoked);
    }

    [TestMethod]
    public void Run_Method_Is_Thread_Safe_And_Does_Not_Deadlock()
    {
        var counter = 0;
        var loopCount = 10;
        var runPerLoopCount = 10;
        var handles = new List<List<EventWaitHandle>>();
        var nameSet = new HashSet<string?>();
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );

        // Create handles
        //
        for (var loopIndex = 0; loopIndex < loopCount; loopIndex++)
        {
            var list = new List<EventWaitHandle>();
            handles.Add(list);

            for (var runIndex = 0; runIndex < runPerLoopCount; runIndex++)
                list.Add(new(false, EventResetMode.ManualReset));
        }

        using var dispatcher = new DedicatedThreadDispatcher();

        // Launch tasks
        //
        handles.ForEach(list =>
        {
            list.ForEach(handle =>
            {
                Task.Run(
                    function: async () =>
                    {
                        await dispatcher.RunAsync(
                            function: () =>
                            {
                                counter++;
                                nameSet.Add(Thread.CurrentThread.Name);
                                return Task.FromResult(0);
                            },
                            scope: scope,
                            cancellationToken: testContext.CancellationToken
                        );
                        handle.Set();
                    },
                    cancellationToken: testContext.CancellationToken
                );
            });
        });

        // Wait for handles
        //
        handles.ForEach(list =>
        {
            list.ForEach(handle =>
            {
                handle.WaitOne();
            });
        });

        Assert.AreEqual(loopCount * runPerLoopCount, counter);
        Assert.HasCount(1, nameSet);
        Assert.AreEqual("SingleFinite.Essentials.DedicatedThreadDispatcher", nameSet.First());
    }

    [TestMethod]
    public async Task Run_Method_Propogates_Exceptions_Correctly_When_Thrown()
    {
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );

        // Make sure an uncaught exception doesn't bring down the app.
        //
        _ = scope.Dispatcher.RunAsync(
            function: () =>
            {
                throw new InvalidOperationException();
#pragma warning disable CS0162 // Unreachable code detected
                return Task.FromResult(0);
#pragma warning restore CS0162 // Unreachable code detected
            },
            scope: scope,
            cancellationToken: testContext.CancellationToken
        );

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () =>
            {
                await scope.Dispatcher.RunAsync(
                    function: () =>
                    {
                        throw new InvalidOperationException();
#pragma warning disable CS0162 // Unreachable code detected
                        return Task.FromResult(0);
#pragma warning restore CS0162 // Unreachable code detected
                    },
                    scope: scope,
                    cancellationToken: testContext.CancellationToken
                );
            }
        );
    }

    [TestMethod]
    public async Task Run_Method_Throws_If_Disposed()
    {
        var count = 0;
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );
        using var dispatcher = new DedicatedThreadDispatcher();

        dispatcher.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => dispatcher.RunAsync(
                function: () =>
                {
                    count++;
                    return Task.FromResult(0);
                },
                scope: scope,
                cancellationToken: testContext.CancellationToken
            )
        );
        Assert.AreEqual(0, count);

        // Make sure multiple calls to dispose don't cause an exception.
        //
        dispatcher.Dispose();
    }

    [TestMethod]
    public async Task Dispose_From_Dispatched_Callback_Allows_Callback_To_Complete()
    {
        using var scope = new TaskScope();
        using var dispatcher = new DedicatedThreadDispatcher();

        var task = dispatcher.RunAsync(
            function: async () =>
            {
                // Allow the test process to exit if the self-join regresses.
                //
                Thread.CurrentThread.IsBackground = true;
                var worker = Thread.CurrentThread;
                dispatcher.Dispose();
                await Task.Yield();
                Assert.AreSame(worker, Thread.CurrentThread);
                return 42;
            },
            scope: scope,
            cancellationToken: testContext.CancellationToken
        );

        Assert.AreEqual(42, await task.WaitAsync(
            TimeSpan.FromSeconds(5), testContext.CancellationToken));
    }

    [TestMethod]
    public async Task Run_Method_Supports_Nested_Invokation()
    {
        var count = 0;
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );
        using var dispatcher = new DedicatedThreadDispatcher();

        await dispatcher.RunAsync(
            function: () => dispatcher.RunAsync(
                function: () => dispatcher.RunAsync(
                    function: async () =>
                    {
                        await Task.Delay(
                            millisecondsDelay: 25,
                            cancellationToken: testContext.CancellationToken
                        );
                        count++;
                        return 0;
                    },
                    scope: scope,
                    cancellationToken: testContext.CancellationToken
                ),
                scope: scope,
                cancellationToken: testContext.CancellationToken
            ),
            scope: scope,
            cancellationToken: testContext.CancellationToken
        );

        Assert.AreEqual(1, count);
    }
}
