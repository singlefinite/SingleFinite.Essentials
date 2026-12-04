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
public class DisposeStateTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Dispose_Signals_Token_When_Cleanup_Or_Observer_Throws(bool failInCleanup)
    {
        var failure = new InvalidOperationException("Disposal failed.");
        using var disposeState = new DisposeState(new ExampleDisposable(), onDispose: () =>
        {
            if (failInCleanup)
                throw failure;
        });
        using var observer = disposeState.Disposed.Observe().OnEach(() => throw failure);
        var token = disposeState.CancellationToken;

        var exception = Assert.ThrowsExactly<InvalidOperationException>(disposeState.Dispose);

        Assert.AreSame(failure, exception);
        Assert.IsTrue(disposeState.IsDisposed);
        Assert.IsTrue(token.IsCancellationRequested);
    }

    [TestMethod]
    public void Dispose_Preserves_Cleanup_And_Cancellation_Errors()
    {
        var cleanupFailure = new InvalidOperationException("Cleanup failed.");
        var cancellationFailure = new InvalidOperationException("Cancellation callback failed.");
        using var disposeState = new DisposeState(new ExampleDisposable(), onDispose: () => throw cleanupFailure);
        var token = disposeState.CancellationToken;
        using var registration = token.Register(() => throw cancellationFailure);

        var exception = Assert.ThrowsExactly<AggregateException>(disposeState.Dispose);

        CollectionAssert.AreEqual(
            new[] { cleanupFailure, cancellationFailure }, exception.Flatten().InnerExceptions.ToArray());
        Assert.IsTrue(token.IsCancellationRequested);
    }

    [TestMethod]
    public void ThrowIfDisposed_Throws_If_Disposed()
    {
        var disposeState = new DisposeState(new ExampleDisposable());

        disposeState.ThrowIfDisposed();

        disposeState.Dispose();

        var ex = Assert.Throws<ObjectDisposedException>(
            disposeState.ThrowIfDisposed
        );

        Assert.Contains(typeof(ExampleDisposable).FullName ?? "", ex.Message);
    }

    [TestMethod]
    public void IsDisposed_Changes_When_Disposed()
    {
        var observedIsChangedCount = 0;

        var disposeState = new DisposeState(new ExampleDisposable());
        disposeState.Disposed
            .Observe()
            .OnEach(() => observedIsChangedCount++);

        Assert.IsFalse(disposeState.IsDisposed);
        Assert.AreEqual(0, observedIsChangedCount);
        Assert.IsFalse(disposeState.CancellationToken.IsCancellationRequested);

        disposeState.Dispose();

        Assert.IsTrue(disposeState.IsDisposed);
        Assert.AreEqual(1, observedIsChangedCount);
        Assert.IsTrue(disposeState.CancellationToken.IsCancellationRequested);

        disposeState.Dispose();

        Assert.IsTrue(disposeState.IsDisposed);
        Assert.AreEqual(1, observedIsChangedCount);
        Assert.IsTrue(disposeState.CancellationToken.IsCancellationRequested);
    }

    private sealed class ExampleDisposable
    {
    }
}
