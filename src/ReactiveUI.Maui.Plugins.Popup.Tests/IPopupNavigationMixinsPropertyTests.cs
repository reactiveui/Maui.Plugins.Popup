// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using CsCheck;
using ReactiveUI.Maui.Plugins.Popup.Tests.Mocks;

namespace ReactiveUI.Maui.Plugins.Popup.Tests;

/// <summary>Property tests for <see cref="IPopupNavigationMixins"/>.</summary>
public sealed class IPopupNavigationMixinsPropertyTests
{
    /// <summary>The number of navigation operations: pop all, pop, push and remove.</summary>
    private const int OperationCount = 4;

    /// <summary>The longest generated sequence.</summary>
    private const int MaxSteps = 12;

    /// <summary>The most subscriptions per observable.</summary>
    private const int MaxSubscriptions = 10;

    /// <summary>The number of pages in the pool.</summary>
    private const int PagePoolSize = 3;

    /// <summary>The animate mode that uses the overload without an animate argument.</summary>
    private const int DefaultMode = 0;

    /// <summary>The animate mode that passes false.</summary>
    private const int DisabledMode = 1;

    /// <summary>The longest generated event script.</summary>
    private const int MaxScript = 40;

    /// <summary>The animate mode that passes true.</summary>
    private const int EnabledMode = 2;

    /// <summary>The push operation.</summary>
    private const int PushOperation = 2;

    /// <summary>The pushing event kind.</summary>
    private const int PushingKind = 2;

    /// <summary>The number of notifications for a value followed by completion.</summary>
    private const int ValueAndCompletion = 2;

    /// <summary>The kind of outcome that completes successfully.</summary>
    private const int SuccessOutcome = 0;

    /// <summary>The kind of outcome that cancels.</summary>
    private const int CancelOutcome = 2;

    /// <summary>The longest generated exception message.</summary>
    private const int MaxMessage = 8;

    /// <summary>The kind of outcome that faults.</summary>
    private const int FaultOutcome = 1;

    /// <summary>The expected method name for each operation.</summary>
    private static readonly string[] MethodNames =
    [
        nameof(IPopupNavigation.PopAllAsync),
        nameof(IPopupNavigation.PopAsync),
        nameof(IPopupNavigation.PushAsync),
        nameof(IPopupNavigation.RemovePageAsync),
    ];

    /// <summary>Building observables makes no calls and every subscription makes exactly one call that forwards its arguments.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task Observables_AreLazyAndForwardEachSubscription()
    {
        var generator = Gen.Select(Gen.Int[0, OperationCount - 1], Gen.Int[0, EnabledMode], Gen.Int[0, PagePoolSize - 1], Gen.Int[0, MaxSubscriptions]).Array[0, MaxSteps];

        await generator.SampleAsync(static async steps =>
        {
            var service = new RecordingPopupNavigation();
            var pages = CreatePages();
            var built = new List<IObservable<Unit>>();
            var expected = new List<(string Method, PopupPage? Page, bool Animate)>();
            foreach (var (operation, mode, pageIndex, _) in steps)
            {
                built.Add(Build(service, operation, mode, pages[pageIndex]));
            }

            var callsAfterBuilding = service.Calls.Count;
            for (var i = 0; i < steps.Length; i++)
            {
                var (operation, mode, pageIndex, subscriptions) = steps[i];
                for (var s = 0; s < subscriptions; s++)
                {
                    await built[i].ToTask();
                    expected.Add((MethodNames[operation], operation >= PushOperation ? pages[pageIndex] : null, mode != DisabledMode));
                }
            }

            using (Assert.Multiple())
            {
                await Assert.That(callsAfterBuilding).IsEqualTo(0);
                await Assert.That(Matches(service.Calls, expected)).IsTrue();
            }
        });
    }

