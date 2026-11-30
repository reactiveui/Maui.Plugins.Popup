// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveUI.Maui.Plugins.Popup.Tests.Mocks;

/// <summary>An IPopupNavigation that logs every call in order, counts event handlers and returns a configurable task.</summary>
internal sealed class RecordingPopupNavigation : IPopupNavigation
{
    /// <summary>The number of event kinds: popping, popped, pushing and pushed.</summary>
    public const int EventKindCount = 4;

    /// <summary>Handlers per event kind.</summary>
    private readonly EventHandler<PopupNavigationEventArgs>?[] _handlers = new EventHandler<PopupNavigationEventArgs>?[EventKindCount];

    /// <inheritdoc/>
    public event EventHandler<PopupNavigationEventArgs>? Popping
    {
        add => _handlers[0] += value;
        remove => _handlers[0] -= value;
    }

    /// <inheritdoc/>
    public event EventHandler<PopupNavigationEventArgs>? Popped
    {
        add => _handlers[1] += value;
        remove => _handlers[1] -= value;
    }

    /// <inheritdoc/>
    public event EventHandler<PopupNavigationEventArgs>? Pushing
    {
        add => _handlers[2] += value;
        remove => _handlers[2] -= value;
    }

    /// <inheritdoc/>
    public event EventHandler<PopupNavigationEventArgs>? Pushed
    {
        add => _handlers[3] += value;
        remove => _handlers[3] -= value;
    }

    /// <summary>Gets the ordered call log of method name, page and animate flag.</summary>
    public List<(string Method, PopupPage? Page, bool Animate)> Calls { get; } = [];

    /// <summary>Gets or sets the task returned from every navigation call.</summary>
    public Task Outcome { get; set; } = Task.CompletedTask;

    /// <inheritdoc/>
    public IReadOnlyList<PopupPage> PopupStack { get; } = new List<PopupPage>();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PopAllAsync(bool animate = true) => Record(nameof(PopAllAsync), null, animate);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PopAsync(bool animate = true) => Record(nameof(PopAsync), null, animate);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task PushAsync(PopupPage page, bool animate = true) => Record(nameof(PushAsync), page, animate);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RemovePageAsync(PopupPage page, bool animate = true) => Record(nameof(RemovePageAsync), page, animate);

    /// <summary>Gets how many handlers are attached to an event kind.</summary>
    /// <param name="kind">The event kind from 0 to 3.</param>
    /// <returns>The handler count.</returns>
    internal int HandlerCount(int kind) => _handlers[kind]?.GetInvocationList().Length ?? 0;

    /// <summary>Raises an event by kind.</summary>
    /// <param name="kind">The event kind from 0 to 3.</param>
    /// <param name="args">The event arguments.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Raise(int kind, PopupNavigationEventArgs args) => _handlers[kind]?.Invoke(this, args);

    /// <summary>Logs a call and returns the configured outcome.</summary>
    /// <param name="method">The method name.</param>
    /// <param name="page">The page argument, if any.</param>
    /// <param name="animate">The animate argument.</param>
    /// <returns>The configured task.</returns>
    private Task Record(string method, PopupPage? page, bool animate)
    {
        Calls.Add((method, page, animate));
        return Outcome;
    }
}
