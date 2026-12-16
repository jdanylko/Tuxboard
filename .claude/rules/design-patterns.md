---
paths:
  - "**/*.cs"
---

## Design patterns in C#

Source: the 22 patterns at https://refactoring.guru/design-patterns/csharp (creational, structural, behavioral). Most already exist in .NET as a language feature, a framework feature or dependency injection (DI). **Write the .NET form, not the textbook class hierarchy.**

**The rule for using any pattern:** name the concrete problem it removes (duplicated code, a global that makes tests collide, a `switch` or `if` chain that grows with every new case, a class that is hard to test because it builds its own collaborators). If you cannot name one, do not add the pattern. A pattern that adds a hierarchy to clear code is a regression. When suggesting one in a review, say which problem it removes and what it costs (more types, more indirection).

### Creational

| Pattern | Reach for it when | .NET form |
|---|---|---|
| **Singleton** | Almost never by hand. | Register with `AddSingleton` and take it by constructor. A `static` field holding mutable state is a hidden global: tests share it and cannot run in parallel. Static read-only data and pure functions are fine. |
| **Factory Method** | The caller must not name the concrete class, and which class is built varies. | An interface plus DI (`Func<T>`, a keyed service, or a small `IXFactory`). No `Creator` base class with one override per product unless the base does real work around the call. |
| **Abstract Factory** | Several objects must come from the same family and be swapped together. | One interface that returns the family, registered per environment. Rare. |
| **Builder** | An object has many optional parts or steps and the constructor would take a long list. | `AddX(options => ...)`, an options class, or a fluent chain ending in `Build()`. A `Director` class is almost never needed. |
| **Prototype** | You need a copy without knowing the concrete type. | A `record` and `with`. Never implement `ICloneable` (it does not say shallow or deep); for a deep copy write a named method that says so. |

### Structural

| Pattern | Reach for it when | .NET form |
|---|---|---|
| **Adapter** | Existing code (a library, a legacy class) has the wrong interface for yours. | A small class implementing *your* interface that calls the other. Keep the third-party type out of public signatures. |
| **Bridge** | Two things vary independently and the combinations would multiply classes. | An interface for the "how" passed to the "what". Rare; prefer plain composition. |
| **Composite** | Data is a tree and one operation must run on a leaf and a branch alike (menus, trees). | One interface for the node; the branch holds children and calls them. |
| **Decorator** | You add behavior (caching, logging, retry, authorization) around a service without changing it. | **Wrap the interface by composition** and register the wrapper in DI. Do not subclass to add caching: a call the base makes to itself skips the cache, and the subclass is tied to one implementation. Share cache-lookup code in one helper. |
| **Facade** | A subsystem needs many calls in a set order and callers should not know the order. | A service with a few intention-revealing methods. Keep it thin: when it grows its own rules it is a service, so name it so. |
| **Flyweight** | Memory is the problem: very many small objects share state. | `static readonly` shared instances, interned values, or a cache keyed by value. Measure first; not for a hunch. |
| **Proxy** | A stand-in controls access (lazy load, access check, remote call) behind the same interface. | `Lazy<T>`, a DI-registered wrapper, or ASP.NET authorization/caching filters. Same shape as Decorator: Proxy *controls access*, Decorator *adds behavior*. |

### Behavioral

| Pattern | Reach for it when | .NET form |
|---|---|---|
| **Chain of Responsibility** | A request passes through ordered handlers and any may stop it. | ASP.NET middleware and filters already are this. For a list of checks, use small rule methods that each return a finding, run in order; avoid a long `if / else if` ladder. |
| **Command** | A request must be stored, queued, delayed, retried or undone. | A command/job class run by a background processor (hosted service or queue). A new background action is a new command class, not a new queue. |
| **Iterator** | Callers must walk a collection without knowing how it is stored. | `IEnumerable<T>` and `yield return`. No hand-written `IEnumerator` unless a profiler asks. |
| **Mediator** | Many components talk to each other and the links are tangled. | Usually a sign they should not be talking. Prefer one coordinating service; do not add a mediator library by default. |
| **Memento** | You must restore an earlier state of an object. | An immutable `record` snapshot kept by the caller. Entities are restored from the database. |
| **Observer** | One thing changes and others must react without the first knowing them. | C# `event`, `IObservable<T>`, or a notification service. Unsubscribe or dispose what you subscribe (a missed unsubscribe is a memory leak). |
| **State** | Behavior depends on a state and a `switch` on it is repeated in several methods. | A state `enum` and a `switch` expression while states are few and switched in one place. Move to state classes only when each state carries real behavior. |
| **Strategy** | An algorithm is chosen at runtime and an `if` or `switch` picks it. | An interface in DI, or a delegate (`Func<>`, `Action<>`). A **dictionary of name to delegate** replaces a `switch` statement that only assigns values. |
| **Template Method** | The steps of a procedure are fixed and only some vary. | A base class with `abstract` steps *only when you own the whole hierarchy*. Otherwise pass the varying steps as delegates or an interface (composition beats inheritance). Give a hook a no-op default. |
| **Visitor** | New operations must be added to a stable set of types without editing them. | Almost never. A `switch` expression over a sealed set of types (pattern matching) is the .NET form. |

### Reviewing code for a better pattern

Look for these smells first; each points to one pattern:

- a `static` field holding mutable state: Singleton misuse, use DI
- a subclass whose only job is caching, logging or retry: **Decorator** by composition
- a `switch` statement that only assigns, or a name-to-action `if` ladder: **Strategy** table
- a long `if / else if` ladder of independent checks: a list of **rules** (Chain of Responsibility)
- the same cache-lookup or retry code in many classes: one **Decorator** or helper
- a constructor that builds its own collaborators with `new`: take the interface (DI); add a **Factory** only if the instance is created per call
- a very long constructor or many optional properties: **Builder** or an options class

A proposal names the smell, the pattern, the problem it removes, the cost, and the files it touches, and waits for approval before code is changed.
