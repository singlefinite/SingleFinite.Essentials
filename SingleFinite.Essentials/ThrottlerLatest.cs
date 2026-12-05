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
/// This class is similiar to the <see cref="Throttler"/> class but it differs
/// in that it will invoke the last throttled action after the limit time
/// elapses and a new call has not been made in that time.  This can be thought
/// off as a throttler that has a buffer size of 1.
/// </summary>
public sealed class ThrottlerLatest : IDisposable
{
    #region Fields

    /// <summary>
    /// The max window supported for throttle.
    /// </summary>
    private static readonly TimeSpan s_maxThrottleWindow =
        TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>
    /// Used for throttling.
    /// </summary>
    private readonly Throttler _throttler = new();

    /// <summary>
    /// Use for debouncing.
    /// </summary>
    private readonly Debouncer _debouncer = new();

    /// <summary>
    /// The dispose state for this object.
    /// </summary>
    private readonly DisposeState _disposeState;

    #endregion

    /// <summary>
    /// Creates a throttler that keeps the latest throttled callback.
    /// </summary>
    public ThrottlerLatest()
    {
        _disposeState = new(
            owner: this,
            onDispose: _debouncer.Dispose
        );
    }

    #region Methods

    /// <summary>
    /// Throttle the given action.
    /// </summary>
    /// <param name="action">The action to invoke.</param>
    /// <param name="limit">
    /// If the time since the last throttle call is less than this timespan the
    /// action will not be invoked until after the time has elapsed if there are
    /// no new calls within that time.
    /// </param>
    /// <param name="scope">
    /// The scope that will run the latest throttled action.
    /// </param>
    /// <param name="dispatcher">
    /// The dispatcher that will run the latest throttled action.
    /// </param>
    /// <returns>
    /// true if the action was not invoked.
    /// false if the action was invoked.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The limit exceeds the timer's maximum delay of 4,294,967,294 milliseconds.
    /// </exception>
    public bool Throttle(
        Action action,
        TimeSpan limit,
        ITaskScope? scope = default,
        ITaskDispatcher? dispatcher = default
    )
    {
        _disposeState.ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, Debouncer.MaxDelay);
        _debouncer.Cancel();

        var result = _throttler.Throttle(action, limit);
        if (result.IsThrottled)
        {
            _debouncer.Debounce(
                action: () => Throttle(action, limit, scope, dispatcher),
                delay: limit - result.Elapsed,
                scope: scope,
                dispatcher: dispatcher
            );

            return true;
        }

        return false;
    }

    /// <summary>
    /// Throttle the given func.
    /// </summary>
    /// <param name="func">The func to invoke.</param>
    /// <param name="limit">
    /// If the time since the last throttle call is less than this timespan the
    /// action will not be invoked until after the time has elapsed if there are
    /// no new calls within that time.
    /// </param>
    /// <param name="scope">
    /// The scope that will run the latest throttled func.
    /// </param>
    /// <param name="dispatcher">
    /// The dispatcher that will run the latest throttled func.
    /// </param>
    /// <returns>
    /// true if the func was not invoked.
    /// false if the func was invoked.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The limit exceeds the timer's maximum delay of 4,294,967,294 milliseconds.
    /// </exception>
    public async Task<bool> ThrottleAsync(
        Func<Task> func,
        TimeSpan limit,
        ITaskScope? scope = default,
        ITaskDispatcher? dispatcher = default
    )
    {
        _disposeState.ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, Debouncer.MaxDelay);
        _debouncer.Cancel();

        var result = await _throttler.ThrottleAsync(func, limit);
        if (result.IsThrottled)
        {
            _debouncer.Debounce(
                function: () => ThrottleAsync(func, limit, scope, dispatcher),
                delay: limit - result.Elapsed,
                scope: scope,
                dispatcher: dispatcher
            );

            return true;
        }

        return false;
    }

    /// <summary>
    /// Cancel any pending action and dispose of this object.
    /// </summary>
    public void Dispose() => _disposeState.Dispose();

    #endregion
}
