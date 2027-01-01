---
name: ss14-ecs-systems
description: Architecture guide for EntitySystem in Space Station 14 — lifecycle, events, queries, networking, prediction, and partial class decomposition patterns
---

# EntitySystem - systems in ECS

## Limit of responsibility

This skill covers systems design, lifecycle, events, query and prediction.
Strict naming standards (suffix `System`, name pairing `Component/System`, style of dependency aliases, file naming conventions) are maintained in `ss14-naming-conventions`.
If the example here conflicts with `ss14-naming-conventions`, use `ss14-naming-conventions`.

## What is EntitySystem

EntitySystem is a singleton class that contains **all the logic and behavior** for entities. In the ECS architecture, components store only data, and systems operate on this data. Systems are automatically created and managed by the engine - no need to manually register them.

## Basic lifecycle

```csharp
public sealed partial class MySystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        // CVar and BUI subscriptions, one-time setup
    }

    public override void Shutdown()
    {
        base.Shutdown();
        // Cleaning up resources (especially important on the client)
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        // Logic executed every tick
    }
}
```

- `Initialize()` - called once when creating the system. Events are subscribed with an attribute on the handler, see "Subscribe to events". Do not override it if there is nothing to set up.
- `Shutdown()` - called when the system is destroyed. On the server - when the program ends. On the client - when disconnecting from the server, so it is extremely important to clean up resources correctly on the client.
- `Update(float frameTime)` — called every tick. Used for periodic and delayed logic, see "Delayed actions".

## Dependency Injection

Systems receive dependencies through the `[Dependency]` attribute. This works for both other systems and IoC managers:

```csharp
public sealed partial class MySystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
}
```

Dependencies are resolved automatically before `Initialize()` is called. Always use `= default!` to suppress compiler warnings.

Any class with `[Dependency]` fields must be `partial`, including commands, UI controls and overlays, together with the classes it is nested in. The fields must not be `readonly`. The engine generates the injection code and warns otherwise (`RA0049`, `RA0050`, `RA0051`).

## Order of system members (mandatory)

Keep a stable order of blocks in each `*System` so that the code is read quickly and equally in all subsystems :)

1. Dependencies (`[Dependency]` fields).
2. Constants + `static readonly` fields.
3. Reusable buffers and caches. State of an entity does not go here, see "Where state lives".
4. `Initialize()`, `Shutdown()`.
5. Event handlers (`On...`, `Handle...`, network and component events).
6. Main logic (public/protected API of the system).
7. Other code (override/specialized methods, not helper block).
8. Helpers (small private methods for servicing logic).
9. Private nested classes / records / enums / other.

Don’t mix blocks with each other: don’t raise helpers above event handlers, don’t spread the runtime cache across the file, keep private nested types at the bottom.

Example:

```csharp
public sealed partial class ExampleSystem : EntitySystem
{
    // 1) Dependencies
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;

    // 2) Constants + static readonly
    private const float TimeoutSeconds = 1.0f;
    private static readonly ProtoId<TagPrototype> SpecialTag = "Special";

    // 3) Reusable buffers and caches
    private readonly HashSet<EntityUid> _nearbyBuffer = new();
    private bool _enabled;

    // 4) Init/Shutdown
    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_cfg, SunriseCCVars.ExampleEnabled, value => _enabled = value, true);
    }

    // 5) Event handlers
    [SubscribeLocalEvent]
    private void OnMapInit(Entity<MyComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextUse = _timing.CurTime;
        Dirty(ent);
    }

    // 6) Main logic
    public bool TryActivate(EntityUid uid) => true;

    // 7) Other code
    public override void Update(float frameTime)
    {
        base.Update(frameTime);
    }

    // 8) Helpers
    private bool IsCoolingDown(Entity<MyComponent> ent) => _timing.CurTime < ent.Comp.NextUse;

    // 9) Private nested types
    private sealed record DebugEntry(EntityUid Uid, TimeSpan Time);
}
```

## Where state lives

A system has no memory about particular entities: everything that describes an entity is stored in its components.

