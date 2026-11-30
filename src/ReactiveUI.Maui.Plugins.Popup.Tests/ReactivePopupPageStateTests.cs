// Copyright (c) ReactiveUI and Contributors. All rights reserved.
// ReactiveUI and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using CsCheck;

namespace ReactiveUI.Maui.Plugins.Popup.Tests;

/// <summary>Property tests for the view model and binding context state of <see cref="ReactivePopupPage"/> and <see cref="ReactivePopupPage{TViewModel}"/>.</summary>
public sealed class ReactivePopupPageStateTests
{
    /// <summary>The number of values in the shared value pool.</summary>
    private const int PoolSize = 7;

    /// <summary>The longest generated operation sequence.</summary>
    private const int MaxOperations = 30;

    /// <summary>The largest generated repetition count.</summary>
    private const int MaxRepeats = 10;

    /// <summary>The slot that holds null in the value pool.</summary>
    private const int NullSlot = 0;

    /// <summary>The slot that holds a view model of the exact generic type.</summary>
    private const int ExactSlot = 1;

    /// <summary>A wrong-typed value for the generic page.</summary>
    private const string WrongText = "wrong";

    /// <summary>A boxed integer used as a wrong-typed value.</summary>
    private const int BoxedNumber = 42;

    /// <summary>The slot that holds a derived view model.</summary>
    private const int DerivedSlot = 3;

    /// <summary>Generates operations: a kind (0 sets the binding context, 1 sets the typed view model, 2 sets the untyped view model) and a pool slot.</summary>
    private static readonly Gen<(int Kind, int Slot)[]> OperationsGen =
        Gen.Select(Gen.Int[0, 2], Gen.Int[0, PoolSize - 1]).Array[0, MaxOperations];

    /// <summary>For any operation sequence on the non-generic page the view model, binding context and last written value agree.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task NonGenericPage_ViewModelAndBindingContextTrackLastWrite() =>
        OperationsGen.SampleAsync(static async operations =>
        {
            var page = new StatePage();
            var pool = CreatePool();
            object? expected = null;

            foreach (var (kind, slot) in operations)
            {
                expected = pool[slot];
                if (kind == 0)
                {
                    page.BindingContext = expected;
                }
                else
                {
                    page.ViewModel = expected;
                }

                using (Assert.Multiple())
                {
                    await Assert.That(page.ViewModel).IsEqualTo(expected);
                    await Assert.That(page.BindingContext).IsEqualTo(expected);
                }
            }
        });

    /// <summary>The generic page follows a model: typed values stick, and a wrong-typed binding context clears both slots unless the view model was already null.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task GenericPage_StateMatchesModelAfterEveryOperation() =>
        OperationsGen.SampleAsync(static async operations =>
        {
            var page = new GenericStatePage();
            var pool = CreatePool();
            object? modelBindingContext = null;
            StateViewModel? modelViewModel = null;

            foreach (var (kind, slot) in operations)
            {
                var value = pool[slot];
                if (kind == 1)
                {
                    // The typed setter only accepts the generic type, so wrong-typed slots are skipped.
                    if (value is not null and not StateViewModel)
                    {
                        continue;
                    }

                    var typed = (StateViewModel?)value;
                    page.ViewModel = typed;
                    if (!Equals(typed, modelViewModel))
                    {
                        modelViewModel = typed;
                        modelBindingContext = typed;
                    }
                }
                else
                {
                    if (kind == 0)
                    {
                        page.BindingContext = value;
                    }
                    else
                    {
                        ((IViewFor)page).ViewModel = value;
                    }

                    if (!Equals(value, modelBindingContext))
                    {
                        modelBindingContext = value;
                        if (value is null or StateViewModel)
                        {
                            modelViewModel = (StateViewModel?)value;
                        }
                        else if (modelViewModel is not null)
                        {
                            // The typed property cannot hold the wrong type, so it writes null back to the binding context.
                            modelViewModel = null;
                            modelBindingContext = null;
                        }
                    }
                }

                using (Assert.Multiple())
                {
                    await Assert.That(page.ViewModel).IsEqualTo(modelViewModel);
                    await Assert.That(page.BindingContext).IsEqualTo(modelBindingContext);
                    await Assert.That(((IViewFor)page).ViewModel).IsEqualTo(page.BindingContext);
                    await Assert.That(((IViewFor<StateViewModel>)page).ViewModel).IsEqualTo(page.BindingContext as StateViewModel);
                }
            }
        });

    /// <summary>Setting a value of the generic type, derived type or null always leaves view model equal to binding context.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task GenericPage_TypedValues_KeepViewModelAndBindingContextEqual()
    {
        var generator = Gen.Int[NullSlot, DerivedSlot].Array[0, MaxOperations];

        await generator.SampleAsync(static async slots =>
        {
            var page = new GenericStatePage();
            var pool = CreatePool();

            foreach (var slot in slots)
            {
                page.BindingContext = pool[slot];

                using (Assert.Multiple())
                {
                    await Assert.That(page.ViewModel).IsEqualTo(pool[slot]);
                    await Assert.That(page.BindingContext).IsEqualTo(pool[slot]);
                    await Assert.That(((IViewFor)page).ViewModel).IsEqualTo(pool[slot]);
                }
            }
        });
    }

