using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared._Moffstation.Extensions;

public static class PrototypeManagerExt
{
    extension(IPrototypeManager protoMan)
    {
        public IEnumerable<T> ResolveAll<T>(IEnumerable<ProtoId<T>> ids) where T : class, IPrototype
        {
            foreach (var id in ids)
            {
                if (protoMan.Resolve(id, out var proto))
                    yield return proto;
            }
        }

        /// Whether an entity prototype is any of these, or has one of them as a parent.
        public bool IsOrInherits(EntityPrototype prototype, ICollection<EntProtoId> ids)
        {
            return protoMan.EnumerateAllParents<EntityPrototype>(prototype.ID, true).Any(parent => ids.Contains(parent.id));
        }
    }
}