```csharp
// ❌ State of an entity in the system
private readonly Dictionary<EntityUid, TimeSpan> _cooldowns = new();

// ✅ State on the entity
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class MyComponent : Component
{
    /// <summary>
    /// Момент, после которого предмет снова можно использовать.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextUse;
}
```

A component is removed together with its entity, is saved with the map, pauses, reaches the client for prediction, and is visible in VV.
A dictionary needs manual cleanup on deletion, component removal, player detach, and round restart, and one forgotten path leaves a leak or an effect that never ends.

| What is stored | Where |
| --- | --- |
| Cooldown of an item | `UseDelayComponent` |
| Temporary effect or phase of an entity | Separate component, see "State as component pattern" in `ss14-ecs-components` |
| Link between two entities | Component on one of them |
| Data of a round or a station | Component on the game rule or the station |
| Data of a player regardless of the body | Dictionary by `NetUserId`, cleaned up on disconnect |
| Buffer that is cleared on every use, cache that can be rebuilt | Field of the system with `Buffer` or `Cache` in its name |

If the field still has to stay in the system, for example a queue flushed every tick, explain it: `// System state: причина`.

If you are about to write a second cleanup handler for such a field, it should have been a component.

## Delayed actions

Do not use `Timer.Spawn` or `SpawnTimer`. The callback knows nothing about the entity: it fires after deletion and round restart, ignores pause, is lost on save and cannot be cancelled without a token.

Store the moment in a component and compare it in `Update()`:

```csharp
public override void Update(float frameTime)
{
    var query = EntityQueryEnumerator<PendingExplosionComponent>();
    while (query.MoveNext(out var uid, out var pending))
    {
        if (_timing.CurTime < pending.ExplodeAt)
            continue;

        RemCompDeferred<PendingExplosionComponent>(uid);
        Explode(uid);
    }
}
```

A separate component for the waiting state keeps the loop short: only entities that wait are visited. In a UI control use `FrameUpdate()`.

## try/finally

Do not wrap system code in `try/finally` just in case. In release builds the engine catches an exception of a system update, logs it and goes on with the next system, so the server does not fall.

- A flag such as `_isProcessing` restored in `finally` hides a recursive call. Pass the state as an argument or split the method.
- `finally` with a refund or rollback means that checks and changes are mixed. Check everything in `CanDo`, then change the state in `Do`.
- Releasing a resource (`ArrayPool`, semaphore, stream) is a valid reason, `using` is even better.

If it is still needed, explain it above `try`: `// Try-finally: причина`.

## Subscribe to events

Full rules, exceptions and the ban on duplicate subscriptions are in `ss14-events`.

### Directed Events

Tied to a specific entity. Called only if the entity has the specified component:

```csharp
[SubscribeLocalEvent]
private void OnInteractUsing(Entity<MyComponent> ent, ref InteractUsingEvent args)
{
    // ent.Owner — EntityUid of the entity
    // ent.Comp — MyComponent
    // args — event data
}
```

### Broadcast Events

Not tied to a specific entity. Called for all subscribers:

```csharp
[SubscribeLocalEvent]
private void OnMyBroadcast(MyBroadcastEvent args)
{
    // Event Handling
}
```

### Sorted Subscriptions

You can specify the order in which an event is processed between systems:

```csharp
[SubscribeLocalEvent(before: [typeof(OtherSystem)], after: [typeof(AnotherSystem)])]
private void OnEvent(Entity<MyComponent> ent, ref SomeEvent args) { ... }
```

### Lifestage Events

The most common subscriptions are for creating and deleting components:

- `ComponentInit` — the component is initialized
- `ComponentStartup` — component is running
- `ComponentShutdown` — component is disabled
- `ComponentRemove` — the component is removed

```csharp
[SubscribeLocalEvent]
private void OnStartup(Entity<MyComponent> ent, ref ComponentStartup args) { ... }

[SubscribeLocalEvent]
private void OnShutdown(Entity<MyComponent> ent, ref ComponentShutdown args) { ... }
```

## Creating and calling events

### Directed Event

```csharp
var ev = new MyEvent(someData);
RaiseLocalEvent(uid, ref ev);
```

### Broadcast Event

```csharp
var ev = new MyBroadcastEvent();
RaiseLocalEvent(ev);
```

