// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using CsCheck;

namespace ReactiveUI.Maui.Plugins.Popup.Tests;

/// <summary>Property tests for the background click fan-out of <see cref="ReactivePopupPage"/>.</summary>
public sealed class BackgroundClickFanOutTests
{
    /// <summary>The largest number of subscribers.</summary>
    private const int MaxSubscribers = 8;

    /// <summary>The longest generated step sequence.</summary>
    private const int MaxSteps = 40;

    /// <summary>Each subscriber sees exactly the raises that happened while it was subscribed.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task BackgroundClick_DeliversEachRaiseToActiveSubscribersOnly()
    {
        // Step value -1 raises the event, otherwise it disposes that subscriber index.
        var generator = Gen.Select(
            Gen.Int[1, MaxSubscribers],
            Gen.Int[-1, MaxSubscribers - 1].Array[0, MaxSteps]);

        await generator.SampleAsync(static async (subscriberCount, steps) =>
        {
            var page = new ClickPage();
            var received = new int[subscriberCount];
            var expected = new int[subscriberCount];
            var active = new bool[subscriberCount];
            var subscriptions = new IDisposable[subscriberCount];
            var allUnit = true;
            for (var i = 0; i < subscriberCount; i++)
            {
                var index = i;
                active[i] = true;
                subscriptions[i] = page.BackgroundClick.Subscribe(unit =>
                {
                    received[index]++;
                    allUnit &= unit == Unit.Default;
                });
            }

            foreach (var step in steps)
            {
                if (step < 0)
                {
                    page.Raise();
                    for (var i = 0; i < subscriberCount; i++)
                    {
                        if (active[i])
                        {
                            expected[i]++;
                        }
                    }
                }
                else if (step < subscriberCount)
                {
                    subscriptions[step].Dispose();
                    active[step] = false;
                }
            }

            foreach (var subscription in subscriptions)
            {
                subscription.Dispose();
            }

            var before = (int[])received.Clone();
            page.Raise();

            using (Assert.Multiple())
            {
                await Assert.That(SameValues(before, expected)).IsTrue();
                await Assert.That(SameValues(received, before)).IsTrue();
                await Assert.That(allUnit).IsTrue();
            }
        });
    }

    /// <summary>The handler calls the callback once per invocation with the default unit and ignores sender and arguments.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task CreateBackgroundClickHandler_CallsCallbackOncePerInvocation()
    {
        var generator = Gen.Select(Gen.Int[0, MaxSteps], Gen.Bool, Gen.Bool);

        await generator.SampleAsync(static async (count, nullSender, nullArgs) =>
        {
            var units = new List<Unit>();
            var handler = ReactivePopupPage.CreateBackgroundClickHandler(units.Add);

            for (var i = 0; i < count; i++)
            {
                handler(nullSender ? null : new object(), nullArgs ? null! : EventArgs.Empty);
            }

            using (Assert.Multiple())
            {
                await Assert.That(units.Count).IsEqualTo(count);
                await Assert.That(AllDefault(units)).IsTrue();
            }
        });
    }

    /// <summary>Checks that two arrays hold the same values in order.</summary>
    /// <param name="left">The first array.</param>
    /// <param name="right">The second array.</param>
    /// <returns>True when the arrays match.</returns>
    private static bool SameValues(int[] left, int[] right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks that every notification is the default unit.</summary>
    /// <param name="units">The notifications.</param>
    /// <returns>True when all are the default unit.</returns>
    private static bool AllDefault(List<Unit> units)
    {
        foreach (var unit in units)
        {
            if (unit != Unit.Default)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>A popup page that can raise its background click event.</summary>
    private sealed class ClickPage : ReactivePopupPage
    {
        /// <summary>Raises the background click event.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Raise() => _ = SendBackgroundClick(this);

        /// <summary>Calls the popup's non-public method that raises the event, since only the declaring class can raise it.</summary>
        /// <param name="page">The page to raise the event on.</param>
        /// <returns>The value reported by the popup.</returns>
        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "SendBackgroundClick")]
        private static extern bool SendBackgroundClick(PopupPage page);
    }
}
