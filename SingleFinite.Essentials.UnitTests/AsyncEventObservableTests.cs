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
public class AsyncEventObservableTests(TestContext testContext)
{
    [TestMethod]
    public async Task EmitAsync_Retains_Failures_From_Typed_And_Parameterless_Handlers()
    {
        var source = new AsyncEventObservableSource<int>();
        IAsyncEventObservable parameterless = source.Observable;
        var typedFailure = new InvalidOperationException("Typed handler failed.");
        var parameterlessFailure = new ArgumentException("Parameterless handler failed.");
        source.Observable.Event += _ => throw typedFailure;
        parameterless.Event += () => throw parameterlessFailure;

        AggregateException? exception = null;
        try
        {
            await source.EmitAsync(42);
        }
        catch (AggregateException ex)
        {
            exception = ex;
        }

        Assert.IsNotNull(exception);
        Assert.AreSequenceEqual(
            [typedFailure, parameterlessFailure],
            exception.InnerExceptions.ToArray(),
            SequenceOrder.InAnyOrder
        );
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Combine_And_Select_Run_Parameterless_Handler_When_Typed_Handler_Throws(bool combine)
    {
        var source = new AsyncEventObservableSource();
        var typedSource = new AsyncEventObservableSource<int>();
        using var observer = combine
            ? AsyncEventObservable.Combine<int>(typedSource.Observable)
            : source.Observable.Observe().Select(() => 42);
        var failure = new InvalidOperationException("Typed handler failed.");
        var parameterlessCalls = 0;
        observer.NextWithArgs += _ => throw failure;
        observer.Next += () =>
        {
            parameterlessCalls++;
            return Task.CompletedTask;
        };

        var emission = combine ? typedSource.EmitAsync(42) : source.EmitAsync();
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            emission.WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken));

