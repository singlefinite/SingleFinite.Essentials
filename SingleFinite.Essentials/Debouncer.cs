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
/// A debouncer service that uses a timer.
/// </summary>
public sealed class Debouncer : IDisposable
{
    #region Fields

    /// <summary>
    /// The max delay allowed for a debounce.
    /// </summary>
    public static readonly TimeSpan MaxDelay =
        TimeSpan.FromMilliseconds(uint.MaxValue - 1);

    /// <summary>
    /// Holds the dispose state for this object.
    /// </summary>
    private readonly DisposeState _disposeState;

    /// <summary>
    /// Used to synchronize access to the timer.
    /// </summary>
    private readonly Lock _timerLock = new();

    /// <summary>
    /// The timer used to wait for the debounce delay to elapse.
    /// </summary>
    private Timer? _timer = null;

    /// <summary>
    /// Identifies the pending request for both timer and cancellation
    /// callbacks.
    /// </summary>
    private Action? _pendingAction;

    /// <summary>
    /// Registration for scope cancellation listener.
    /// </summary>
    private CancellationTokenRegistration _cancelRegistration;

    /// <summary>
    /// A default scope that can be used.
    /// </summary>
    private readonly TaskScope _defaultScope = new();

    #endregion

    #region Constructors

    /// <summary>
    /// Constructor.
    /// </summary>
    public Debouncer()
    {
        _disposeState = new(
            owner: this,
            onDispose: OnDispose
        );
    }

    #endregion

    #region Methods

    /// <summary>
    /// Debounce the given action.
    /// </summary>
    /// <param name="action">
    /// The action to invoke if a debounce method has not been called before the
    /// given delay has elapsed.
    /// </param>
    /// <param name="delay">
    /// The amount of time to wait before invoking the given action.
    /// </param>
    /// <param name="scope">
    /// The scope that will run the action after the delay has elapsed.
    /// </param>
    /// <param name="dispatcher">
    /// The dispatcher that will run the action after the delay has elapsed.
    /// </param>
    public void Debounce(
        Action action,
        TimeSpan delay,
        ITaskScope? scope = default,
        ITaskDispatcher? dispatcher = default
    ) => Debounce(
        function: () =>
        {
            action();
            return Task.CompletedTask;
        },
        delay: delay,
        scope: scope,
        dispatcher: dispatcher
    );

    /// <summary>
    /// Debounce the given action.
    /// </summary>
    /// <param name="function">
    /// The function to invoke if a debounce method has not been called before
    /// the given delay has elapsed.
    /// </param>
    /// <param name="delay">
    /// The amount of time to wait before invoking the given action.
    /// </param>
    /// <param name="scope">
    /// The scope that will run the action after the delay has elapsed.
    /// </param>
    /// <param name="dispatcher">
    /// The dispatcher that will run the action after the delay has elapsed.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The delay exceeds the timer's maximum delay of 4,294,967,294 milliseconds.
    /// </exception>
    public void Debounce(
        Func<Task> function,
        TimeSpan delay,
        ITaskScope? scope,
        ITaskDispatcher? dispatcher
    )
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(delay, MaxDelay);

        var resolvedScope = scope ?? TaskContext.Scope ?? _defaultScope;
        var resolvedDispatcher = dispatcher;
        if (scope is null && dispatcher is null)
            resolvedDispatcher = new ContinuationDispatcher();

        lock (_timerLock)
        {
            _disposeState.ThrowIfDisposed();
            ClearPending();

            Action pendingAction = () => resolvedScope.Run(
                function: function,
                dispatcher: resolvedDispatcher
            );

            _timer = new(
                callback: OnTimeout,
                state: pendingAction,
                dueTime: delay,
                period: Timeout.InfiniteTimeSpan
            );
            _pendingAction = pendingAction;
            _cancelRegistration = resolvedScope.CancellationToken.Register(
                () => TryClearPending(pendingAction)
            );
        }
    }

    /// <summary>
    /// Cancel a pending debounce if there is one.
    /// </summary>
    public void Cancel()
    {
        lock (_timerLock)
            ClearPending();
    }

    /// <summary>
    /// Call only while holding _timerLock. Unregister avoids waiting on a
    /// cancellation callback that may itself be waiting for the lock.
    /// </summary>
    private void ClearPending()
    {
        _pendingAction = null;
        _timer?.Dispose();
        _timer = null;
        _cancelRegistration.Unregister();
        _cancelRegistration = default;
    }

    /// <summary>
    /// Clear a pending action.
    /// </summary>
    /// <param name="action">
    /// The action to clear if it's currently pending.
    /// </param>
    /// <returns>
    /// true if the action was pending and cleared, false otherwise.
    /// </returns>
    private bool TryClearPending(Action action)
    {
        lock (_timerLock)
        {
            if (!ReferenceEquals(_pendingAction, action))
                return false;

            ClearPending();
            return true;
        }
    }

    /// <summary>
    /// Cancel any pending debounce and dispose of this object.
    /// </summary>
    public void Dispose() => _disposeState.Dispose();

    /// <summary>
    /// Cleanup.
    /// </summary>
    private void OnDispose()
    {
        Cancel();
        _defaultScope.Dispose();
    }

    /// <summary>
    /// The method invoked when a debounce delay has elapsed.
    /// </summary>
    /// <param name="state">The debounce info to process.</param>
    private void OnTimeout(object? state)
    {
        if (state is Action action && TryClearPending(action))
            action();
    }

    #endregion
}
