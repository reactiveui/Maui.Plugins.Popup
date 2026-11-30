// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using CsCheck;
using Mopups.Services;
using ReactiveUI.Maui.Plugins.Popup.Tests.Mocks;

namespace ReactiveUI.Maui.Plugins.Popup.Tests;

/// <summary>Property tests for <see cref="INavigationMixins"/>.</summary>
public sealed class INavigationMixinsPropertyTests
{
    /// <summary>The number of navigation operations: pop all, pop, push and remove.</summary>
    private const int OperationCount = 4;

    /// <summary>The most recording instances.</summary>
    private const int MaxInstances = 4;

    /// <summary>The longest generated script.</summary>
    private const int MaxSteps = 30;

    /// <summary>The number of observables built per run.</summary>
    private const int MaxObservables = 5;

    /// <summary>The push operation.</summary>
    private const int PushOperation = 2;

    /// <summary>The animate mode that uses the overload without an animate argument.</summary>
    private const int DefaultMode = 0;

    /// <summary>The animate mode that passes false.</summary>
    private const int DisabledMode = 1;

    /// <summary>The animate mode that passes true.</summary>
    private const int EnabledMode = 2;

    /// <summary>The pushing event kind.</summary>
    private const int PushingKind = 2;

    /// <summary>The thread count for generators that swap the process-wide popup service, which parallel samples would race on.</summary>
    private const int SingleThread = 1;

    /// <summary>The expected method name for each operation.</summary>
    private static readonly string[] MethodNames =
    [
        nameof(IPopupNavigation.PopAllAsync),
        nameof(IPopupNavigation.PopAsync),
        nameof(IPopupNavigation.PushAsync),
        nameof(IPopupNavigation.RemovePageAsync),
    ];

    /// <summary>Each subscription calls the instance that is current at that moment and no other instance.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task Operations_ResolveInstanceAtSubscriptionTime()
    {
        var generator = Gen.Select(
            Gen.Int[1, MaxInstances],
            Gen.Select(Gen.Int[0, OperationCount - 1], Gen.Int[0, EnabledMode]).Array[1, MaxObservables],
            Gen.Select(Gen.Int[0, MaxInstances - 1], Gen.Int[0, MaxObservables - 1]).Array[0, MaxSteps]);

        await SampleSerially(generator, static async args =>
        {
            var (instanceCount, observableSpecs, script) = args;
            var instances = new RecordingPopupNavigation[instanceCount];
            var expected = new List<(string Method, PopupPage? Page, bool Animate)>[instanceCount];
            for (var i = 0; i < instanceCount; i++)
            {
                instances[i] = new();
                expected[i] = [];
            }

            var page = new PopupPage();
            MopupService.SetInstance(instances[0]);
            var navigation = new TestNavigation();
            var built = new List<IObservable<Unit>>();
            foreach (var (operation, mode) in observableSpecs)
            {
                built.Add(Build(navigation, operation, mode, page));
            }

            var callsAfterBuilding = TotalCalls(instances);
            foreach (var (swapTarget, observableIndex) in script)
            {
                var current = swapTarget % instanceCount;
                MopupService.SetInstance(instances[current]);
                var (operation, mode) = observableSpecs[observableIndex % observableSpecs.Length];
                await built[observableIndex % observableSpecs.Length].ToTask();
                expected[current].Add((MethodNames[operation], operation >= PushOperation ? page : null, mode != DisabledMode));
            }

            await Assert.That(callsAfterBuilding).IsEqualTo(0);
            for (var i = 0; i < instanceCount; i++)
            {
                await Assert.That(Matches(instances[i].Calls, expected[i])).IsTrue();
            }
        });
    }