        Assert.AreSame(failure, exception);
        Assert.AreEqual(1, parameterlessCalls);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task EmitAsync_Runs_Parameterless_Handler_When_Typed_Handler_Throws(bool throwSynchronously)
    {
        var source = new AsyncEventObservableSource<int>();
        IAsyncEventObservable parameterless = source.Observable;
        var expected = new InvalidOperationException("Typed handler failed.");
        var parameterlessCalls = 0;

        source.Observable.Event += _ => throwSynchronously
            ? throw expected
            : Task.FromException(expected);
        parameterless.Event += () =>
        {
            parameterlessCalls++;
            return Task.CompletedTask;
        };

        var actual = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            source.EmitAsync(42).WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken));

        Assert.AreSame(expected, actual);
        Assert.AreEqual(1, parameterlessCalls);
    }

    [TestMethod]
    public async Task EmitAsync_Starts_Parameterless_Subscriber_While_Typed_Subscriber_Is_Pending()
    {
        var source = new AsyncEventObservableSource<int>();
        IAsyncEventObservable parameterless = source.Observable;
        var releaseTyped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var parameterlessStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timeout = TimeSpan.FromSeconds(5);
        var observedValue = 0;

        source.Observable.Event += value =>
        {
            observedValue = value;
            return releaseTyped.Task;
        };
        parameterless.Event += () =>
        {
            parameterlessStarted.SetResult();
            return Task.CompletedTask;
        };

        var emission = source.EmitAsync(42);
        try
        {
            await parameterlessStarted.Task.WaitAsync(timeout, testContext.CancellationToken);
            Assert.AreEqual(42, observedValue);
            Assert.IsFalse(emission.IsCompleted);
        }
        finally
        {
            releaseTyped.SetResult();
            await emission.WaitAsync(timeout, testContext.CancellationToken);
        }
    }

    [TestMethod]
    public async Task EmitAsync_Waits_For_All_Observers_And_Propagates_Earlier_Failure()
    {
        var source = new AsyncEventObservableSource();
        var firstCallback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidOperationException("First observer failed.");
        var secondInvoked = false;
        using var first = source.Observable.Observe().OnEach(() => firstCallback.Task);
        using var second = source.Observable.Observe().OnEach(() =>
        {
            secondInvoked = true;
            return Task.CompletedTask;
        });

        var emission = source.EmitAsync();
        var completedBeforeFirstObserver = emission.IsCompleted;
        firstCallback.SetException(failure);

        Assert.IsTrue(secondInvoked);
        Assert.IsFalse(completedBeforeFirstObserver);
        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => emission.WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken));
        Assert.AreSame(failure, exception);
    }

    [TestMethod]
    public async Task EmitAsync_With_Args_Invokes_Later_Subscribers_After_Synchronous_Failure()
    {
        var source = new AsyncEventObservableSource<int>();
        var failure = new InvalidOperationException("First subscriber failed.");
        var observed = 0;
        source.Observable.Event += _ => throw failure;
        source.Observable.Event += value =>
        {
            observed = value;
            return Task.CompletedTask;
        };

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => source.EmitAsync(42).WaitAsync(TimeSpan.FromSeconds(5), testContext.CancellationToken));

        Assert.AreSame(failure, exception);
        Assert.AreEqual(42, observed);
    }

    [TestMethod]
    public async Task Observe_Method_Invokes_Callback_When_Event_Raised_Async()
    {
        var observedNumber = 0;
        var observableSource = new AsyncEventObservableSource<int>();
        observableSource.Observable
            .Observe()
            .OnEach(async args =>
            {
                await Task.Run(
                    action: () => observedNumber = args,
                    cancellationToken: testContext.CancellationToken
                );
            });

        Assert.AreEqual(0, observedNumber);

        await observableSource.EmitAsync(81);

        Assert.AreEqual(81, observedNumber);
    }

    [TestMethod]
    public async Task Dispose_Method_Removes_Callback_Async()
    {
        var observedNumber = 0;
        var observableSource = new AsyncEventObservableSource<int>();
        var observer = observableSource.Observable
            .Observe()
            .OnEach(async args =>
            {
                await Task.Run(
                    action: () => observedNumber = args,
                    cancellationToken: testContext.CancellationToken
                );
            });

        Assert.AreEqual(0, observedNumber);

        await observableSource.EmitAsync(81);

        Assert.AreEqual(81, observedNumber);

        observer.Dispose();

        await observableSource.EmitAsync(99);

        Assert.AreEqual(81, observedNumber);
    }

    [TestMethod]
    public async Task Observe_Method_Raises_Event_When_Event_Raised_Async()
    {
        var observedNumber = 0;
        var observableSource = new AsyncEventObservableSource<int>();
        observableSource.Observable.Event += async args =>
        {
            await Task.Run(() => observedNumber = args);
        };

        Assert.AreEqual(0, observedNumber);

        await observableSource.EmitAsync(81);

        Assert.AreEqual(81, observedNumber);
    }

    [TestMethod]
    public async Task Debounce_Runs_AsExpected()
    {
        var observedNames = new List<string>();

        var scope = new TaskScope();

        var observableSource = new AsyncEventObservableSource<ExampleArgs>();
        var observable = observableSource.Observable;

        var observer = observable
            .Observe()
            .Debounce(
                scope: scope,
                delay: TimeSpan.FromSeconds(1)
            )
            .OnEach(args => observedNames.Add(args.Name));

        Assert.IsEmpty(observedNames);

        await observableSource.EmitAsync(new("One", 0));
        await observableSource.EmitAsync(new("Two", 0));
        await observableSource.EmitAsync(new("Three", 0));

        Assert.IsEmpty(observedNames);

        await Task.Delay(
            delay: TimeSpan.FromSeconds(1.1),
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(1, observedNames);
        Assert.AreEqual("Three", observedNames[0]);
    }

    [TestMethod]
    public async Task Combine_Emits_Through()
    {
        var observedNumbers = new List<int>();

        var firstEventObservableSource = new AsyncEventObservableSource<int>();
        var secondEventObservableSource = new AsyncEventObservableSource<int>();
        var combinedEventObserver = AsyncEventObservable.Combine(
            firstEventObservableSource.Observable,
            secondEventObservableSource.Observable
        );

        combinedEventObserver.OnEach(observedNumbers.Add);

        await firstEventObservableSource.EmitAsync(9);
        Assert.HasCount(1, observedNumbers);
        Assert.AreEqual(9, observedNumbers[0]);

        observedNumbers.Clear();

        await secondEventObservableSource.EmitAsync(11);
        Assert.HasCount(1, observedNumbers);
        Assert.AreEqual(11, observedNumbers[0]);
    }

    [TestMethod]
    public async Task Combine_Dispose_Will_Dispose_Combined_EventObservers()
    {
        var observedNumbers = new List<int>();

        var firstEventObservableSource = new AsyncEventObservableSource<int>();
        var secondEventObservableSource = new AsyncEventObservableSource<int>();

        var combinedEventObserver = AsyncEventObservable.Combine(
            firstEventObservableSource.Observable,
            secondEventObservableSource.Observable
        );

        combinedEventObserver.OnEach(observedNumbers.Add);

        combinedEventObserver.Dispose();

        await firstEventObservableSource.EmitAsync(9);
        Assert.IsEmpty(observedNumbers);
    }

    [TestMethod]
    public async Task Combine_Args_With_SubTypes()
    {
        var observedArgs = new List<object?>();

        var firstEventObservableSource = new AsyncEventObservableSource<Parent>();
        var secondEventObservableSource = new AsyncEventObservableSource<Child>();

        var firstCombinedEventObserver = AsyncEventObservable.Combine(
            firstEventObservableSource.Observable,
            secondEventObservableSource.Observable
        );

        firstCombinedEventObserver.OnEach(observedArgs.Add);

        await firstEventObservableSource.EmitAsync(new Parent());
        await secondEventObservableSource.EmitAsync(new Child());

        Assert.HasCount(2, observedArgs);
        Assert.IsInstanceOfType<Parent>(observedArgs[0]);
        Assert.IsInstanceOfType<Child>(observedArgs[1]);

        observedArgs.Clear();
        firstCombinedEventObserver.Dispose();

        var secondCombinedEventObserver = AsyncEventObservable.Combine(
            firstEventObservableSource.Observable,
            secondEventObservableSource.Observable
        );

        secondCombinedEventObserver.OnEach(observedArgs.Add);

        await firstEventObservableSource.EmitAsync(new Parent());
        await secondEventObservableSource.EmitAsync(new Child());

        Assert.HasCount(2, observedArgs);
        Assert.IsInstanceOfType<Parent>(observedArgs[0]);
        Assert.IsInstanceOfType<Child>(observedArgs[1]);

        observedArgs.Clear();
        secondCombinedEventObserver.Dispose();
    }

    [TestMethod]
    public async Task Combine_With_Different_Types()
    {
        var observedCount = 0;

        var firstEventObservableSource = new AsyncEventObservableSource<int>();
        var secondEventObservableSource = new AsyncEventObservableSource<string>();
        var thirdEventobservableSource = new AsyncEventObservableSource();

        var combinedObserver = AsyncEventObservable.Combine(
            firstEventObservableSource.Observable,
            secondEventObservableSource.Observable,
            thirdEventobservableSource.Observable
        );

        combinedObserver.OnEach(() => observedCount++);

        await firstEventObservableSource.EmitAsync(1);

        Assert.AreEqual(1, observedCount);

        await secondEventObservableSource.EmitAsync("hello");

        Assert.AreEqual(2, observedCount);

        await thirdEventobservableSource.EmitAsync();

        Assert.AreEqual(3, observedCount);

        combinedObserver.Dispose();

        await firstEventObservableSource.EmitAsync(2);

        Assert.AreEqual(3, observedCount);
    }

    #region Types

    private record ExampleArgs(
        string Name,
        int Age
    );

    private class Parent
    {
    }

    private class Child : Parent
    {
    }

    #endregion
}
