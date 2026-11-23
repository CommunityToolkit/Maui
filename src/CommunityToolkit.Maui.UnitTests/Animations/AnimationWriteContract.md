# Animation write contract

This contract says what the 12 animations must do when they write a view property that something else may write too.
Every rule is a checkable property. The matrix in this folder checks them:

- `AnimationWriteContractMatrixTests.cs` (the judge)
- `AnimationWriteContractScenarios.cs` (dimensions and row generator)
- `AnimationWriteContractRunner.cs` (runs a row, records facts, builds the shadow views)

A change to the write behavior names the rule it changes here, with its reason, and comes with the rows or tests that check it.

## Terms

- **Run**: one call of `Animate`. **Chain**: runs of one view property whose lifetimes overlap (one starts before the other's Task ended). A chain starts when no run of the property is running.
- **R**: the value the property had when its chain started (the "original value"). With a VisualState setter active at the start, R is the state's value.
- **Platform view**: the value the handler read the last time .NET MAUI called `Handler.UpdateValue` for the property. MAUI does that after every `PropertyChanged` subscriber returned, and only when the value changed (`Element.OnBindablePropertySet`).
- **Last PropertyChanged**: the value the property had at its last `PropertyChanged`, as the first subscriber saw it.
- **Other writer**: anything except the runs of the chain that writes the property during the chain: app code (`SetValue`, a CLR setter, `ClearValue`), a binding whose source changed, a binding set during the chain or given its BindingContext then, a VisualState entered or left, a Style assigned, a PropertyChanged handler's write, or the app's own .NET MAUI animation (`FadeToAsync`, `ScaleToAsync`, `TranslateToAsync`, ...). A TwoWay binding's write-back of the run's own value, up to floating-point round-off, is not another writer. `ClearValue`, a Style assigned and a VisualState left count as writes because they reach the same mechanism: they remove the handler's entry (M2, M4).
  - A binding set during the chain, or given its BindingContext then, writes its source's value like a source change. Reason: a TwoWay one writes the run's values back only from that moment on, after the run already saw values that no binding wrote back, so the run must not take those write-backs for another writer's equal writes.
  - A binding that starts writing back with an equal write (set or given its BindingContext inside a frame's write with a source that holds that frame, or a source that starts raising PropertyChanged mid-run) first looks like another writer's equal write. When the next changed value is written back too, that earlier write counts as the run's own, and the underlying value returns to what it was before it. Otherwise it stays another writer's write (L2). Reason: the Toolkit cannot tell a binding that starts writing back from a handler that echoes the frame, and both go on past one frame.
  - Round-off: a TwoWay source that stores another unit (pixels, radians, turns, a percent converter) sends the run's value back one rounding step off. A write inside the run's write that differs from a value the run wrote there by at most 1e-12, relative, counts as the write-back. Reason: such sources are common, and taking their write-back for another writer's value ended the run at a mid-run frame.
    - Once a write inside the runs' writes answered a frame with a farther value during the chain (a handler that snaps or clamps frames), only an exactly equal write counts. Reason: that handler's answer also lands within round-off of a frame now and then, and a handler value over its local value would hide it (M3). A source that converts units on a property that such a handler also writes then counts as another writer for the rest of the chain.
- **Underlying value**: what the view would show had the runs never written. The matrix computes it on a shadow view that gets every other writer's write and none of the runs' writes.
- **Property kinds**: **To** (Fade, Scale, Rotate, FlipHorizontal, FlipVertical), **keyframe writer** (Tada, Heartbeat, RubberBand, Swing, Wobble's Rotation), **translation** (Bounce, Shake, Wobble's TranslationX).
- **Stopped**: a run stops animating when its token is cancelled, when a run that animates any of its properties starts (it takes the run over), for a To run when `CancelAnimations` stops it, or, for any run, when an `AnimationBehavior` of its view is triggered (it stops the view's running animations, attention seekers included).
- **Turn**: one frame callback, one posted continuation, or one act between two frames. A frame the ticker fires while .NET MAUI starts the run's animation belongs to the turn that started the run.

## P0: must always hold

A cell that MAUI makes impossible is a limit (see "Limits"). A limit row asserts "P0 holds, or the documented limit behavior holds exactly". No row is skipped.

- **P0-a, platform in sync.** For every animated property, at the end and after each later change (a binding source change, a Style change, a local `SetValue`, and a OneWay binding set on every other animated property, which drops a handler value left over another writer's local value, M3): view value == platform view == last PropertyChanged.
- **P0-b, TwoWay source in sync.** With a TwoWay binding on the property, the source holds `ConvertBack(view value)` at the end and after each later change.
- P0-a and P0-b blame the runs only for a desync .NET MAUI makes without them too. When the shadow of the outcome the row ended with (same other writes, no run writes) shows the same desync at that moment, the row does not fail. Two cases reach it: a local write under an active VisualState over a TwoWay binding (M3), and `ClearValue` on a TwoWay-bound property, which never writes the source (M8).
  - The shadow takes every step the view takes after the end, the OneWay binding on the other animated properties too. Reason: that step binds only the other properties, so the primary property shows the same MAUI-made desync as one step before, which the shadow excused there.
  - Only a shadow that ends no chain with R as a handler value can excuse a desync. Reason: that shadow replays the runs' own `SetValueFromRenderer(R)`, and over a lower value that write makes exactly the desync M3 that P2-restore-handler must not make. With every shadow counted, a run that ended at R as a handler value over the app's local value would pass P0-a. P2-restore-local shadows still count: that end is the MAUI fallback, and its local write adds no handler entry.
  - The L2 replay (below) does not excuse a desync either. It leaves out writes another writer did make, so it is not "the same other writes".
- **P0-c, the Task ends after its end value is visible.**
  - When a run's Task completes, no animated property of the run is being set with writes still queued (`IsBeingSet` with a non-empty `DelayedSetters`; the test reads them by reflection, only to observe).
  - For the last run to end, when nothing acts after it, the values at that moment equal the values after the frames that follow.
  - The app's own .NET MAUI animation, still running when the run's Task ended, acts after it. Reason: the contract lets that animation take the run over and keep writing after the run ended.
- **P0-d, nothing after the end; a clean failure.**
  - After every run's Task ended (and the app's own animation ended), more frames change no animated property and raise no `PropertyChanged`.
  - The same holds at every moment, not only after the view stopped ticking: no animated property raises `PropertyChanged` while every run's Task has ended, no act of the scenario runs and the app's own animation is not running (between two runs, before an action at rest, in a drain that lands after the Task ended).
  - **After a run's end write landed, the run writes nothing more.** Once a run stopped, every change it still makes is its end write, and its end write of each property lands within one turn. After that turn, and after its Task ended, the run changes nothing. So a value another writer sets after the end write stays.
    - Reason: code that runs right after `Cancel()` or a takeover must see the run's end, not a value that a later turn replaces. For example, Tada, replaced by Wobble, writes R; the app then sets 0.45; Tada must not write R over it a turn later.
    - Code that cancels inside a toolkit write or a run's end (a frame's `PropertyChanged`, of this view or another, or a continuation that runs inside a run's end) sees the end once that outermost write returns, in the same turn.
    - Checked from outside: a change of a property counts as a run's only when nothing else explains it. Not another writer's write (nor its queued write that lands later, matched by the value it lands), not a frame of a run that still animates the property, not the app's own animation.
  - A run started inside the restore's `PropertyChanged` is not ended at once: it ends by its own end, its token, `CancelAnimations` or a run that takes it over (see L3).
  - The app's own .NET MAUI animation that took a run over is not aborted by that run.
  - No exception escapes a frame, a posted continuation or a token's cancellation.
  - Task status: Faulted with the handler's exception when a handler threw inside one of the run's writes before its Task ended; else Canceled when its token was cancelled before its Task ended; else RanToCompletion (also when replaced, nested over, stopped by `CancelAnimations` or taken over by the app's own animation).
    - Canceled also when something took the run over first and the token was cancelled in the same turn, before the Task ended (rows: `CancelAnimations`, a replacing run, or the app's own animation, then the token). Reason: the caller cancelled before the Task ended, and the attention seekers already end canceled then; a To run must not end RanToCompletion only because something else stopped it a moment earlier.
  - Every animated property gets its end value, except the one whose handler threw (L1).

## P1: nothing but the runs wrote

- **P1.** When no other writer wrote the property during the chain, the chain leaves the value source as it found it.
- Checkable as the pair (end value, value after a later change of the starting value source), which must equal the shadow's pair (rows with a later step after the end, family K, compare the value after that step too):
  - OneWay or TwoWay binding: the later change is a source change; it shows on the view.
  - Style setter: the later change replaces the Style; the new setter shows.
  - Default value: the later change applies a Style; its setter shows (no local value was left).
  - Local value: the view keeps R as its local value; a later Style stays hidden.
  - VisualState setter: the later change leaves the state; the value underneath shows.
- Two outcomes satisfy P1:
  - **P1-sources-as-found**: exactly the start's value sources (the shadow).
  - **P1-handler-value**: R stays as a handler value (`SetValueFromRenderer`) over the start sources. It equals the start value, and the next lower write replaces it with a PropertyChanged.
- Animated properties that nothing else wrote (Tada's Rotation, RubberBand's ScaleY, Swing's AnchorY, Wobble's Rotation) end at their start value in every row.
- When another writer writes such a property (a local value), it ends at its start value (a local value) or at the writer's value; a handler value over the writer's value fails P0-a at the OneWay binding the matrix sets after the end. The primary property is judged by P1 as usual, since nothing else wrote it.

## P2: something else wrote during the chain

- **P2-defined.** The chain ends at one of these outcomes, checked as the same pair:
  - **P2-restore-local (the MAUI fallback)**: R as a local value, as .NET MAUI's own `FadeToAsync`/`ScaleToAsync` leave their value. Shadow plus `SetValue(R)`. It outranks a OneWay binding and Style setters; a TwoWay binding (it writes at handler specificity) and an active VisualState still win later.
  - **P2-other-writer**: the underlying value, with the other writer in charge (a binding that wrote stays in charge, an app's local value stays). The shadow.
  - **P2-restore-handler**: R as a handler value over the underlying sources. Shadow plus `SetValueFromRenderer(R)`. Acceptable only where P0-a also holds; over a local value it never does (M3). The matrix enforces this through the shadow rule of P0 (only a shadow that ends no chain with R as a handler value excuses a desync).
- End values are compared with the shadow's within 1e-9. Reason: `FadeToAsync` ends at 0.15000000000000002 where the shadow replays its target 0.15.
- **P2-same-rule.** For one scenario, every animation of one kind class ends with a shared outcome. Kind classes: To and keyframe writer together; translations together. Translations may differ from the others because a translation composes with another writer's absolute writes (a running `TranslateToAsync`); riding on the other writer is what makes that work.
- **The documented end rule is P2-other-writer, for all 12 animations.** When anything else writes an animated property during a run or during a run it took over from, the property ends at the value the other writer left, and that writer stays in charge: a binding keeps following its source, a value you set stays, a Style or VisualState setter applies. Clearing the value, or setting the value the view shows at that moment, counts too, also right after `CancelAnimations` or a cancel. A TwoWay binding's source ends at that value (except L7).
  - The remarks' "Limits:" sentence of each animation says this.
  - A design that ends at another P2-defined outcome is not defective (P2-defined allows it, and P2-same-rule keeps it consistent); its docs must then say so.
  - Rows "app writes the value the view shows, just after the ending action" cover every ending between frames, `CancelAnimations` included (the To remarks: "the view keeps the value you set, even when it is exactly the X the animation had reached"). A writer that cannot see an equal write fails them: it returns to R as a handler value over the app's value (P0-a).
- A handler's write inside the restore of a P2 chain counts like any other write of the chain.

## Translation frames

- **Rule.** The frames a translation run writes stay within its keyframe offsets around its ride base. The ride base is the underlying value, moved only by writes made outside the run's own writes: between frames, in another animation's frame, or before the run started (an earlier run's write included).
- Reason: a write that answers the run's own frame (a handler that snaps or echoes it, a binding that rounds it) already holds the run's offset. Riding on it adds the offset again in every frame, and the view drifts without bound.
- A write made inside the run's write, an answer or a one-time write in a frame's `PropertyChanged`, never moves the frames. It still counts for the end: the run ends at the value that writer left (P2-other-writer), except an equal write, which counts as the run's own (L2).
- P2-same-rule's translation sentence stays true: a write outside the run's writes, such as a running `TranslateToAsync`, moves the ride base.
- The matrix checks the first run's frames in rows whose other writes all answer its frames (families A and I with a handler that echoes, clamps or rejects frames, families G and M), widened by the answer's step: 0.5 for G's rounding binding, the grid step for M's snapping handler.

## Design-dependent cells

A cell where the contract allows more than one behavior. The matrix accepts each allowed behavior and judges P0 in every case.

- **Takeover inside a write: a run taken over by another run of its property, inside a write.** It may hand the view to the run that took over without a restore. Then no restore's `PropertyChanged` comes, and the scenario's act "inside the restore's `PropertyChanged`" does not apply: the row notes it in its trace and is judged on what happened (P0 always, P1 or P2 by the writes that did happen).
  - Reason: restoring later would undo the new run's start (Swing's anchor, for one). The generator skips this cell for To runs for the same reason ("a To run that another run takes over hands the view to it without a restore").
  - It applies to nested and replacing runs that animate the run's primary property (and to a replacing run followed by a token cancel). The Toolkit hands over without a restore when the takeover happens inside a write (a nested run); a design that restores acts as before.
- **Rotate's end write.** Rotate's last frame shows R plus its full Rotation; its end write is a separate write. For a natural end of Rotate, "the restore's `PropertyChanged`" is the first `PropertyChanged` at or after the final frame that leaves R plus Rotation, not only one that shows R.
  - Reason: a design that ends Rotate at another writer's value never shows R again, so the act would never come.

## Limits

- **L1, a throwing PropertyChanged handler.** The property whose handler threw keeps the value of the throwing write. Every later write of that property is queued and never lands, so a later source change changes nothing.
  - MAUI reason: `BindableObject.SetValueCore` sets `IsBeingSet` and calls `SetValueActual` without try/finally, so the flag stays set and every later `SetValueCore` queues behind it.
  - Only `ClearValue` (never queued) could still move that property, and it reveals the underlying value, not R.
  - The platform view is not part of the limit. `Element.OnBindablePropertySet` calls `Handler?.UpdateValue(name)` only after every subscriber returned, so the throw skips it, but `IElementHandler.UpdateValue(string)` is public and trim-safe: the Toolkit makes that call itself.
  - A throw inside a `PropertyChanged` of `ClearValue` (never queued) leaves the property able to change; the matrix then applies no L1 exemption (it reads `IsBeingSet` at the end, only to observe).
  - Asserted: P0-a holds for every property, the stuck one included; P0-b holds at the end (the throwing write reached the source before its `PropertyChanged`) unless the source was already out of sync at the throw (an app's `ClearValue` earlier in the same handler, M8: no write can land after the throw), and is skipped for the stuck property after later changes; P0-c skips the stuck property; P1 and P2 are not judged for it. The other animated properties are judged in full.
- **L2, an equal-value write inside the animated write.** A PropertyChanged handler that writes, inside an animated write, the value the animation writes there (the frame's value, or the R that a run it starts or cancels there restores).
  - Only a write made while the property is being set counts (the matrix reads `IsBeingSet` to classify, only to observe). An equal write between frames is not L2: the next frame sees a box the run did not store, which tells it apart, so it is judged by P2 (rows "app writes the value the view shows").
  - The Toolkit cannot tell it from a TwoWay binding's write-back of that value: both store a new box of an equal value inside the drain, with no PropertyChanged.
  - MAUI reason: specificity and bindings are internal (`GetSpecificity*`, `IsSetExplicitly`, `SetBinding(specificity)`, `BindablePropertyContext`); probing by `ClearValue` or a lower write is destructive and raises PropertyChanged.
  - Documented behavior, the classification the Toolkit implements:
    - It counts as the animation's own, and the run ends as if it had not happened: always for a translation; under a binding that writes every value back; when it answers the chain's first changed value (or the first after another writer's change); and when an equal write follows at the next changed value too.
    - Otherwise it counts as another writer's write: the run ends at that value, and the handler's value stays (P2-other-writer). A one-time equal write after the first changed value is such a write.
    - Reason: a TwoWay binding writes every changed value back, so the Toolkit decides at the first changed value whether one does, and takes equal writes that go on past one changed value for one. A translation's frame already holds the offset of the value it rides on, so taking its echo for another writer's value would add that offset again (Translation frames).
    - Either way the handler's write is a real local value, so a later lower write (a OneWay source change, a Style) can show it on the view while the platform view keeps the end value.
  - **L2 holds per write.** In a chain with other writes too, or in which another run of the property starts, the equal writes made while the property is being set may count as the animation's own: the matrix also allows the outcomes of a replay without them (all of them count as the animation's own, or none does). Reason: L2 describes one write. In a chain where a TwoWay binding writes back, the app wrote between frames, and a handler wrote back R inside the end write, the Toolkit cannot tell that write from the write-back; a run that starts inside the same write writes there too.
  - Asserted: in a chain that one run plays alone and whose other writes are all such handler writes, exactly the documented end above (R when it counts as the animation's own, the handler's value otherwise); in other L2 chains, P1 or any P2 outcome. P0-a holds, or after a later change the view shows exactly the app's equal value while the platform view shows the end value. Not part of P2-same-rule. The P0-a exemption stays limited to chains whose other writes are all such writes.
  - Pinned by `EqualAnswerInsideAFrameTests` (all 12 animations: one equal write in frame 3, one that answers the first changed value, one in every frame from frame 3, each with and without a TwoWay binding) and `TranslationAnswerTests`.
- **L3 (not a limit), a run started inside a restore's PropertyChanged under the same handle.** When the restore runs inside MAUI's `AbortAnimation`, MAUI's loop "while the key exists, abort it" aborts the new run too, so the app's animation silently never plays.
  - Not a limit: a restore that runs after the abort returns avoids it. The rows fail P0-d when the reaction run ends at once without its token being cancelled.
- **L4, Commit's first step.** MAUI's `AnimateInternal` calls the step with progress 0 inside `Commit`, so every run writes its start value inside `Animate`. With the mock ticker stopped, starting the animation also starts the ticker and fires the first frame inside `Animate` (device tickers fire it on the next vsync). Both timings are rows; P0 must hold in both.
- **L5, a handler that throws after its run's Task ended.** No Task is left to fault, so the exception goes on to .NET MAUI's frame, as it would without the run.
  - Asserted: exactly that exception escapes, once. A throw while the run's Task is still pending (even if the run was just taken over in the same handler) is not L5: that Task must fault.
- **L6, a DynamicResource on the property.** The run's first write drops the DynamicResource link, so a later change of the resource never shows.
  - MAUI reason: `SetValue(property, value)` and `SetValueFromRenderer` (`SetValue(property, value, specificity)`) both pass `SetValueFlags.ClearDynamicResource`, so `SetValueActual` calls `RemoveDynamicResource`; the resource key is not readable through public API, so the link cannot be set again. The remarks document it ("a DynamicResource on an animated property is replaced by the animation's writes").
  - Asserted through the shadow: P1-handler-value replays `SetValueFromRenderer(R)` on the shadow, which drops the link exactly as MAUI does, so the pair is (R, R). P0 holds in full.
- **L7, a binding that never writes a value back: a TwoWay binding whose source raises no PropertyChanged, or a OneWayToSource binding.** When a `ClearValue` or a VisualState left moves the view after the runs' last change (for one, in the turn right before a final frame that writes exactly the value it shows), the source keeps the value it had before the clear: the value of the runs' last change, or of a later write by another writer that reached it (an app's write right before the clear). The view, the platform view and the last PropertyChanged agree: P0-a holds exactly. P0-b does not hold for the TwoWay binding; it does not cover a OneWayToSource binding, and this limit decides that case.
  - Reason: such a binding never writes a value back (M6), so the Toolkit cannot tell it from no binding, and .NET MAUI's `ClearValue` leaves its source the same way without the animation.
  - MAUI reason: `ClearValueCore` never calls `binding.Apply` (M8, M9), and bindings are internal. Re-asserting for every property would add two PropertyChanged events whenever another writer's write is the last change before a run's end.
  - Asserted outside the matrix (`MatrixBindingSource` always raises PropertyChanged, and the matrix binds only TwoWay and OneWay), by three tests in `AnimatedValueWriterChainTests` over 11 animations each (Rotate's final frame changes the value again, so its end write reaches the source). Each asserts P0-a exactly and the source exactly:
    - `Animate_TwoWayClearRightBeforeTheFinalWriteWithASourceThatRaisesNoPropertyChanged_LeavesTheSourceAtTheRunsLastChange`: the value of the runs' last change.
    - `Animate_TwoWayAppWriteAndClearRightBeforeTheFinalWriteWithASourceThatRaisesNoPropertyChanged_LeavesTheSourceAtTheAppsValue`: the app's value.
    - `Animate_OneWayToSourceClearRightBeforeTheFinalWrite_LeavesTheSourceAtTheRunsLastChange`: the value of the runs' last change.
  - Documented in the remarks' "Limits:" sentence of each animation.
- **L8, a binding set during a run keeps the frame under it.** `SetBinding`, and a Style's or VisualState's setter whose value is a binding (it goes through `SetBinding`), keep the frame the view shows at that moment under the binding.
  - MAUI reason: in .NET MAUI 11.0.10, `SetBinding` moves the top value entry into the binding's slot (`FromBinding`) whenever it ranks above that slot, and during a run that entry is the run's frame. No public API removes a `FromBinding` value: `RemoveBinding` leaves the values alone, and `ClearValue` clears only a local value. The Toolkit cannot see the move either.
  - Documented behavior:
    - A later Style ranks below that slot, so it is stored under the frame without a PropertyChanged: the view shows the frame, the platform view and the last PropertyChanged keep the value before.
    - A later `ClearValue`, or a VisualState left later, shows the frame.
    - A Style whose setter is a binding never applies its value: the run never sees it and ends at its original value, and a later change of that binding's source is stored under the frame too.
    - A VisualState whose setter is a binding, entered and left during the run, ends the run at the frame (leaving it shows the frame, another writer's value then).
  - .NET MAUI's own `FadeToAsync` writes local values, so a binding set during it keeps a frame under it too, but its end value stays above a later Style.
  - Asserted: family K sets a TwoWay or OneWayToSource binding, also one whose source holds the value the view shows, gives a TwoWay binding its BindingContext, assigns a Style whose setter is a binding, or enters (frame 3) and leaves (frame 5) a VisualState whose setter is a binding, between frames or inside the frame's `PropertyChanged`, over the default value, a local value and a OneWay binding, then takes a later Style or a later `ClearValue` after the end. The limit's replay writes the frame as a handler value right before the binding, as the run did, so its shadow keeps that frame as .NET MAUI does. Rows pass when the end, the value after the later change and the value after the later step match a shadow, and a desync is excused only by the limit's shadow showing that same frame. Over a local value or a OneWay binding .NET MAUI moves the earlier value the same way without a run, so only the limit's replay matches there.
  - `BindingSetMidRunTests` asserts the values exactly for all 12 animations and both ticker timings.
  - Documented in the remarks' "Limits:" sentence of each animation: set a binding on an animated property, or apply a Style or VisualState whose setter is a binding, before the animation starts or after its Task ended.
- **Not judged by P1 or P2 (P0 only):** a TwoWay binding whose converter changes values by more than round-off (it rounds or snaps them) answers every animated write with another value, so the binding itself rewrites the run's values; neither P1 nor P2 defines its end. Its translation frames are still checked (Translation frames).

## MAUI mechanics the rules rest on

- M1. `SetValueFromRenderer` writes at `FromHandler`, the top specificity. A TwoWay binding writes at `FromHandler` too; a OneWay binding at `FromBinding`, below a local value.
- M2. A write below `FromHandler` first removes the `FromHandler` entry. If it is then below the top entry, it is stored silently: no PropertyChanged, no handler update.
- M3. So a handler value over a local value or an active VisualState is replaced silently by the next lower write: the view jumps to the value underneath and the platform view keeps the handler value. P0-a fails.
- M4. A write made while the property is being set (from its own PropertyChanged) is queued and applied after that set returns, in order. `ClearValue` is never queued, so it shows the value underneath at once, inside the drain.
- M5. An equal write raises no PropertyChanged but stores the new box.
- M6. A value change pushes to a TwoWay binding's source; a source that raises PropertyChanged applies the value back (an equal write, the "write-back").
- M7. `AbortAnimation(key)` loops while `s_animations` holds the key, invoking each animation's finished callback; `AnimateInternal` calls the step with 0 before it starts the animation, and starting the animation starts a stopped ticker.
- M8. `ClearValueCore` removes a top `FromHandler` entry (also a TwoWay binding's applied value) and raises `PropertyChanged`, but never calls `binding.Apply`, so a TwoWay source keeps its value; an equal write never writes the source either (`binding.Apply` runs only when the value changed). After an app's `ClearValue` mid-run the source can keep the run's last frame. Not a limit: a restore that writes a different value before R reaches the source (two writes); the shadow excuse in P0-b covers only the desync MAUI makes without any run (a `ClearValue` after the run). The same holds when the clear lands right before a final frame that writes exactly the value it shows, except for a binding that never writes a value back (L7).
- M9. `ClearValueCore` with any specificity (a VisualState left unapplies its setters this way) first removes a top `FromHandler` entry, so leaving a VisualState shows the value underneath even over a handler value.

## How the matrix runs a row

Families (each row's name starts with "Matrix <family>:"):

- **A**: one other writer at every moment, over the main starts, with every ending.
- **B**: two other writers in one run, the second inside the cancel, nested run or restore that follows the first.
- **C**: a run started inside the restore's `PropertyChanged` (also after an `AnimationBehavior` of another animation stopped the first run).
- **D**: writes at rest between two runs.
- **E**: a run that starts inside another writer's write, or by `AnimationBehavior`.
- **F**: the system's animations off, before or during the run.
- **G**: a TwoWay binding whose `ConvertBack` rounds (P0 only, plus translation frames).
- **H**: a nested run that the app's write in the same handler preceded, cancelled inside its own frames.
- **I**: the app handler subscribed after `Animate` returns.
- **J**: other writers just before the first run's final write.
- **K**: bindings set during the run (limit L8 and the Other writer bullets).
- **L**: a TwoWay binding whose source converts units.
- **M**: a handler that snaps every frame to a grid.
- **N**: the token cancelled at a natural end, before the Task ended.

Dimensions beyond the basic writers and endings:

- Other writers `ClearValue`, a Style assigned, a VisualState left, an equal write between frames ("the value the view shows"), a write to the other animated property of a two-property animation, a handler that throws inside a cancel's restore or while the drain lands the app's write.
- The DynamicResource start; VisualState entered over a default value and a TwoWay binding.
- Second runs that share only another animated property (Tada and Wobble with Rotate and Swing).
- Endings "token cancelled right after Animate returns" and "token cancelled before Animate".
- System animations off with nested runs, cancels, writes and a VisualState inside handlers.
- An app write, then a throw, then a second run.
- Family I: the app handler subscribed after Animate returns (a design that listens for the whole run then runs its handler first).
- Endings "`CancelAnimations`, then the token cancelled in the same turn" (To runs) and "a replacing run started, then the first run's token cancelled in the same turn" (every animation). They meet the run at the same moments as the takeover alone, so they get the same writes and moments.
- "App starts its own .NET MAUI animation, just before the ending action, in the same turn | token cancelled between frames 6 and 7": the third takeover, followed by the token.
- "App writes the value the view shows, just after the ending action" for every ending between frames.
- The end-write check of P0-d: the runner counts turns, records when each run stopped, and records each other writer's write (and the value of a write that BindableObject queued).
- Family J: the moment "just before the first run's final write" (the turn before the calibrated frame of the first run's final write, natural end).
  - One writer: the app clears the value, assigns a Style, or writes the value the view shows, each over every main start; the VisualState left, over its start.
  - Over a OneWay and the three TwoWay starts: a VisualState entered between frames 3 and 4, then left at that moment; an app write, then a clear, both at that moment; a source change, then a clear, both at that moment.
  - Reason: other writers that act only in frame 3 never meet a clear right before a final frame that writes exactly the value it shows (an equal write, which never reaches a TwoWay source: P0-b), nor a Style that BindableObject stores silently there (the platform view keeps the frame before: P0-a).
- Family K: a TwoWay binding that starts writing back mid-run. The app sets a TwoWay binding (over a local value, the default value and a OneWay binding), or a TwoWay binding declared without a BindingContext is given one, between frames 3 and 4 or inside frame 3's PropertyChanged.
  - Endings: natural end, token cancelled, `CancelAnimations` (To runs) and a replacing run (every animation that shares a property), both ticker timings.
  - The shadow replays the same `SetBinding` or BindingContext. P0-b checks that binding's source, and the later change is a change of that source.
  - Reason: other writers that change a binding's source meet a binding that wrote back from the run's first frame on, never one that starts writing back mid-run (see Other writer).
  - Variants whose source holds the value the view shows: inside frame 3's `PropertyChanged` such a binding starts writing back with an equal write (see Other writer).
  - The limit L8 rows: a OneWayToSource binding, a Style whose setter is a binding, a VisualState whose setter is a binding, and the TwoWay rows again with a later Style or a later `ClearValue` after the end (a step that the view and every shadow take after the later change).
- Family C, ending "an `AnimationBehavior` of another animation triggered between frames 6 and 7": the behavior runs a To animation of a property no run animates, so only its stop meets the runs. The reaction run must not end at once (P0-d, L3).
- Family L: the source stores the value times 2.625 (pixels on a 420 dpi screen) and returns it divided, with no other writer, a source change or an app write between frames, and the endings of family K. Judged like the other TwoWay starts.
- Family M: a handler snaps every changed frame to a grid of 0.0625 (units) or 0.5 (rotations, translations), over a local value and a OneWay binding, natural end and token cancelled. Its translation frames are judged (Translation frames).
- Family N: over the main starts, the token is cancelled inside the `PropertyChanged` of a natural end's end write (an app write between frames 3 and 4 makes that write change the value; Rotate also with no other writer), or, for keyframe runs, in the turn of the natural end before the Task ended. P0-d's status rule expects Canceled.

How a row runs:

- Frames run only when the test fires the ticker; every continuation posted between two frames runs before the next frame, as on a UI thread. Rows are deterministic: the en and tr-TR runs fail the same rows.
- Ticker timing: "ticker restarts inside Start" (the mock ticker's behavior: the first frame plays inside `Animate`) or "device frame timing" (the first frame plays on the next frame).
- An other writer acts in frame 3 (between frames, or inside that frame's PropertyChanged). The ending acts in the first frame from 6 on in which the view is away from R and from the last other writer's value (Heartbeat and Bounce pass R mid-run, where a restore would raise no PropertyChanged). "The restore's PropertyChanged" is the first PropertyChanged after the ending action started; for a natural end, the first one that shows R in or after the frame of the last write (measured by a calibration run per animation and timing), or, for Rotate, the first one there that leaves R plus Rotation (Rotate's end write).
- Every animation runs for 200 ms.
- Rows of one group (same scenario, every animation) run together once, so P2-same-rule compares their outcomes.
- Size: 108,410 rows plus 1 fact, about 20 s per run.