### Directed + Broadcast

```csharp
RaiseLocalEvent(uid, ref ev, broadcast: true);
```

## EntityQuery — эффективный доступ к компонентам

### Dependency в EntitySystem

`EntityQuery<T>` регистрируется лениво в `EntitySystemManager.SystemDependencyCollection`.
Внутри `EntitySystem`, включая `GameRuleSystem` и partial-файлы системы, объявлять его как
dependency и не инициализировать вручную в `Initialize()`:

```csharp
[Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
[Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
```

Перед добавлением query проверить другие partial-файлы: для одного типа компонента нужно
переиспользовать одно поле системы.

### Граница системной dependency-коллекции

Не добавлять `[Dependency] EntityQuery<T>` в `IConsoleCommand`, HTN-операторы, UI-контролы,
оверлеи и helper-классы. Глобальная IoC-коллекция не содержит эту регистрацию.

Для единичных проверок использовать методы `IEntityManager`. Если вручную создаваемому объекту
нужен часто используемый query, получить его через `IEntityManager.GetEntityQuery<T>()` в месте
создания или передать готовый query из системы через конструктор.

```csharp
public sealed partial class MyCommand : IConsoleCommand
{
    [Dependency] private IEntityManager _entityManager = default!;

    private bool IsGrid(EntityUid uid)
    {
        return _entityManager.HasComponent<MapGridComponent>(uid);
    }
}
```

Здесь `[Dependency] EntityQuery<MapGridComponent>` был бы ошибкой: команда инъектируется не из
`SystemDependencyCollection`.

### Usage

```csharp
// Secure Receipt
if (_xformQuery.TryComp(uid, out var xform))
{
    // working with xform
}

// Guaranteed receipt (will throw an exception if not)
var xform = _xformQuery.Comp(uid);

// Availability check
if (_xformQuery.HasComp(uid))
{
    // ...
}
```

### EntityQueryEnumerator - iteration in Update

When you need to go through all entities with a certain set of components:

```csharp
public override void Update(float frameTime)
{
    var query = EntityQueryEnumerator<MyComponent, TransformComponent>();
    while (query.MoveNext(out var uid, out var myComp, out var xform))
    {
        // Logic for each entity
    }
}
```

You can iterate over one, two, or three components at a time.

## Prediction

Many systems run simultaneously on the client and server for smooth display. Important checks:

```csharp
// Execute the code only on the first prediction (not on repeated ones)
if (!_timing.IsFirstTimePredicted)
    return;

// Do not execute when applying server state
if (_timing.ApplyingState)
    return;

// Checking if an entity is a client entity
if (IsClientSide(uid))
    return;
```

## Server vs Client

```csharp
// Side check
if (_net.IsServer)
{
    // Server logic
}

if (_net.IsClient)
{
    // Client logic
}
```

## Dirty mechanism - network synchronization

When a component with `[AutoNetworkedField]` changes, you need to inform the engine about the need for synchronization:

```csharp
// Mark a component as "dirty" for sending over the network
Dirty(uid, component);

// Or via Entity<T>
Dirty(ent);
```

## Shared/Server/Client pattern

### Abstract Shared Class

The general logic is placed in `Content.Shared`:

```csharp
// Content.Shared
public abstract partial class SharedMySystem : EntitySystem
{
    // Common logic running on both server and client
    [SubscribeLocalEvent]
    private void OnSomeEvent(Entity<MyComponent> ent, ref SomeEvent args)
    {
        OnSpecificAction(ent, ent.Comp);
    }

    // Virtual method to override. A second subscription to SomeEvent in MySystem would crash the game
    protected virtual void OnSpecificAction(EntityUid uid, MyComponent comp)
    {
        // Basic implementation
    }
}
```

### Server implementation

```csharp
// Content.Server
public sealed partial class MySystem : SharedMySystem
{
    // Server subscriptions: DB, PVS, spawn
    [SubscribeLocalEvent]
    private void OnPlayerAttached(Entity<MyComponent> ent, ref PlayerAttachedEvent args) { ... }

    protected override void OnSpecificAction(EntityUid uid, MyComponent comp)
    {
        base.OnSpecificAction(uid, comp);
        // Server logic: PVS overrides, spawn entities
    }
}
```

