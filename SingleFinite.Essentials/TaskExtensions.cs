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

namespace SingleFinite.Essentials;

/// <summary>
/// Extension members for the <see cref="Task"/> class.
/// </summary>
public static class TaskExtensions
{
    /// <summary>
    /// When more than one exception is thrown this method will return the
    /// exception from the Tasks exception property instead of the thrown task.
    /// This is useful when using with Task.WhenAll to return the
    /// AggregateException.
    /// </summary>
    /// <param name="source">The object to extend.</param>
    /// <returns>
    /// A task that when an exception is thrown will return the exception from
    /// the task instead of the thrown exception.
    /// </returns>
    public static async Task WithTaskException(this Task source)
    {
        try
        {
            await source.ConfigureAwait(false);
        }
        catch
        {
            if (source.Exception is null || source.Exception.InnerExceptions.Count == 1) throw;
            ExceptionDispatchInfo.Capture(source.Exception).Throw();
        }
    }
}
