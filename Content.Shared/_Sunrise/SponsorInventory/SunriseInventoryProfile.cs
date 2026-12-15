using System.Linq;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.SponsorInventory;

/// <summary>
/// Stores sponsor inventory choices for a humanoid profile.
/// </summary>
[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class SunriseInventoryProfile : IEquatable<SunriseInventoryProfile>
{
    /// <summary>
    /// Base selection applied for every job before job-specific overrides.
    /// </summary>
    [DataField]
    public SunriseInventorySelection Global { get; set; } = new();

    /// <summary>
    /// Job-specific selections keyed by job prototype id. These are merged over <see cref="Global"/>.
    /// </summary>
    [DataField]
    public Dictionary<string, SunriseInventorySelection> Jobs { get; set; } = new();

    /// <summary>
    /// Creates a deep copy of this profile, including all global and job-specific selections.
    /// </summary>
    public SunriseInventoryProfile Clone()
    {
        var clone = new SunriseInventoryProfile
        {
            Global = Global.Clone(),
        };

        foreach (var (job, selection) in Jobs)
        {
            clone.Jobs[job] = selection.Clone();
        }

        return clone;
    }

    /// <summary>
    /// Returns true when the profile contains no global or job-specific sponsor inventory selections.
    /// </summary>
    public bool IsEmpty()
    {
        return Global.IsEmpty() && Jobs.Values.All(selection => selection.IsEmpty());
    }

    /// <summary>
    /// Compares this profile with another profile by global selection and all job-specific selections.
    /// </summary>
    public bool Equals(SunriseInventoryProfile? other)
    {
        if (other is null)
            return false;

        if (ReferenceEquals(this, other))
            return true;

        if (!Global.Equals(other.Global) || Jobs.Count != other.Jobs.Count)
            return false;

        foreach (var (job, selection) in Jobs)
        {
            if (!other.Jobs.TryGetValue(job, out var otherSelection) ||
                !selection.Equals(otherSelection))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Compares this profile with another object.
    /// </summary>
    public override bool Equals(object? obj)
    {
        return obj is SunriseInventoryProfile other && Equals(other);
    }

    /// <summary>
    /// Returns a hash code based on the global selection and sorted job-specific selections.
    /// </summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Global);

        foreach (var (job, selection) in Jobs.OrderBy(p => p.Key))
        {
            hash.Add(job);
            hash.Add(selection);
        }

        return hash.ToHashCode();
    }
}

/// <summary>
/// Selected sponsor inventory items for one global or job-specific layer.
/// </summary>
[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class SunriseInventorySelection : IEquatable<SunriseInventorySelection>
{
    /// <summary>
    /// Sponsor item ids selected for inventory equipment slots, keyed by slot id.
    /// </summary>
    [DataField]
    public Dictionary<string, string> SlotItems { get; set; } = new();

    /// <summary>
    /// Sponsor item ids selected for insertion into the character back storage preview.
    /// </summary>
    [DataField]
    public List<string> BagItems { get; set; } = new();

    public SunriseInventorySelection Clone()
    {
        return new SunriseInventorySelection
        {
            SlotItems = new Dictionary<string, string>(SlotItems),
            BagItems = new List<string>(BagItems),
        };
    }

    public bool IsEmpty()
    {
        return SlotItems.Count == 0 && BagItems.Count == 0;
    }

    public bool Equals(SunriseInventorySelection? other)
    {
        if (other is null)
            return false;

        if (ReferenceEquals(this, other))
            return true;

        if (SlotItems.Count != other.SlotItems.Count || !BagItems.SequenceEqual(other.BagItems))
            return false;

        foreach (var (slot, item) in SlotItems)
        {
            if (!other.SlotItems.TryGetValue(slot, out var otherItem) || otherItem != item)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj)
    {
        return obj is SunriseInventorySelection other && Equals(other);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();

        foreach (var (slot, item) in SlotItems.OrderBy(p => p.Key))
        {
            hash.Add(slot);
            hash.Add(item);
        }

        foreach (var item in BagItems)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}
