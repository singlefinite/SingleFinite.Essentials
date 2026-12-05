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
public class TransactionTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Closing_Raises_Closed_Even_When_IsOpenChanged_Throws(bool closedThrows)
    {
        var transaction = new Transaction();
        var changeFailure = new InvalidOperationException("IsOpenChanged handler failed.");
        var closedFailure = new ArgumentException("Closed handler failed.");
        var closedCalls = 0;
        using var changed = transaction.IsOpenChanged.Observe().OnEach(isOpen =>
        {
            if (!isOpen)
                throw changeFailure;
        });
        using var closed = transaction.Closed.Observe().OnEach(() =>
        {
            closedCalls++;
            if (closedThrows)
                throw closedFailure;
        });
        using var transactionHandle = transaction.Start();

        if (closedThrows)
        {
            var exception = Assert.ThrowsExactly<AggregateException>(transactionHandle.Dispose);
            Assert.AreSequenceEqual(
                [changeFailure, closedFailure],
                exception.InnerExceptions.ToArray()
            );
        }
        else
        {
            Assert.AreSame(changeFailure,
                Assert.ThrowsExactly<InvalidOperationException>(transactionHandle.Dispose));
        }

        Assert.IsFalse(transaction.IsOpen);
        Assert.AreEqual(1, closedCalls);
    }

    [TestMethod]
    public void State_Changes_Are_Rejected_During_All_Transaction_Events()
    {
        var transaction = new Transaction();
        var notifications = 0;
        using var openedObserver = transaction.Opened.Observe().OnEach(() => VerifyGuard(true));
        using var closedObserver = transaction.Closed.Observe().OnEach(() => VerifyGuard(false));
        using var changeObserver = transaction.IsOpenChanged.Observe().OnEach(VerifyGuard);

        using (transaction.Start())
            Assert.IsTrue(transaction.IsOpen);

        Assert.IsFalse(transaction.IsOpen);
        Assert.AreEqual(4, notifications);

        void VerifyGuard(bool expectedState)
        {
            Assert.ThrowsExactly<InvalidOperationException>(transaction.Start);
            Assert.AreEqual(expectedState, transaction.IsOpen);
            notifications++;
        }
    }

    [TestMethod]
    public void Start_Rolls_Back_When_Opened_Observer_Throws()
    {
        var transaction = new Transaction();
        var failure = new InvalidOperationException("Opening notification failed.");
        using (transaction.Opened.Observe().OnEach(() => throw failure))
        {
            var exception = Assert.ThrowsExactly<InvalidOperationException>(() => transaction.Start());
            Assert.AreSame(failure, exception);
            Assert.IsFalse(transaction.IsOpen);
        }

        using (transaction.Start())
            Assert.IsTrue(transaction.IsOpen);

        Assert.IsFalse(transaction.IsOpen);
    }

    [TestMethod]
    public void Start_Preserves_Both_Errors_When_Rollback_Notification_Throws()
    {
        var transaction = new Transaction();
        var openingFailure = new InvalidOperationException("Opening notification failed.");
        var closingFailure = new InvalidOperationException("Closing notification failed.");
        using var onOpened = transaction.Opened.Observe().OnEach(() => throw openingFailure);
        using var onClosed = transaction.Closed.Observe().OnEach(() => throw closingFailure);

        var exception = Assert.ThrowsExactly<AggregateException>(() => transaction.Start());

        CollectionAssert.AreEqual(new[] { openingFailure, closingFailure }, exception.InnerExceptions.ToArray());
        Assert.IsFalse(transaction.IsOpen);
    }

    [TestMethod]
    public void Transaction_Stays_Open_Until_All_Disposables_Disposed()
    {
        var transaction = new Transaction();

        Assert.IsFalse(transaction.IsOpen);

        var disposable1 = transaction.Start();

        Assert.IsTrue(transaction.IsOpen);

        var disposable2 = transaction.Start();

        Assert.IsTrue(transaction.IsOpen);

        disposable1.Dispose();

        Assert.IsTrue(transaction.IsOpen);

        disposable2.Dispose();

        Assert.IsFalse(transaction.IsOpen);
    }

    [TestMethod]
    public void Closed_Event_Raised_When_Transaction_Is_Closed()
    {
        var onClosedCount = 0;

        var transaction = new Transaction();
        transaction.Closed
            .Observe()
            .OnEach(() => onClosedCount++);

        Assert.AreEqual(0, onClosedCount);

        var disposable1 = transaction.Start();

        Assert.AreEqual(0, onClosedCount);

        var disposable2 = transaction.Start();

        Assert.AreEqual(0, onClosedCount);

        disposable1.Dispose();

        Assert.AreEqual(0, onClosedCount);

        disposable2.Dispose();

        Assert.AreEqual(1, onClosedCount);
    }

    [TestMethod]
    public void Opened_Event_Raised_When_Transaction_Is_Opened()
    {
        var onOpenCount = 0;

        var transaction = new Transaction();
        transaction.Opened
            .Observe()
            .OnEach(() => onOpenCount++);

        Assert.AreEqual(0, onOpenCount);

        var disposable1 = transaction.Start();

        Assert.AreEqual(1, onOpenCount);

        var disposable2 = transaction.Start();

        Assert.AreEqual(1, onOpenCount);

        disposable1.Dispose();

        Assert.AreEqual(1, onOpenCount);

        disposable2.Dispose();

        Assert.AreEqual(1, onOpenCount);
    }
}
