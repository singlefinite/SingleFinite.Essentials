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
public class ThrottleLatestTests(TestContext testContext)
{
    [TestMethod]
    public async Task Throttle_Rejects_Windows_Above_Timer_Maximum()
    {
        using var throttler = new ThrottlerLatest();
        var maxWindow = TimeSpan.FromMilliseconds(uint.MaxValue - 1);
        var oversizedWindow = maxWindow + TimeSpan.FromMilliseconds(1);
        var calls = 0;

        var syncFailure = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            throttler.Throttle(() => calls++, oversizedWindow));
        var asyncFailure = await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            throttler.ThrottleAsync(CountAsync, oversizedWindow));
        Assert.AreEqual("limit", syncFailure.ParamName);
        Assert.AreEqual("limit", asyncFailure.ParamName);
        Assert.AreEqual(0, calls);

        Assert.IsFalse(throttler.Throttle(() => calls++, maxWindow));
        Assert.IsTrue(await throttler.ThrottleAsync(CountAsync, maxWindow));
        Assert.AreEqual(1, calls);

        Task CountAsync()
        {
            calls++;
            return Task.CompletedTask;
        }
    }

    [TestMethod]
    public async Task Disposed_Throttler_Rejects_Immediate_Callbacks()
    {
        using var throttler = new ThrottlerLatest();
        throttler.Dispose();
        var invoked = false;

        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            throttler.Throttle(() => invoked = true, TimeSpan.Zero));
        await Assert.ThrowsExactlyAsync<ObjectDisposedException>(() =>
            throttler.ThrottleAsync(() =>
            {
                invoked = true;
                return Task.CompletedTask;
            }, TimeSpan.Zero));

        Assert.IsFalse(invoked);
    }

    [TestMethod]
    public async Task Throttle_Invokes_Last_Action()
    {
        var observedItems = new List<string>();
        var dispatcher = new DedicatedThreadDispatcher();
        var throttleLatest = new ThrottlerLatest();
        var limit = TimeSpan.FromMilliseconds(250);

        throttleLatest.Throttle(
            action: () => observedItems.Add("one"),
            limit: limit,
            dispatcher: dispatcher
        );

        throttleLatest.Throttle(
            action: () => observedItems.Add("two"),
            limit: limit,
            dispatcher: dispatcher
        );

        throttleLatest.Throttle(
            action: () => observedItems.Add("three"),
            limit: limit,
            dispatcher: dispatcher
        );

        Assert.HasCount(1, observedItems);
        Assert.AreEqual("one", observedItems[0]);

        await Task.Delay(
            millisecondsDelay: 1000,
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(2, observedItems);
        Assert.AreEqual("one", observedItems[0]);
        Assert.AreEqual("three", observedItems[1]);
    }

    [TestMethod]
    public async Task ThrottleAsync_Invokes_Last_Action()
    {
        var observedItems = new List<string>();
        var dispatcher = new DedicatedThreadDispatcher();
        var throttleLatest = new ThrottlerLatest();
        var limit = TimeSpan.FromMilliseconds(250);

        await throttleLatest.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("one");
            },
            limit: limit,
            dispatcher: dispatcher
        );

        await throttleLatest.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("two");
            },
            limit: limit,
            dispatcher: dispatcher
        );

        await throttleLatest.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("three");
            },
            limit: limit,
            dispatcher: dispatcher
        );

        Assert.HasCount(1, observedItems);
        Assert.AreEqual("one", observedItems[0]);

        await Task.Delay(
            millisecondsDelay: 1000,
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(2, observedItems);
        Assert.AreEqual("one", observedItems[0]);
        Assert.AreEqual("three", observedItems[1]);
    }

    [TestMethod]
    public async Task Throttle_With_Default_Dispatcher_Invokes_Last_Action()
    {
        var observedItems = new List<string>();
        var throttleLatest = new ThrottlerLatest();
        var limit = TimeSpan.FromMilliseconds(250);

        throttleLatest.Throttle(
            action: () => observedItems.Add("one"),
            limit: limit
        );

        throttleLatest.Throttle(
            action: () => observedItems.Add("two"),
            limit: limit
        );

        throttleLatest.Throttle(
            action: () => observedItems.Add("three"),
            limit: limit
        );

        Assert.HasCount(1, observedItems);
        Assert.AreEqual("one", observedItems[0]);

        await Task.Delay(
            millisecondsDelay: 1000,
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(2, observedItems);
        Assert.AreEqual("one", observedItems[0]);
        Assert.AreEqual("three", observedItems[1]);
    }

    [TestMethod]
    public async Task Cancel_Scope_Cancels_Throttle()
    {
        var observedItems = new List<string>();
        var throttleLatest = new ThrottlerLatest();
        var limit = TimeSpan.FromMilliseconds(100);
        var scope = new TaskScope(
            parentCancellationToken: testContext.CancellationToken
        );

        throttleLatest.Throttle(
            action: () => observedItems.Add("one"),
            limit: limit
        );

        scope.Run(() =>
        {
            throttleLatest.Throttle(
                action: () => observedItems.Add("two"),
                limit: limit
            );
        });

        await Task.Delay(
            millisecondsDelay: 10,
            cancellationToken: testContext.CancellationToken
        );

        scope.Cancel();

        await Task.Delay(
            millisecondsDelay: 100,
            cancellationToken: testContext.CancellationToken
        );

        Assert.HasCount(1, observedItems);
        Assert.AreEqual("one", observedItems[0]);
    }
}