### Client implementation

```csharp
// Content.Client
public sealed partial class MySystem : SharedMySystem
{
    // Client subscriptions: UI, visuals, sounds
    [SubscribeLocalEvent]
    private void OnState(Entity<MyComponent> ent, ref AfterAutoHandleStateEvent args) { ... }
}
```

## Partial class decomposition

For complex systems, the logic is divided into several files via `partial class`. Each file is responsible for its own subsystem:

```text
SharedMySystem.cs            — base handlers, DI, Update
SharedMySystem.Actions.cs    — abilities and actions
SharedMySystem.Target.cs     — target management
SharedMySystem.State.cs      — state transitions
SharedMySystem.Appearance.cs — visuals and animations
```

Example structure:

```csharp
// SharedMySystem.cs
public abstract partial class SharedMySystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;

    [Dependency] private EntityQuery<MyComponent> _query = default!;

    public override void Update(float frameTime)
    {
        UpdateState(frameTime);  // from State.cs
    }
}

// SharedMySystem.Actions.cs
public abstract partial class SharedMySystem
{
    // Handlers live next to their logic, the attribute works in any partial file
    [SubscribeLocalEvent]
    private void OnAction(Entity<MyComponent> ent, ref MyActionEvent args) { ... }
}
```

## Pattern of generic systems

For generalized systems, a generic approach is used:

```csharp
// Basic handler for all effects of a certain type
public abstract class EntityEffectSystem<T, TEffect> : EntitySystem
    where T : unmanaged
    where TEffect : EntityEffectBase<TEffect>
{
    public override void Initialize()
    {
        SubscribeLocalEvent<T, EntityEffectEvent<TEffect>>(OnEffect);
    }

    protected abstract void OnEffect(Entity<T> ent, ref EntityEffectEvent<TEffect> args);
}
```

## Interfaces for systems

Systems can implement interfaces to standardize behavior:

```csharp
public interface IEntityEffectRaiser
{
    void RaiseEvent(EntityUid target, EntityEffect effect, float scale, EntityUid? user);
}

public sealed partial class MyEffectsSystem : EntitySystem, IEntityEffectRaiser
{
    public void RaiseEvent(EntityUid target, EntityEffect effect, float scale, EntityUid? user)
    {
        effect.RaiseEvent(target, this, scale, user);
    }
}
```

## Public methods of the system (API)

Systems provide public methods for interaction between other systems. The `Entity<T?>` pattern with `Resolve` allows calling code to optionally pass a component — the system will resolve it automatically.

For actions and interactions, always separate responsibilities into three levels (`OnEvent -> TryDo -> CanDo -> Do`):

1. **Event Handler (`On[EventName]`)**: Entry point subscribed via `[SubscribeLocalEvent]`. Checks only event validity (`args.Handled`) and delegates to `Try...`.
2. **Action Attempt (`public bool TryAction(Entity<TComp?> ent, ...)`)**: Public API. Calls `CanAction` first; if `false`, returns `false`. Otherwise mutates state, plays predicted audio/popups, raises events, and returns `true`.
3. **Feasibility Check (`public bool CanAction(Entity<TComp?> ent, ..., bool quiet = false)`)**: Pure validation. **Never** mutates component state; may show failure popups only when `!quiet`. Use `out string? reason` if callers need the failure text, while keeping the return type `bool`.

```csharp
public void SetSpeed(Entity<MyComponent?> ent, float speed)
{
    if (!Resolve(ent, ref ent.Comp))
        return;

    ent.Comp.Speed = speed;
    Dirty(ent);

    // Additional logic: update motion, send event
    RaiseLocalEvent(ent, new SpeedChangedEvent(speed));
}
```

The `Entity<T?>` pattern with `Resolve` allows the calling code to optionally pass a component - the system will receive it itself.

## Logging

Logs should be **English only** and contain enough information to be parsed **after the round ends** (EntityUids will no longer be available, so be sure to include the prototype, name and other identifiers):

