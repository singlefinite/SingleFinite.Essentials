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
    public async Task Dispatches_Interleave_At_Awaits_And_Resume_On_The_Same_Thread()
    {
        using var dispatcher = new DedicatedThreadDispatcher();
        using var scope = new TaskScope();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var token = testContext.CancellationToken;
        var timeout = TimeSpan.FromSeconds(5);

        var first = dispatcher.RunAsync(async () =>
        {
            var thread = Thread.CurrentThread;
            order.Add("first started");
            await release.Task;
            order.Add("first resumed");
            Assert.AreSame(thread, Thread.CurrentThread);
            Assert.AreSame(dispatcher, TaskContext.Dispatcher);
            return thread;
        }, scope, token);
        var second = dispatcher.RunAsync(() =>
        {
            order.Add("second ran");
            return Task.FromResult(Thread.CurrentThread);
        }, scope, token);

        Thread secondThread;
        try
        {
            secondThread = await second.WaitAsync(timeout, token);
        }
        finally
        {
            dispatcher.Dispose();
            release.SetResult();
        }

        var firstThread = await first.WaitAsync(timeout, token);
        Assert.AreSame(firstThread, secondThread);
        Assert.AreSequenceEqual(["first started", "second ran", "first resumed"], order);
        Assert.ThrowsExactly<ObjectDisposedException>(() =>
            dispatcher.RunAsync(() => Task.FromResult(0), scope, token));
    }
}
