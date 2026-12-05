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

namespace SingleFinite.Essentials.Internal.EventObservers;

/// <summary>
/// EventObserver that debounces events.
/// </summary>
/// <param name="parent">The parent to this observer.</param>
/// <param name="delay">The delay period for debouncing.</param>
/// <param name="scope">
/// The scope that will be used to invoke the next observers with.
/// </param>
/// <param name="dispatcher">
/// The dispatcher that will be used to invoke the next observers with.
/// </param>
internal class AsyncEventObserverDebounce(
    IAsyncEventObserver parent,
    TimeSpan delay,
    ITaskScope? scope,
    ITaskDispatcher? dispatcher
) : AsyncEventObserverBase(parent), IAsyncEventObserver
{
    #region Fields

    /// <summary>
    /// Debouncer used to debounce.
    /// </summary>
    private readonly Debouncer _debouncer = new();

    /// <summary>
    /// A default scope to use.
    /// </summary>
    private readonly TaskScope _defaultScope = new();

    #endregion

    #region Methods

    /// <summary>
    /// Wait for the configured delay and if no new events have been raised
    /// when the delay period has elapsed, pass the event onto the next
    /// observers.
    /// </summary>
    /// <returns>
    /// This method always returns false since the next event is only raised
    /// after the delay has elapsed.
    /// </returns>
    protected override Task<bool> OnEventAsync()
    {
        _debouncer.Debounce(
            function: () => BranchNext.TryInvoke(),
            delay: delay,
            scope: scope ?? _defaultScope,
            dispatcher: dispatcher
        );

        return Task.FromResult(false);
    }

    /// <summary>
    /// Cleanup.
    /// </summary>
    protected override void OnDispose()
    {
        _debouncer.Dispose();
        _defaultScope.Dispose();
    }

    #endregion

    #region Events

    /// <summary>
    /// This event is raised when an event has been debounced.
    /// </summary>
    public override event AsyncEventHandler? Next
    {
        add => BranchNext += value;
        remove => BranchNext -= value;
    }
    private event AsyncEventHandler? BranchNext;

    #endregion
}

/// <summary>
/// EventObserver that debounces events.
/// </summary>
/// <typeparam name="TArgs">
/// The type of arguments passed with observed events.
/// </typeparam>
/// <param name="parent">The parent to this observer.</param>
/// <param name="delay">The delay period for debouncing.</param>
/// <param name="scope">
/// The scope that will be used to invoke the next observers with.
/// </param>
/// <param name="dispatcher">
/// The dispatcher that will be used to invoke the next observers with.
/// </param>
internal class AsyncEventObserverDebounce<TArgs>(
    IAsyncEventObserver<TArgs> parent,
    TimeSpan delay,
    ITaskScope? scope,
    ITaskDispatcher? dispatcher
) : AsyncEventObserverBase<TArgs>(parent), IAsyncEventObserver<TArgs>
{
    #region Fields

    /// <summary>
    /// Debouncer used to debounce.
    /// </summary>
    private readonly Debouncer _debouncer = new();

    /// <summary>
    /// A default scope to use.
    /// </summary>
    private readonly TaskScope _defaultScope = new();

    #endregion

    #region Methods

    /// <summary>
    /// Wait for the configured delay and if no new events have been raised
    /// when the delay period has elapsed, pass the event onto the next
    /// observers.
    /// </summary>
    /// <param name="args">Arguments passed with the observed event.</param>
    /// <returns>
    /// This method always returns false since the next event is only raised
    /// after the delay has elapsed.
    /// </returns>
    protected override Task<bool> OnEventAsync(TArgs args)
    {
        _debouncer.Debounce(
            function: async () =>
            {
                await Task.WhenAll([
                    BranchNextWithArgs.TryInvoke(args),
                    BranchNext.TryInvoke()
                ]).WithTaskException();
            },
            delay: delay,
            scope: scope ?? _defaultScope,
            dispatcher: dispatcher
        );

        return Task.FromResult(false);
    }

    /// <summary>
    /// Cleanup.
    /// </summary>
    protected override void OnDispose()
    {
        _debouncer.Dispose();
        _defaultScope.Dispose();
    }

    #endregion

    #region Events

    /// <summary>
    /// This event is raised when an event has been debounced.
    /// </summary>
    public override event AsyncEventHandler? Next
    {
        add => BranchNext += value;
        remove => BranchNext -= value;
    }
    private event AsyncEventHandler? BranchNext;

    /// <summary>
    /// This event is raised when an event has been debounced.
    /// </summary>
    public override event AsyncEventHandler<TArgs>? NextWithArgs
    {
        add => BranchNextWithArgs += value;
        remove => BranchNextWithArgs -= value;
    }
    private event AsyncEventHandler<TArgs>? BranchNextWithArgs;

    #endregion
}
