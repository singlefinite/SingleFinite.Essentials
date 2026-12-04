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
    /// Holds the dispose state for this object.
    /// </summary>
    private readonly DisposeState _disposeState;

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
        _disposeState = new(
            owner: this,
            onDispose: OnDispose
        );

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
        try
        {
            while (!_queue.IsCompleted)
            {
                var action = _queue.Take();
                action();
            }
        }
        catch (InvalidOperationException)
        {
            // Ignore exception thrown when action queue has been completed.
        }
    }

    /// <inheritdoc/>
    public override Task<TResult> RunAsync<TResult>(
        Func<Task<TResult>> function,
        ITaskScope scope,
        CancellationToken cancellationToken
    )
    {
        _disposeState.ThrowIfDisposed();

        if (Thread.CurrentThread == _thread)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return InvokeInContextAsync();
        }

        var taskCompletionSource = new TaskCompletionSource<TResult>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var executionContext = ExecutionContext.Capture();

        _queue.Add(
            item: async () =>
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = await InvokeQueuedAsync().ConfigureAwait(false);
                    taskCompletionSource.SetResult(result);
                }
                catch (OperationCanceledException exception)
                {
                    taskCompletionSource.SetCanceled(exception.CancellationToken);
                }
                catch (Exception ex)
                {
                    taskCompletionSource.SetException(ex);
                }
            },
            cancellationToken: cancellationToken
        );

        return taskCompletionSource.Task;

        Task<TResult> InvokeQueuedAsync()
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

    /// <inheritdoc/>
    public void Dispose() => _disposeState.Dispose();

    /// <summary>
    /// Mark the queue as complete and wait for the dedicated thread to stop
    /// when disposal is called from another thread.
    /// </summary>
    private void OnDispose()
    {
        _queue.CompleteAdding();
        if (Thread.CurrentThread != _thread)
            _thread.Join();
    }

    #endregion
}

