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

namespace SingleFinite.Essentials;

/// <summary>
/// Extension members for the <see cref="AsyncEventHandler"/> delegates.
/// </summary>
public static class AsyncEventHandlerExtensions
{
    /// <summary>
    /// Try to invoke the given handler.
    /// </summary>
    /// <param name="handler">The handler being extended.</param>
    /// <returns>
    /// A task that will complete when all attached callbacks have completed.
    /// If the handler is null a completed task is returned.
    /// </returns>
    public static Task TryInvoke(this AsyncEventHandler? handler)
    {
        if (handler is null)
            return Task.CompletedTask;

        var invocationList = handler.GetInvocationList();

        if (invocationList.Length == 1)
            return handler.Invoke();

        var invocations = invocationList
            .OfType<AsyncEventHandler>()
            .Select(async invocation => await invocation.Invoke());

        return Task.WhenAll(invocations);
    }

    /// <summary>
    /// Try to invoke the given handler.
    /// </summary>
    /// <typeparam name="TArgs">
    /// The type of args passed to the callbacks.
    /// </typeparam>
    /// <param name="handler">The handler being extended.</param>
    /// <param name="args">The args to pass to the callbacks.</param>
    /// <returns>
    /// A task that will complete when all attached callbacks have completed.
    /// If the handler is null a completed task is returned.
    /// </returns>
    public static Task TryInvoke<TArgs>(
        this AsyncEventHandler<TArgs>? handler,
        TArgs args
    )
    {
        if (handler is null)
            return Task.CompletedTask;

        var invocationList = handler.GetInvocationList();

        if (invocationList.Length == 1)
            return handler.Invoke(args);

        var invocations = invocationList
            .OfType<AsyncEventHandler<TArgs>>()
            .Select(async invocation => await invocation.Invoke(args));

        return Task.WhenAll(invocations);
    }
}
