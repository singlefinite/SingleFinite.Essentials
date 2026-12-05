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
/// Extension members for the <see cref="ICancelableTaskScope"/> interface.
/// </summary>
public static class ICancelableTaskScopeExtensions
{
    extension(ICancelableTaskScope scope)
    {
        /// <summary>
        /// Cancel the scope and wait for the task to complete.
        /// </summary>
        /// <returns>
        /// A task that completes when the scope task completes.
        /// Errors raised while requesting cancellation are propagated after
        /// the scope completes.
        /// </returns>
        public async Task CancelAndJoinAsync()
        {
            try
            {
                scope.Cancel();
            }
            finally
            {
                await Task.WhenAny(scope.Task).ConfigureAwait(false);
            }
        }
    }
}
