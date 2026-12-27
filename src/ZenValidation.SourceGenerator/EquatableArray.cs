using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace ZenValidation.SourceGenerator;

internal readonly struct EquatableArray<T>(IEnumerable<T> values) : IEquatable<EquatableArray<T>>
{
    public ImmutableArray<T> Items { get; } = values.ToImmutableArray();
    public bool Equals(EquatableArray<T> other) => Items.SequenceEqual(other.Items);
    public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);
    public override int GetHashCode() => Items.Length;
}