    /// <summary>Success emits one unit then completes, a fault is forwarded as the same exception and a cancelled task becomes a cancellation error.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task Observables_PropagateTaskOutcome()
    {
        var generator = Gen.Select(Gen.Int[0, OperationCount - 1], Gen.Int[SuccessOutcome, CancelOutcome], Gen.String[1, MaxMessage]);

        await generator.SampleAsync(static async (operation, outcome, message) =>
        {
            var service = new RecordingPopupNavigation();
            var failure = new InvalidOperationException(message);
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            service.Outcome = outcome switch
            {
                SuccessOutcome => Task.CompletedTask,
                FaultOutcome => Task.FromException(failure),
                _ => Task.FromCanceled(cancelled.Token),
            };

            var notifications = await Build(service, operation, DefaultMode, new()).Materialize().ToList().ToTask();

            using (Assert.Multiple())
            {
                if (outcome == SuccessOutcome)
                {
                    await Assert.That(notifications.Count).IsEqualTo(ValueAndCompletion);
                    await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.OnNext);
                    await Assert.That(notifications[1].Kind).IsEqualTo(NotificationKind.OnCompleted);
                }
                else
                {
                    await Assert.That(notifications.Count).IsEqualTo(1);
                    await Assert.That(notifications[0].Kind).IsEqualTo(NotificationKind.OnError);
                    if (outcome == FaultOutcome)
                    {
                        await Assert.That(notifications[0].Exception).IsSameReferenceAs(failure);
                    }
                    else
                    {
                        await Assert.That(notifications[0].Exception).IsAssignableTo<OperationCanceledException>();
                    }
                }
            }
        });
    }

    /// <summary>Each event subscriber gets the same argument references, in order, for events of its own kind raised while subscribed, and detaches fully on disposal.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task EventObservables_DeliverOwnKindWhileSubscribedAndDetach()
    {
        // Script step: (action, kind). Action 0 subscribes, 1 disposes the oldest live subscription of that kind, 2 raises.
        var generator = Gen.Select(Gen.Int[0, PushingKind], Gen.Int[0, RecordingPopupNavigation.EventKindCount - 1]).Array[0, MaxScript];

        await generator.SampleAsync(static async script =>
        {
            var service = new RecordingPopupNavigation();
            var page = new PopupPage();
            var live = new List<(int Kind, List<PopupNavigationEventArgs> Received, List<PopupNavigationEventArgs> Expected, IDisposable Subscription)>();
            foreach (var (action, kind) in script)
            {
                if (action == 0)
                {
                    var received = new List<PopupNavigationEventArgs>();
                    live.Add((kind, received, [], ObserveKind(service, kind).Subscribe(received.Add)));
                }
                else if (action == 1)
                {
                    var index = live.FindIndex(entry => entry.Kind == kind);
                    if (index >= 0)
                    {
                        live[index].Subscription.Dispose();
                        live.RemoveAt(index);
                    }
                }
                else
                {
                    var args = new PopupNavigationEventArgs(page, true);
                    service.Raise(kind, args);
                    foreach (var entry in live)
                    {
                        if (entry.Kind == kind)
                        {
                            entry.Expected.Add(args);
                        }
                    }
                }

                foreach (var entry in live)
                {
                    await Assert.That(entry.Received.Count).IsEqualTo(entry.Expected.Count);
                    for (var i = 0; i < entry.Received.Count; i++)
                    {
                        await Assert.That(entry.Received[i]).IsSameReferenceAs(entry.Expected[i]);
                    }
                }
            }

            foreach (var entry in live)
            {
                entry.Subscription.Dispose();
            }

            for (var kind = 0; kind < RecordingPopupNavigation.EventKindCount; kind++)
            {
                await Assert.That(service.HandlerCount(kind)).IsEqualTo(0);
            }
        });
    }

    /// <summary>A null service or page throws eagerly when the observable is built.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task NullArguments_ThrowAtCallTime()
    {
        var generator = Gen.Select(Gen.Int[0, OperationCount - 1], Gen.Int[0, EnabledMode]);

        await generator.SampleAsync(static async (operation, mode) =>
        {
            var service = new RecordingPopupNavigation();
            var nullService = () => Build(null!, operation, mode, new());
            await Assert.That(nullService).Throws<ArgumentNullException>();
            if (operation >= PushOperation)
            {
                var nullPage = () => Build(service, operation, mode, null!);
                await Assert.That(nullPage).Throws<ArgumentNullException>();
            }

            await Assert.That(service.Calls.Count).IsEqualTo(0);
        });
    }

    /// <summary>Builds an observable for an operation.</summary>
    /// <param name="service">The navigation service.</param>
    /// <param name="operation">0 pop all, 1 pop, 2 push, 3 remove.</param>
    /// <param name="mode">0 default animation, 1 false, 2 true.</param>
    /// <param name="page">The page for push and remove.</param>
    /// <returns>The observable.</returns>
    private static IObservable<Unit> Build(IPopupNavigation service, int operation, int mode, PopupPage page) => (operation, mode) switch
    {
        (0, DefaultMode) => service.PopAllPopup(),
        (0, _) => service.PopAllPopup(mode != DisabledMode),
        (1, DefaultMode) => service.PopPopup(),
        (1, _) => service.PopPopup(mode != DisabledMode),
        (PushOperation, DefaultMode) => service.PushPopup(page),
        (PushOperation, _) => service.PushPopup(page, mode != DisabledMode),
        (_, DefaultMode) => service.RemovePopupPage(page),
        _ => service.RemovePopupPage(page, mode != DisabledMode),
    };

    /// <summary>Observes an event kind.</summary>
    /// <param name="service">The navigation service.</param>
    /// <param name="kind">0 popping, 1 popped, 2 pushing, 3 pushed.</param>
    /// <returns>The observable.</returns>
    private static IObservable<PopupNavigationEventArgs> ObserveKind(IPopupNavigation service, int kind) => kind switch
    {
        0 => service.PoppingObservable(),
        1 => service.PoppedObservable(),
        PushingKind => service.PushingObservable(),
        _ => service.PushedObservable(),
    };

    /// <summary>Creates the page pool.</summary>
    /// <returns>The pages.</returns>
    private static PopupPage[] CreatePages() => [new(), new(), new()];

    /// <summary>Compares the recorded call log with the model in order.</summary>
    /// <param name="actual">The recorded calls.</param>
    /// <param name="expected">The modelled calls.</param>
    /// <returns>True when both match element by element with reference equal pages.</returns>
    private static bool Matches(List<(string Method, PopupPage? Page, bool Animate)> actual, List<(string Method, PopupPage? Page, bool Animate)> expected)
    {
        if (actual.Count != expected.Count)
        {
            return false;
        }

        for (var i = 0; i < actual.Count; i++)
        {
            var (method, page, animate) = actual[i];
            var (expectedMethod, expectedPage, expectedAnimate) = expected[i];
            if (method != expectedMethod || !ReferenceEquals(page, expectedPage) || animate != expectedAnimate)
            {
                return false;
            }
        }

        return true;
    }
}
