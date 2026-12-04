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
public class ThrottlerTests(TestContext testContext)
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task First_Call_Runs_With_A_Long_Limit(bool useAsync)
    {
        var throttler = new Throttler();
        var limit = TimeSpan.FromMinutes(1);
        var calls = 0;

        var first = await InvokeAsync();
        var second = await InvokeAsync();

        Assert.IsFalse(first.IsThrottled);
        Assert.AreEqual(TimeSpan.Zero, first.Elapsed);
        Assert.IsTrue(second.IsThrottled);
        Assert.AreEqual(1, calls);

        Task<ThrottleResult> InvokeAsync() => useAsync
            ? throttler.ThrottleAsync(() =>
            {
                calls++;
                return Task.CompletedTask;
            }, limit)
            : Task.FromResult(throttler.Throttle(() => calls++, limit));
    }

    [TestMethod]
    public async Task Throttle_Limits_Calls_Made()
    {
        var observedItems = new List<string>();
        var throttler = new Throttler();
        var limit = TimeSpan.FromMilliseconds(500);

        throttler.Throttle(
            action: () => observedItems.Add("one"),
            limit: limit
        );

        throttler.Throttle(
            action: () => observedItems.Add("two"),
            limit: limit
        );

        throttler.Throttle(
            action: () => observedItems.Add("three"),
            limit: limit
        );

        await Task.Delay(
            millisecondsDelay: 1000,
            cancellationToken: testContext.CancellationToken
        );

        throttler.Throttle(
            action: () => observedItems.Add("four"),
            limit: limit
        );

        throttler.Throttle(
            action: () => observedItems.Add("five"),
            limit: limit
        );

        throttler.Throttle(
            action: () => observedItems.Add("six"),
            limit: limit
        );

        Assert.HasCount(2, observedItems);
        Assert.AreEqual("one", observedItems[0]);
        Assert.AreEqual("four", observedItems[1]);
    }

    [TestMethod]
    public async Task ThrottleAsync_Limits_Calls_Made()
    {
        var observedItems = new List<string>();
        var throttler = new Throttler();
        var limit = TimeSpan.FromMilliseconds(500);

        await throttler.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("one");
            },
            limit: limit
        );

        await throttler.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("two");
            },
            limit: limit
        );

        await throttler.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("three");
            },
            limit: limit
        );

        await Task.Delay(
            millisecondsDelay: 1000,
            cancellationToken: testContext.CancellationToken
        );

        await throttler.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("four");
            },
            limit: limit
        );

        await throttler.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("five");
            },
            limit: limit
        );

        await throttler.ThrottleAsync(
            func: async () =>
            {
                await Task.Delay(10, testContext.CancellationToken);
                observedItems.Add("six");
            },
            limit: limit
        );

        Assert.HasCount(2, observedItems);
        Assert.AreEqual("one", observedItems[0]);
        Assert.AreEqual("four", observedItems[1]);
    }
}
