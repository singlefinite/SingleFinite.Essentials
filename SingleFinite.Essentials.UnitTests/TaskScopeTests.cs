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
public class TaskScopeTests(TestContext testContext)
{
    [TestMethod]
    public async Task Job_Preserves_Original_Failure_When_Exception_Handler_Throws()
    {
        var jobFailure = new InvalidOperationException("Job failed.");
        var handlerFailure = new ArgumentException("Exception handler failed.");
        using var scope = new TaskScope(exceptionHandler: new ThrowingExceptionHandler(handlerFailure));

        var job = scope.Run(() => Task.FromException<int>(jobFailure));

        var exception = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            job.Task.WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken));
        Assert.AreSequenceEqual(
            [jobFailure, handlerFailure],
            exception.InnerExceptions.ToArray()
        );
    }

    [TestMethod]
    public async Task Canceling_A_Job_Does_Not_Report_Expected_Cancellation_As_An_Error()
    {
        var handler = new ExceptionHandlerObserver(handleReturn: true);
        using var scope = new TaskScope(
            dispatcher: new CurrentContextDispatcher(),
            exceptionHandler: handler);
        var job = scope.Run(async () =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, TaskContext.CancellationToken);
            return 42;
        });

        await job.CancelAndJoinAsync().WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken);

        Assert.IsTrue(job.Task.IsCanceled);
        Assert.IsEmpty(handler.Entries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CancelAndJoinAsync_Waits_When_Cancellation_Callback_Throws(bool cancelScope)
    {
        using var scope = new TaskScope();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("Cancellation callback failed.");
        var job = scope.Run(async () =>
        {
            await release.Task;
            return 42;
        });
        var token = cancelScope ? scope.CancellationToken : job.CancellationToken;
        using var registration = token.Register(() => throw failure);

        Task join;
        try
        {
            join = cancelScope ? scope.CancelAndJoinAsync() : job.CancelAndJoinAsync();
            Assert.IsFalse(join.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
        }

        var exception = await Assert.ThrowsExactlyAsync<AggregateException>(() =>
            join.WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken));

        Assert.AreSame(failure, exception.InnerException);
        Assert.IsTrue(job.Task.IsCompleted);
        if (cancelScope)
            Assert.IsTrue(scope.Task.IsCompleted);
    }

    [TestMethod]
    public async Task Scope_Completion_Continuation_Can_Wait_For_Another_Registry_Call()
    {
        using var scope = new TaskScope();
        var continuationResult = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        scope.Task.ConfigureAwait(false).GetAwaiter().UnsafeOnCompleted(() =>
        {
            var submission = Task.Run(() => scope.Run(() => Task.FromResult(42)));
            var completed = Task.WhenAny(submission, Task.Delay(TimeSpan.FromSeconds(3)))
                .GetAwaiter().GetResult();
            continuationResult.SetResult(completed == submission && submission.IsCompletedSuccessfully);
        });

        scope.Cancel();

        Assert.IsTrue(await continuationResult.Task.WaitAsync(
            TimeSpan.FromSeconds(5), testContext.CancellationToken));
    }

    [TestMethod]
    public async Task Scope_Completes_While_Calling_Scheduler_Is_Occupied()
    {
        var schedulers = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default);
        var cancellationToken = testContext.CancellationToken;

        try
        {
            await Task.Factory.StartNew(() =>
            {
                using var scope = new TaskScope(dispatcher: new CurrentContextDispatcher());
                var job = scope.Run(() => Task.FromResult(42));
                Assert.IsTrue(job.Task.IsCompletedSuccessfully);

                scope.Cancel();

                Assert.IsTrue(scope.Task.Wait(TimeSpan.FromSeconds(5), cancellationToken));
            }, cancellationToken, TaskCreationOptions.None, schedulers.ExclusiveScheduler);
        }
        finally
        {
            schedulers.Complete();
        }
    }

    [TestMethod]
    public void Child_Is_Canceled_When_Parent_Is_Cancelled()
    {
        var parentScope = new TaskScope(
            dispatcher: new ThreadPoolDispatcher()
        );
        var childScope = parentScope.CreateChildScope();

        Assert.IsFalse(parentScope.CancellationToken.IsCancellationRequested);
        Assert.IsFalse(childScope.CancellationToken.IsCancellationRequested);

        parentScope.Dispose();

        Assert.IsTrue(parentScope.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(childScope.CancellationToken.IsCancellationRequested);
    }

    [TestMethod]
    public void Parent_Is_Not_Canceled_When_Child_Is_Disposed()
    {
        var parentScope = new TaskScope(
            dispatcher: new ThreadPoolDispatcher()
        );
        var childScope = parentScope.CreateChildScope();

        Assert.IsFalse(parentScope.CancellationToken.IsCancellationRequested);
        Assert.IsFalse(childScope.CancellationToken.IsCancellationRequested);

        ((IDisposable)childScope).Dispose();

        Assert.IsFalse(parentScope.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(childScope.CancellationToken.IsCancellationRequested);
    }

    [TestMethod]
    public async Task Tasks_Are_Not_Run_After_Scope_Is_Canceled()
    {
        var testFlag = false;
        var scope = new TaskScope();

        scope.Cancel();

        var job = scope.Run(
            action: () => testFlag = true
        );

        await Task.Delay(25, testContext.CancellationToken);

        Assert.IsFalse(testFlag);
    }

    [TestMethod]
    public async Task TaskJob_Cancel_Will_Cancel_Task()
    {
        var testFlag = false;
        var scope = new TaskScope(
            dispatcher: new ThreadPoolDispatcher()
        );

        var job = scope.Run(
            function: async () =>
            {
                await Task.Delay(5000, TaskContext.CancellationToken);
                testFlag = true;
            }
        );

        scope.Dispose();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            job.Task.WaitAsync(testContext.CancellationToken)
        );

        Assert.IsFalse(testFlag);
    }

    [TestMethod]
    public async Task TaskJob_Child_Cancel_Will_Not_Cancel_Parents()
    {
        var flag = false;
        var parentScope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );
        var firstChildScope = null as ICancelableTaskScope;
        var firstChildJob = null as ITaskJob;
        var secondChildScope = null as ICancelableTaskScope;
        var secondChildJob = null as ITaskJob;

        var parentJob = parentScope.Run(
            function: async () =>
            {
                firstChildScope = parentScope.CreateChildScope();
                firstChildJob = firstChildScope.Run(
                    function: async () =>
                    {
                        secondChildScope = firstChildScope.CreateChildScope();
                        secondChildJob = secondChildScope.Run(
                            function: async () =>
                            {
                                await Task.Delay(5000, TaskContext.CancellationToken);
                                flag = true;
                            }
                        );

                        await Task.Delay(50, testContext.CancellationToken);
                        secondChildScope.Cancel();
                    }
                );
            }
        );

        await Task.Delay(100, testContext.CancellationToken);

        Assert.IsNotNull(firstChildScope);
        Assert.IsNotNull(firstChildJob);
        Assert.IsNotNull(secondChildScope);
        Assert.IsNotNull(secondChildJob);

        Assert.IsFalse(flag);
        Assert.IsFalse(parentScope.CancellationToken.IsCancellationRequested);
        Assert.IsFalse(firstChildScope.CancellationToken.IsCancellationRequested);
        Assert.IsFalse(firstChildJob.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(secondChildScope.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(secondChildJob.CancellationToken.IsCancellationRequested);
    }

    [TestMethod]
    public async Task TaskJob_Parent_Cancel_Will_Cancel_Children()
    {
        var flag = false;
        var parentScope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );
        var firstChildScope = null as ICancelableTaskScope;
        var firstChildJob = null as ITaskJob;
        var secondChildScope = null as ICancelableTaskScope;
        var secondChildJob = null as ITaskJob;

        var parentJob = parentScope.Run(
            function: async () =>
            {
                firstChildScope = parentScope.CreateChildScope();
                firstChildJob = firstChildScope.Run(
                    function: async () =>
                    {
                        secondChildScope = firstChildScope.CreateChildScope();
                        secondChildJob = secondChildScope.Run(
                            function: async () =>
                            {
                                await Task.Delay(5000, TaskContext.CancellationToken);
                                flag = true;
                            }
                        );
                    }
                );
            }
        );

        await Task.Delay(50, testContext.CancellationToken);
        parentScope.Cancel();

        Assert.IsNotNull(firstChildScope);
        Assert.IsNotNull(firstChildJob);
        Assert.IsNotNull(secondChildScope);
        Assert.IsNotNull(secondChildJob);

        Assert.IsFalse(flag);
        Assert.IsTrue(parentScope.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(firstChildScope.CancellationToken.IsCancellationRequested);
        Assert.IsFalse(firstChildJob.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(secondChildScope.CancellationToken.IsCancellationRequested);
        Assert.IsTrue(secondChildJob.CancellationToken.IsCancellationRequested);
    }

    [TestMethod]
    public async Task TaskJob_HasResult_WhenCompleted()
    {
        var scope = new TaskScope(
            dispatcher: new ThreadPoolDispatcher()
        );

        var job = scope.Run(
            function: async () =>
            {
                await Task.Delay(25, testContext.CancellationToken);
                return 99;
            }
        );

        var result = await job.Task.WaitAsync(testContext.CancellationToken);

        Assert.AreEqual(99, result);
    }

    [TestMethod]
    public async Task TaskScope_UnhandledException_Bubbles_Up()
    {
        var handler = new ExceptionHandlerObserver(handleReturn: true);

        var parentScope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken,
            exceptionHandler: handler
        );
        var childScope = parentScope.CreateChildScope();
        var grandChildScope = childScope.CreateChildScope();

        var job = grandChildScope.Run(() =>
        {
            throw new InvalidOperationException("Example");
        });

        await Task.WhenAny(job.Task);

        Assert.HasCount(1, handler.Entries);
        Assert.IsInstanceOfType<InvalidOperationException>(handler.Entries[0].Exception);
        Assert.AreEqual("Example", handler.Entries[0].Exception?.Message);
    }

    [TestMethod]
    public async Task TaskScope_UnhandledException_Is_Intercepted()
    {
        var parentHandler = new ExceptionHandlerObserver(handleReturn: true);
        var childHandler = new ExceptionHandlerObserver(handleReturn: true);
        var grandChildHandler = new ExceptionHandlerObserver(handleReturn: false);

        var parentScope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken,
            exceptionHandler: parentHandler
        );
        var childScope = parentScope.CreateChildScope(
            exceptionHandler: childHandler
        );
        var grandChildScope = childScope.CreateChildScope(
            exceptionHandler: grandChildHandler
        );

        var job = grandChildScope.Run(() =>
        {
            throw new InvalidOperationException("Example");
        });

        await Task.WhenAny(job.Task);

        Assert.IsEmpty(parentHandler.Entries);

        Assert.HasCount(1, childHandler.Entries);
        Assert.IsInstanceOfType<InvalidOperationException>(childHandler.Entries[0].Exception);
        Assert.AreEqual("Example", childHandler.Entries[0].Exception?.Message);

        Assert.HasCount(1, grandChildHandler.Entries);
        Assert.IsInstanceOfType<InvalidOperationException>(grandChildHandler.Entries[0].Exception);
        Assert.AreEqual("Example", grandChildHandler.Entries[0].Exception?.Message);
    }

    [TestMethod]
    public async Task TaskScope_Cancel_Waits_For_Child_Tasks()
    {
        var signalA = new Signal();
        var signalB = new Signal();
        var parentScope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );
        var childScope = parentScope.CreateChildScope();

        var job1 = parentScope.Run(signalA.WatchAsync);
        var job2 = childScope.Run(signalA.WatchAsync);
        var job3 = childScope.Run(signalB.WatchAsync);

        await Task.Delay(10, testContext.CancellationToken);
        Assert.IsFalse(parentScope.Task.IsCompleted);
        Assert.IsFalse(childScope.Task.IsCompleted);

        parentScope.Cancel();

        await Task.Delay(10, testContext.CancellationToken);
        Assert.IsFalse(parentScope.Task.IsCompleted);
        Assert.IsFalse(childScope.Task.IsCompleted);

        signalA.Set();

        await Task.Delay(10, testContext.CancellationToken);
        Assert.IsFalse(parentScope.Task.IsCompleted);
        Assert.IsFalse(childScope.Task.IsCompleted);

        signalB.Set();

        await parentScope.Task;

        Assert.IsTrue(parentScope.Task.IsCompleted);
        Assert.IsTrue(childScope.Task.IsCompleted);
    }

    [TestMethod]
    public async Task TaskScope_Cancel_Completes_When_A_Callback_Throws()
    {
        using var scope = new TaskScope();
        var callbackException = new InvalidOperationException("Cancellation callback failed.");
        using var registration = scope.CancellationToken.Register(() => throw callbackException);

        var exception = Assert.ThrowsExactly<AggregateException>(scope.Cancel);

        Assert.AreSame(callbackException, exception.InnerException);
        await scope.Task.WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken);

        var job = scope.Run(() => Assert.Fail("A canceled scope should reject new work."));
        Assert.IsTrue(job.Task.IsCanceled);
    }

    [TestMethod]
    public async Task TaskScope_Run_After_Cancel()
    {
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );

        scope.Cancel();

        var job = scope.Run(async () => await Task.Delay(5000, testContext.CancellationToken));

        Assert.IsTrue(job.Task.IsCanceled);
    }

    [TestMethod]
    public async Task TaskScope_Job_Cancel_Signals_Token_And_Waits_For_Delegate()
    {
        using var scope = new TaskScope();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = scope.Run(async () =>
        {
            var token = TaskContext.CancellationToken;
            await release.Task;
            token.ThrowIfCancellationRequested();
            return 0;
        });

        try
        {
            job.Cancel();

            Assert.IsTrue(job.CancellationToken.IsCancellationRequested);
            Assert.IsFalse(job.Task.IsCompleted);

            scope.Cancel();
            Assert.IsFalse(scope.Task.IsCompleted);
        }
        finally
        {
            release.SetResult();
        }

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => job.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.AreEqual(job.CancellationToken, exception.CancellationToken);
        await scope.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task TaskScope_Job_Cancel_Called_Multiple_Times()
    {
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );

        var job = scope.Run(() => { });

        job.Cancel();
        job.Cancel();
        job.Cancel();

        Assert.IsFalse(job.CancellationToken.IsCancellationRequested);
    }

    private sealed class ThrowingExceptionHandler(Exception failure) : IExceptionHandler
    {
        public bool Handle(Exception? exception, string? message = null) => throw failure;
    }

    private class ExceptionHandlerObserver(bool handleReturn) : IExceptionHandler
    {
        public List<Entry> Entries { get; } = [];

        public bool Handle(Exception? exception, string? message = null)
        {
            Entries.Add(new(exception, message));
            return handleReturn;
        }

        public record Entry(Exception? Exception, string? Message);
    }
}
