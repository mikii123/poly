# PolySerializer

A lightweight, dependency-free polymorphic serializer for Unity. Lets you serialize fields typed by **interfaces**, **abstract classes**, and arbitrary polymorphic structures — something Unity's built-in serializer can't do.

No external dependencies. No Odin. No Newtonsoft.Json. Just plain C# and the Unity API.

---

## Features

- ✅ **Polymorphic fields** — `[PolySerialize] public IAbility Ability;`
- ✅ **Polymorphic lists / arrays** — `[PolySerialize] public List<IAbility> Abilities;`
- ✅ **Polymorphic dictionaries** — `[PolySerialize] public Dictionary<IKey, IValue> Map;`
- ✅ **Unity Object references** — `MonoBehaviour`, `ScriptableObject`, prefab, asset (drag & drop in the Inspector, automatic component extraction from a `GameObject`)
- ✅ **Custom Inspector** — type picker, inline field editing, list reordering, dictionary foldouts
- ✅ **`[Button]` attribute** — clickable actions in the Inspector
- ✅ **Clean git diffs** — pretty-printed JSON, stable key ordering
- ✅ **Unity type support** — `Vector2/3/4`, `Quaternion`, `Color`, `Color32`, `Rect`, `Bounds`
- ✅ **No external dependencies**

---

## Installation

This is a Unity Package Manager (UPM) package. Install it in any of the following ways:

**Via Git URL** — open `Window → Package Manager`, click `+ → Add package from git URL...` and paste the repository URL, or add it manually to `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.lelware.poly": "https://github.com/<user>/<repo>.git"
  }
}
```

**Via local path** — clone or copy the package somewhere on disk and add it as a local reference in `Packages/manifest.json`:

```json
{
  "dependencies": {
    "com.lelware.poly": "file:../path/to/lelware-poly"
  }
}
```

**Embedded** — drop the package folder directly into your project's `Packages/` directory.

Works out of the box, no external dependencies.

---

## Quick start

### 1. Define an interface and implementations

```csharp
public interface IAbility
{
    void Execute(GameObject caster);
}

[Serializable]
public class FireballAbility : IAbility
{
    public float Damage = 10f;
    public float Radius = 3f;

    public void Execute(GameObject caster) { /* ... */ }
}

[Serializable]
public class HealAbility : IAbility
{
    public float HealAmount = 25f;

    public void Execute(GameObject caster) { /* ... */ }
}
```

### 2. Use `PolyBehaviour` instead of `MonoBehaviour`

```csharp
using Poly;

public class HeroController : PolyBehaviour
{
    [PolySerialize] public IAbility PrimaryAbility;
    [PolySerialize] public List<IAbility> SecondaryAbilities;
}
```

The Inspector will show a dropdown listing every concrete class that implements `IAbility`. Pick a type → its fields appear inline.

### 3. ScriptableObject? Use `PolyObject`

```csharp
[CreateAssetMenu]
public class RewardData : PolyObject
{
    [PolySerialize] public IReward Reward;
}
```

---

## Architecture

```
com.lelware.poly/
├── package.json
├── Runtime/
│   ├── Poly.Runtime.asmdef
│   ├── Attributes/
│   │   ├── PolySerializeAttribute.cs   # [PolySerialize]
│   │   └── PolyAttributes.cs           # [Button], etc.
│   └── Core/
│       ├── PolyBehaviour.cs            # PolyBehaviour, PolyObject, PolySerializer
│       ├── PolyStore.cs                # Storage: JSON entries + Unity Object refs
│       ├── PolyJson.cs                 # Lightweight JSON serializer
│       └── TypeRegistry.cs             # Cache of implementations per base type
├── Editor/
│   ├── Poly.Editor.asmdef
│   └── PolyBaseEditor.cs               # Custom Inspector
└── Examples/
    └── ...                             # Usage examples
```

### How it works

1. `PolyBehaviour` / `PolyObject` implement `ISerializationCallbackReceiver`.
2. **Before serialization** Unity calls `OnBeforeSerialize` → every field marked `[PolySerialize]` is:
   - written as JSON (`PolyJson.Serialize`) along with the type's `AssemblyQualifiedName`, **or**
   - written as a Unity Object reference into the parallel `RefKeys` / `UnityRefs` lists (Unity never loses the reference, even when the type changes).
3. **After deserialization** `OnAfterDeserialize` reconstructs the objects: a Unity Object reference takes priority (with auto-resolution from `GameObject` → component implementing the interface); otherwise the JSON is deserialized.
4. Lists and dictionaries are stored per element under the keys `field[0]`, `field[1]`, …, `field{0}.key`, `field{0}.value`, …

### What the JSON layer supports

- Primitives (`int`, `float`, `bool`, `string`, `char`, `enum`, …)
- Unity value types: `Vector2/3/4`, `Quaternion`, `Color`, `Color32`, `Rect`, `Bounds`
- `List<T>`, `T[]`, `Dictionary<K,V>`
- Structs and classes nested arbitrarily (up to `MaxDepth = 32`)
- Public fields (except `[NonSerialized]`) and private fields with `[SerializeField]`

---

## Advanced

### Drag & drop Unity Object

Drag a prefab, a scene `GameObject`, or an asset onto a `[PolySerialize] IDamageable Target` field. If the dropped object contains a component implementing `IDamageable`, it will be extracted automatically.

### `[Button]` attribute

```csharp
public class HeroController : PolyBehaviour
{
    [Button("Reset Hero")]
    private void Reset() { /* ... */ }
}
```

A button that invokes this method appears in the Inspector.

### Type refactoring

If you rename a class or move it to a different namespace, `Type.GetType(entry.TypeName)` returns `null`. PolySerializer logs a warning and sets the field to `null` instead of crashing.

---

## Limitations

- `readonly` fields are not serialized.
- Maximum nesting depth: 32 levels (guards against cycles).
- Object cycles are not supported — they will be cut off at `MaxDepth`.
- `TypeRegistry` scans types once per domain reload; after adding a new class implementing an interface, Unity must recompile scripts.

---

## Examples

The `Examples/` folder of the package contains a complete demo:

- `IAbility` + `FireballAbility`, `HealAbility`, `TeleportAbility`
- `IDamageable`, `IInteractable`, `StatsAndDamage`, `PickupItem`
- `HeroController`, `EnemyController` — `PolyBehaviour` users
- `PolyUnityRefExample` — Unity Object reference demo

---

## License

MIT (or whatever the project author chooses).