```csharp
// ✅ Correct - English, prototype, name, context
Log.Warning("Failed to apply effect on {Entity} (proto: {Proto})",
    ToPrettyString(uid), Prototype(uid)?.ID ?? "unknown");

Log.Error("Target {Target} (proto: {Proto}) is out of range for {Source} (proto: {SourceProto}), distance: {Distance}",
    ToPrettyString(targetUid), Prototype(targetUid)?.ID ?? "unknown",
    ToPrettyString(sourceUid), Prototype(sourceUid)?.ID ?? "unknown",
    distance);

Log.Debug("State transition: {Entity} (proto: {Proto}) entered rage, targets: {Count}",
    ToPrettyString(uid), Prototype(uid)?.ID ?? "unknown", targets.Count);

// ❌ Incorrect - Russian language, not enough context
Log.Debug("Debug message");
Log.Warning("Error: {Entity}", ToPrettyString(uid));  // no prototype, no context
```

## Event types

### Cancellable

```csharp
public sealed class MyAttemptEvent : CancellableEntityEventArgs
{
    // Other systems may call args.Cancel() to cancel the action
}
```

### Handled

```csharp
public sealed class MyHandledEvent : HandledEntityEventArgs
{
    // args.Handled = true; — marks the event as processed
}
```

### By-ref struct (performance)

```csharp
[ByRefEvent]
public record struct MyPerformantEvent(EntityUid Target, float Value);
```

`[ByRefEvent]` passes the structure by reference instead of copying it - used for frequently called events. When using `[ByRefEvent]` in a subscription, the event parameter must be with `ref`.

### Event Naming

- Names always end with `Event`: `InteractUsingEvent`, `DamageChangedEvent`
- Attempts: `AttemptEvent` / `Attempt`: `PickupAttemptEvent`
- Notifications: descriptive name: `MobStateChangedEvent`, `StackCountChangedEvent`

## Hot-path optimizations (addition)

### 1) Precompute invariants before nested loops

```csharp
var fastPath = false;
var itemShape = ItemSystem.GetItemShape(itemEnt); // We receive the form once.
var fastAngles = itemShape.Count == 1;

if (itemShape.Count == 1 && itemShape[0].Contains(Vector2i.Zero))
    fastPath = true;

var angles = new ValueList<Angle>();
if (!fastAngles)
{
    for (var angle = startAngle; angle <= Angle.FromDegrees(360 - startAngle); angle += Math.PI / 2f)
        angles.Add(angle); // We prepared a set of corners once.
}
else
{
    angles.Add(startAngle);
    if (itemShape[0].Width != itemShape[0].Height)
        angles.Add(startAngle + Angle.FromDegrees(90));
}

while (chunkEnumerator.MoveNext(out var storageChunk))
{
    for (var y = bottom; y <= top; y++)
    {
        for (var x = left; x <= right; x++)
        {
            foreach (var angle in angles)
            {
                // The main heavy check uses already precomputed values.
            }
        }
    }
}
```

### 1.1) Store the aggregate (`TargetCount`/`BurstShotsCount`) as a state

```csharp
// Instead of recalculating “how many shots have already been fired in burst” at each step:
if (gun.BurstActivated)
{
    gun.BurstShotsCount += shots; // Incremental counter.
    if (gun.BurstShotsCount >= gun.ShotsPerBurstModified)
    {
        gun.BurstActivated = false;
        gun.BurstShotsCount = 0;
    }
}
```

### 2) Don't use LINQ in hot loops

```csharp
// ✅ For hot-path: explicit loop and early exit.
for (var i = 0; i < entities.Count; i++)
{
    var uid = entities[i];
    if (!TryComp<MyComponent>(uid, out var comp))
        continue;
    Process(uid, comp);
}

// ❌ Avoid in hot-path:
// entities.Where(...).Select(...).ToList();
```

### 3) Component order in `EntityQueryEnumerator`

Put the rarer component first to reduce the intersection of sets:

```csharp
var query = EntityQueryEnumerator<ActiveTimerTriggerComponent, TimerTriggerComponent>();
```

### 4) Early `continue/return` are required for cheap filters

First cheap checks, then expensive calculations/events. This reduces the average iteration cost and reduces profiler noise.
