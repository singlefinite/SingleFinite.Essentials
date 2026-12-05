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
/// A class that is either in the open or closed state and will raise an event 
/// when moving between open and closed.
/// </summary>
public class Transaction
{
    #region Fields

    /// <summary>
    /// The current number of disposable objects returned by the Start method 
    /// that have not been disposed.
    /// </summary>
    private int _pendingCount = 0;

    /// <summary>
    /// Set to true when the transaction is notifying event handlers about a
    /// change.
    /// </summary>
    private bool _isNotifying;

    #endregion

    #region Properties

    /// <summary>
    /// If there are any undisposed objects returned by the Start method this 
    /// property will be true.
    /// </summary>
    public bool IsOpen
    {
        get;
        private set
        {
            if (field == value)
                return;

            field = value;

            _isNotifying = true;
            try
            {
                NotifyTransition(value);
            }
            finally
            {
                _isNotifying = false;
            }
        }
    }

    #endregion

    #region Methods

    private void NotifyTransition(bool isOpen)
    {
        var transition = isOpen ? _openedSource : _closedSource;
        try
        {
            _isOpenChangedSource.Emit(isOpen);
        }
        catch (Exception changeFailure)
        {
            try
            {
                transition.Emit();
            }
            catch (Exception transitionFailure)
            {
                throw new AggregateException(changeFailure, transitionFailure);
            }

            throw;
        }

        transition.Emit();
    }

    /// <summary>
    /// Every time this method is invoked a new disposable object is created and
    /// returned.
    /// This transaction is considered open until all of the disposable objects 
    /// that have been returned by this method have been disposed.
    /// </summary>
    /// <returns>
    /// A disposable that keeps this transaction open until it and any other 
    /// disposable objects returned by this method are disposed.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// The transaction is raising a state change event.
    /// </exception>
    public IDisposable Start()
    {
        if (_isNotifying)
            throw new InvalidOperationException("Start cannot be called in response to a Transaction event.");

        _pendingCount++;
        try
        {
            IsOpen = true;
        }
        catch (Exception openingException)
        {
            try
            {
                Finish();
            }
            catch (Exception rollbackException)
            {
                throw new AggregateException(openingException, rollbackException);
            }

            throw;
        }

        return new ActionOnDispose(Finish);
    }

    /// <summary>
    /// Decrement the open count.
    /// </summary>
    private void Finish()
    {
        _pendingCount--;

        if (_pendingCount < 0)
        {
            throw new InvalidOperationException(
                "The pending count is less than zero."
            );
        }

        if (_pendingCount == 0)
            IsOpen = false;
    }

    #endregion

    #region Events

    /// <summary>
    /// Event that is raised when the IsOpen property changes.
    /// </summary>
    public IEventObservable<bool> IsOpenChanged => _isOpenChangedSource.Observable;
    private readonly EventObservableSource<bool> _isOpenChangedSource = new();

    /// <summary>
    /// Event that is raised when the IsOpen property changes from false to 
    /// true.
    /// </summary>
    public IEventObservable Opened => _openedSource.Observable;
    private readonly EventObservableSource _openedSource = new();

    /// <summary>
    /// Event that is raised when the IsOpen property changes from true to 
    /// false.
    /// </summary>
    public IEventObservable Closed => _closedSource.Observable;
    private readonly EventObservableSource _closedSource = new();

    #endregion
}
