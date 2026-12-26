using JetBrains.Annotations;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Mapping;

public sealed partial class SharedStructureAlignerSystem
{
    /// Whether the align command would turn this.
    [PublicAPI]
    public bool IsMisaligned(Entity<StructureAlignerComponent> ent)
    {
        return Align(ent, dryRun: true);
    }
}
