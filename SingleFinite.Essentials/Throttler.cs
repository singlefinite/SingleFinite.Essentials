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
/// A throttling service.
/// </summary>
public sealed class Throttler
{
    #region Fields

    /// <summary>
    /// Holds the date and time of the last action that was invoked through the
    /// throttle method.
    /// </summary>
    private DateTimeOffset? _lastAction;

    #endregion

    #region Methods

    /// <summary>
    /// Throttle the given action.
    /// </summary>
    /// <param name="action">The action to invoke.</param>
    /// <param name="limit">
    /// If the time since the last throttle call is less than this timespan the
    /// action will not be invoked.
    /// </param>
    /// <returns>The throttle result.</returns>
    public ThrottleResult Throttle(
        Action action,
        TimeSpan limit
    )
    {
        var result = CreateThrottleResult(limit);
        if (!result.IsThrottled)
            action();
        return result;
    }

    /// <summary>
    /// Throttle the given func.
    /// </summary>
    /// <param name="func">The func to invoke.</param>
    /// <param name="limit">
    /// If the time since the last throttle call is less than this timespan the
    /// action will not be invoked.
    /// </param>
    /// <returns>The throttle result.</returns>
    public async Task<ThrottleResult> ThrottleAsync(
        Func<Task> func,
        TimeSpan limit
    )
    {
        var result = CreateThrottleResult(limit);
        if (!result.IsThrottled)
            await func();
        return result;
    }

    /// <summary>
    /// Create the throttle result.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The throttle result.</returns>
    private ThrottleResult CreateThrottleResult(TimeSpan limit)
    {
        var now = DateTimeOffset.UtcNow;
        var elapsed = now - _lastAction;

        if (elapsed is { } sinceLastAction && sinceLastAction < limit)
            return new(IsThrottled: true, Elapsed: sinceLastAction);

        _lastAction = now;
        return new(IsThrottled: false, Elapsed: elapsed ?? TimeSpan.Zero);
    }

    #endregion
}
