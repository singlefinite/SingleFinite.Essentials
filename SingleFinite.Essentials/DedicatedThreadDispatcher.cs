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

using System.Collections.Concurrent;

namespace SingleFinite.Essentials;

/// <summary>
/// Implementation of <see cref="ITaskDispatcher"/> that queues functions on to
/// a dedicated thread.  Normally a platform specific dispatcher should be used
/// to dispatch to the UI thread for that platform.  However, this dispatcher is 
/// useful for unit testing when there is no UI thread provided by the unit 
/// testing framework.
/// </summary>
public sealed class DedicatedThreadDispatcher : TaskDispatcher, IDisposable
{
    #region Fields

    /// <summary>
    /// Controls access to the state of this object.
    /// </summary>
    private readonly Lock _stateLock = new();

    /// <summary>
    /// The queue that holds actions to be executed.
    /// </summary>
    private readonly BlockingCollection<Action> _queue = [];

    /// <summary>
    /// The thread that executes the actions.
    /// </summary>
    private readonly Thread _worker;

    /// <summary>
    /// Set to true when this object has been disposed.
    /// </summary>
    private bool _isDisposed;

    /// <summary>
    /// The number of currently active dispatches in progress.
    /// </summary>
    private int _activeDispatches;

    #endregion

    #region Constructors

    /// <summary>
    /// Starts a dedicated worker with a synchronization context.
    /// </summary>
    public DedicatedThreadDispatcher()
    {
        _worker = new Thread(RunWorker)
        {
            IsBackground = true,
            Name = nameof(DedicatedThreadDispatcher)
        };
        _worker.UnsafeStart();
    }

    #endregion

    #region Methods

    /// <inheritdoc/>
    public override Task<TResult> RunAsync<TResult>(
        Func<Task<TResult>> function,
        ITaskScope scope,
        CancellationToken cancellationToken
    )
    {
        var completion = new TaskCompletionSource<TResult>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var executionContext = ExecutionContext.Capture();

        lock (_stateLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<TResult>(cancellationToken);

            _activeDispatches++;
            _queue.Add(
                item: () =>
                {
                    if (executionContext is null)
                        _ = InvokeAsync();
                    else
                        ExecutionContext.Run(executionContext, state => _ = InvokeAsync(), null);
                },
                cancellationToken: cancellationToken
            );
        }

        return completion.Task;

        async Task InvokeAsync()
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                SetTaskContext(scope, this, cancellationToken);
                completion.SetResult(await function().ConfigureAwait(false));
            }
            catch (OperationCanceledException exception)
            {
                completion.SetCanceled(exception.CancellationToken);
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
            finally
            {
                lock (_stateLock)
                {
                    _activeDispatches--;
                    CompleteQueueIfIdle();
                }
            }
        }
    }

    /// <summary>
    /// Stops accepting dispatches and lets accepted callbacks finish on the
    /// worker. This method returns without waiting for the worker to exit.
    /// </summary>
    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_isDisposed)
                return;

            _isDisposed = true;
            CompleteQueueIfIdle();
        }
    }

    /// <summary>
    /// Executes actions as they come off the queue.
    /// </summary>
    private void RunWorker()
    {
        SynchronizationContext.SetSynchronizationContext(new WorkerContext(this));
        foreach (var action in _queue.GetConsumingEnumerable())
            action();
    }

    /// <summary>
    /// Try to post an action to execute.
    /// </summary>
    /// <param name="action">The action to execute.</param>
    /// <returns>
    /// true if the action was posted or false if the dispatcher has been disposed.
    /// </returns>
    private bool TryPost(Action action)
    {
        lock (_stateLock)
        {
            if (_queue.IsAddingCompleted)
                return false;

            _queue.Add(action);
            return true;
        }
    }

    /// <summary>
    /// Called under _stateLock so admission and shutdown cannot race.
    /// </summary>
    private void CompleteQueueIfIdle()
    {
        if (_isDisposed && _activeDispatches == 0)
            _queue.CompleteAdding();
    }

    #endregion

    #region Types

    /// <summary>
    /// Custom SynchronizationContext.
    /// </summary>
    /// <param name="dispatcher"></param>
    private sealed class WorkerContext(DedicatedThreadDispatcher dispatcher) : SynchronizationContext
    {
        public override SynchronizationContext CreateCopy() => this;

        public override void Post(SendOrPostCallback callback, object? state)
        {
            // Detached continuations can outlive the dispatcher.
            //
            if (!dispatcher.TryPost(() => callback(state)))
                base.Post(callback, state);
        }

        public override void Send(SendOrPostCallback callback, object? state)
        {
            if (Thread.CurrentThread == dispatcher._worker)
            {
                callback(state);
                return;
            }

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            ObjectDisposedException.ThrowIf(
                condition: !dispatcher.TryPost(() =>
                {
                    try
                    {
                        callback(state);
                        completion.SetResult();
                    }
                    catch (Exception exception)
                    {
                        completion.SetException(exception);
                    }
                }),
                instance: dispatcher
            );

            completion.Task.GetAwaiter().GetResult();
        }
    }

    #endregion
}
