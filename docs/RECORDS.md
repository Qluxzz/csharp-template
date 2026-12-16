# Record equality and copying

Generated record equality compares each field using `EqualityComparer<T>.Default`. Fields needn't implement `IEquatable<T>`. A `List<T>` compares by reference, even when two lists contain identical items. A `with` copy shares the original list:

```csharp
var first = new ProfileDto(["Reading"]);
var second = new ProfileDto(["Reading"]);
var copy = first with { };

Console.WriteLine(first == second); // False: different lists
Console.WriteLine(first == copy); // True: same list
first.Hobbies.Add("Climbing");
Console.WriteLine(copy.Hobbies.Count); // 2

public sealed record ProfileDto(List<string> Hobbies);
```

To prevent shared mutation, use immutable data or defensive copies. If equality must depend on contents, choose a collection with value equality or implement matching equality and hashing. Immutability alone doesn't give a collection value equality.
