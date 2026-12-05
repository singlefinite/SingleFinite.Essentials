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

using System.Runtime.ExceptionServices;

namespace SingleFinite.Essentials.Internal.EventObservers;

/// <summary>
/// Runs observer cleanup and disposal notifications before propagating failures.
/// </summary>
internal static class ObserverDisposal
{
    /// <summary>
    /// Invoke the handler and cleanup actions.
    /// </summary>
    /// <param name="handler">The handler to invoke.</param>
    /// <param name="cleanup">The cleanup actions to invoke.</param>
    /// <exception cref="AggregateException">
    /// Any and all exceptions that occur will be combined into the
    /// AggregateException that is thrown.
    /// </exception>
    internal static void Notify(
        Action? handler,
        IEnumerable<Action>? cleanup = null
    )
    {
        var notifications = handler?.GetInvocationList().Cast<Action>() ?? [];
        List<Exception>? failures = [];

        foreach (var action in (cleanup ?? []).Concat(notifications))
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count == 1)
            ExceptionDispatchInfo.Throw(failures.First());
        if (failures.Count > 0)
            throw new AggregateException(failures);
    }
}