    /// <summary>Setting the same value repeatedly leaves the same state as setting it once.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task SettingSameValueRepeatedly_IsIdempotent()
    {
        var generator = Gen.Select(Gen.Int[0, PoolSize - 1], Gen.Int[0, 2], Gen.Int[1, MaxRepeats]);

        await generator.SampleAsync(static async (slot, kind, repeats) =>
        {
            var pool = CreatePool();
            var once = new GenericStatePage();
            var many = new GenericStatePage();
            Apply(once, pool[slot], kind);
            for (var i = 0; i < repeats; i++)
            {
                Apply(many, pool[slot], kind);
            }

            var plain = new StatePage();
            Apply(plain, pool[slot], kind);
            for (var i = 0; i < repeats; i++)
            {
                Apply(plain, pool[slot], kind);
            }

            using (Assert.Multiple())
            {
                await Assert.That(many.ViewModel).IsEqualTo(once.ViewModel);
                await Assert.That(many.BindingContext).IsEqualTo(once.BindingContext);
                await Assert.That(plain.ViewModel).IsEqualTo(pool[slot]);
                await Assert.That(plain.BindingContext).IsEqualTo(pool[slot]);
            }
        });
    }

    /// <summary>A wrong-typed binding context is cleared when the generic view model was set and kept when it was null.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task GenericPage_WrongTypedBindingContext_ClearsOnlyWhenViewModelWasSet()
    {
        var generator = Gen.Int[ExactSlot, DerivedSlot];

        await generator.SampleAsync(static async slot =>
        {
            var pool = CreatePool();
            var withViewModel = new GenericStatePage { ViewModel = (StateViewModel)pool[slot]! };
            var withoutViewModel = new GenericStatePage();

            withViewModel.BindingContext = WrongText;
            withoutViewModel.BindingContext = WrongText;

            using (Assert.Multiple())
            {
                await Assert.That(withViewModel.ViewModel).IsNull();
                await Assert.That(withViewModel.BindingContext).IsNull();
                await Assert.That(withoutViewModel.ViewModel).IsNull();
                await Assert.That(withoutViewModel.BindingContext).IsEqualTo(WrongText);
            }
        });
    }

    /// <summary>A fresh page has an empty control binding set and disposing it disposes every added item exactly once.</summary>
    /// <returns>A task representing the asynchronous unit test.</returns>
    [Test]
    public async Task ControlBindings_DisposeEachItemExactlyOnce()
    {
        var generator = Gen.Int[0, MaxOperations];

        await generator.SampleAsync(static async count =>
        {
            var page = new StatePage();
            var counts = new int[count];
            var fresh = page.Bindings.Count;
            for (var i = 0; i < count; i++)
            {
                page.Bindings.Add(Disposable.Create((counts, i), static state => state.counts[state.i]++));
            }

            page.Bindings.Dispose();
            page.Bindings.Dispose();

            using (Assert.Multiple())
            {
                await Assert.That(fresh).IsEqualTo(0);
                await Assert.That(AllEqual(counts, 1)).IsTrue();
            }
        });
    }

    /// <summary>Checks that every element equals a value.</summary>
    /// <param name="values">The values to check.</param>
    /// <param name="expected">The expected value.</param>
    /// <returns>True when every element equals the expected value.</returns>
    private static bool AllEqual(int[] values, int expected)
    {
        foreach (var value in values)
        {
            if (value != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Applies a value to a page by the chosen operation kind.</summary>
    /// <param name="page">The page to change.</param>
    /// <param name="value">The value to assign.</param>
    /// <param name="kind">The operation kind: 0 binding context, otherwise the untyped view model.</param>
    private static void Apply(ReactivePopupPage page, object? value, int kind)
    {
        if (kind == 0)
        {
            page.BindingContext = value;
        }
        else
        {
            page.ViewModel = value;
        }
    }

    /// <summary>Creates the value pool: null, two exact view models, a derived one, a string, a boxed int and an unrelated object.</summary>
    /// <returns>The pool of values.</returns>
    private static object?[] CreatePool() =>
    [
        null,
        new StateViewModel(),
        new StateViewModel(),
        new DerivedStateViewModel(),
        WrongText,
        BoxedNumber,
        new object(),
    ];

    /// <summary>A non-generic page that exposes its control bindings.</summary>
    private sealed class StatePage : ReactivePopupPage
    {
        /// <summary>Gets the control bindings.</summary>
        public CompositeDisposable Bindings => ControlBindings;
    }

    /// <summary>A generic page over <see cref="StateViewModel"/>.</summary>
    private sealed class GenericStatePage : ReactivePopupPage<StateViewModel>;

    /// <summary>A reference-type view model.</summary>
    private class StateViewModel
    {
        /// <summary>Gets or sets a title.</summary>
        public string Title { get; set; } = string.Empty;
    }

    /// <summary>A derived view model.</summary>
    private sealed class DerivedStateViewModel : StateViewModel;
}
