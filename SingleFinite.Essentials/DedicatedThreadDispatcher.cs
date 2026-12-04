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
public sealed class DedicatedThreadDispatcher :
    TaskDispatcher,
    IDisposable
{
    #region Fields

    /// <summary>
    /// Used to control access to state.
    /// </summary>
    private readonly Lock _stateLock = new();

    /// <summary>
    /// Set to true when this object is disposed.
    /// </summary>
    private bool _isDisposed;

    /// <summary>
    /// The number of currently active dispatches.
    /// </summary>
    private int _activeDispatches;

    /// <summary>
    /// The single thread that dispatched functions will be run on.
    /// </summary>
    private readonly Thread _thread;

    /// <summary>
    /// The blocking queue used to dispatch functions through.
    /// </summary>
    private readonly BlockingCollection<Action> _queue = [];

    #endregion

    #region Constructors

    /// <summary>
    /// Constructor.
    /// </summary>
    public DedicatedThreadDispatcher()
    {
        _thread = new(ThreadStart)
        {
            Name = GetType().FullName
        };
        _thread.Start();
    }

    #endregion

    #region Methods

    /// <summary>
    /// This method is run on the dedicated thread and will execute functions
    /// and actions from the queue until the queue has been completed.
    /// </summary>
    private void ThreadStart()
    {
        SynchronizationContext.SetSynchronizationContext(new WorkerContext(_queue));
        foreach (var action in _queue.GetConsumingEnumerable())
            action();
    }

    /// <inheritdoc/>
    public override Task<TResult> RunAsync<TResult>(
        Func<Task<TResult>> function,
        ITaskScope scope,
        CancellationToken cancellationToken
    )
    {
        var isWorkerThread = Thread.CurrentThread == _thread;
        lock (_stateLock)
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            _activeDispatches++;
        }

        var taskCompletionSource = new TaskCompletionSource<TResult>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var executionContext = isWorkerThread ? null : ExecutionContext.Capture();

        if (isWorkerThread)
            _ = RunDispatchAsync();
        else
            _queue.Add(() => _ = RunDispatchAsync());

        return taskCompletionSource.Task;

        async Task RunDispatchAsync()
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await InvokeWithExecutionContextAsync().ConfigureAwait(false);
                taskCompletionSource.SetResult(result);
            }
            catch (OperationCanceledException exception)
            {
                taskCompletionSource.SetCanceled(exception.CancellationToken);
            }
            catch (Exception exception)
            {
                taskCompletionSource.SetException(exception);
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

        Task<TResult> InvokeWithExecutionContextAsync()
        {
            if (executionContext is null)
                return InvokeInContextAsync();

            Task<TResult>? invocation = null;
            ExecutionContext.Run(executionContext, _ => invocation = InvokeInContextAsync(), null);
            return invocation!;
        }

        async Task<TResult> InvokeInContextAsync()
        {
            // The async boundary keeps the caller's context intact for nested dispatches.
            //
            SetTaskContext(
                scope: scope,
                dispatcher: this,
                cancellationToken: cancellationToken
            );
            return await function().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stop accepting new dispatches and let accepted callbacks finish. Wait
    /// for the worker to exit when called from outside a dispatched callback.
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

        if (Thread.CurrentThread != _thread && !ReferenceEquals(TaskContext.Dispatcher, this))
            _thread.Join();
    }

    /// <summary>
    /// Call while holding _stateLock. Accepted callbacks may still post
    /// continuations.
    /// </summary>
    private void CompleteQueueIfIdle()
    {
        if (_isDisposed && _activeDispatches == 0)
            _queue.CompleteAdding();
    }

    /// <summary>
    /// Custom SynchronizationContext used.
    /// </summary>
    /// <param name="queue">The queue for running actions.</param>
    private sealed class WorkerContext(BlockingCollection<Action> queue) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) =>
            queue.Add(() => callback(state));

        public override SynchronizationContext CreateCopy() => this;
    }

    #endregion
}