    /// <summary>An event subscription made through INavigation stays attached to the instance current when it subscribed.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task EventObservables_StayAttachedToInstanceCurrentAtSubscription()
    {
        var generator = Gen.Select(Gen.Int[0, RecordingPopupNavigation.EventKindCount - 1], Gen.Int[0, MaxObservables], Gen.Int[0, MaxObservables]);

        await SampleSerially(generator, static async sample =>
        {
            var (kind, raisesOnOld, raisesOnNew) = sample;
            var oldInstance = new RecordingPopupNavigation();
            var newInstance = new RecordingPopupNavigation();
            var page = new PopupPage();
            MopupService.SetInstance(oldInstance);
            var received = new List<PopupNavigationEventArgs>();
            var navigation = new TestNavigation();
            var subscription = ObserveKind(navigation, kind).Subscribe(received.Add);
            MopupService.SetInstance(newInstance);

            var sent = new List<PopupNavigationEventArgs>();
            for (var i = 0; i < raisesOnOld; i++)
            {
                var args = new PopupNavigationEventArgs(page, true);
                sent.Add(args);
                oldInstance.Raise(kind, args);
            }

            for (var i = 0; i < raisesOnNew; i++)
            {
                newInstance.Raise(kind, new(page, false));
            }

            using (Assert.Multiple())
            {
                await Assert.That(received.Count).IsEqualTo(raisesOnOld);
                for (var i = 0; i < sent.Count; i++)
                {
                    await Assert.That(received[i]).IsSameReferenceAs(sent[i]);
                }

                await Assert.That(oldInstance.HandlerCount(kind)).IsEqualTo(1);
                await Assert.That(newInstance.HandlerCount(kind)).IsEqualTo(0);
            }

            subscription.Dispose();
            await Assert.That(oldInstance.HandlerCount(kind)).IsEqualTo(0);
        });
    }

    /// <summary>A null INavigation or null page throws eagerly whatever the service state.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task NullArguments_ThrowAtCallTime()
    {
        var generator = Gen.Select(Gen.Int[0, OperationCount - 1], Gen.Int[0, EnabledMode]);

        await SampleSerially(generator, static async args =>
        {
            var (operation, mode) = args;
            var service = new RecordingPopupNavigation();
            MopupService.SetInstance(service);
            var nullNavigation = () => Build(null!, operation, mode, new());
            await Assert.That(nullNavigation).Throws<ArgumentNullException>();
            if (operation >= PushOperation)
            {
                var nullPage = () => Build(new TestNavigation(), operation, mode, null!);
                await Assert.That(nullPage).Throws<ArgumentNullException>();
            }

            await Assert.That(service.Calls.Count).IsEqualTo(0);
        });
    }

    /// <summary>Samples a generator on one thread because the tests swap the process-wide popup service.</summary>
    /// <typeparam name="T">The generated type.</typeparam>
    /// <param name="generator">The generator.</param>
    /// <param name="assert">The property to check.</param>
    /// <returns>A task representing the sampling.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Task SampleSerially<T>(Gen<T> generator, Func<T, Task> assert) => generator.SampleAsync(assert, threads: SingleThread);

    /// <summary>Builds an observable for an operation.</summary>
    /// <param name="navigation">The navigation receiver.</param>
    /// <param name="operation">0 pop all, 1 pop, 2 push, 3 remove.</param>
    /// <param name="mode">0 default animation, 1 false, 2 true.</param>
    /// <param name="page">The page for push and remove.</param>
    /// <returns>The observable.</returns>
    private static IObservable<Unit> Build(INavigation navigation, int operation, int mode, PopupPage page) => (operation, mode) switch
    {
        (0, DefaultMode) => navigation.PopAllPopup(),
        (0, _) => navigation.PopAllPopup(mode != DisabledMode),
        (1, DefaultMode) => navigation.PopPopup(),
        (1, _) => navigation.PopPopup(mode != DisabledMode),
        (PushOperation, DefaultMode) => navigation.PushPopup(page),
        (PushOperation, _) => navigation.PushPopup(page, mode != DisabledMode),
        (_, DefaultMode) => navigation.RemovePopupPage(page),
        _ => navigation.RemovePopupPage(page, mode != DisabledMode),
    };

    /// <summary>Observes an event kind through INavigation.</summary>
    /// <param name="navigation">The navigation receiver.</param>
    /// <param name="kind">0 popping, 1 popped, 2 pushing, 3 pushed.</param>
    /// <returns>The observable.</returns>
    private static IObservable<PopupNavigationEventArgs> ObserveKind(INavigation navigation, int kind) => kind switch
    {
        0 => navigation.PoppingObservable(),
        1 => navigation.PoppedObservable(),
        PushingKind => navigation.PushingObservable(),
        _ => navigation.PushedObservable(),
    };

    /// <summary>Counts calls across instances.</summary>
    /// <param name="instances">The instances.</param>
    /// <returns>The total call count.</returns>
    private static int TotalCalls(RecordingPopupNavigation[] instances)
    {
        var total = 0;
        foreach (var instance in instances)
        {
            total += instance.Calls.Count;
        }

        return total;
    }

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
