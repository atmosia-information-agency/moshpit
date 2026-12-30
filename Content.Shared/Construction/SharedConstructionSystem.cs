using System.Linq;
using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using static Content.Shared.Interaction.SharedInteractionSystem;

namespace Content.Shared.Construction
{
    [CVarDefs]
    public sealed class ConstructionCVars
    {
        /// <summary>Ghost placement range in tiles. Set to zero to disable placement.</summary>
        public static readonly CVarDef<int> PlacementRange =
            CVarDef.Create("construction.placement_range", 20, CVar.SERVER | CVar.REPLICATED);
    }

    public abstract partial class SharedConstructionSystem : EntitySystem
    {
        [Dependency] private IConfigurationManager _config = default!;
        [Dependency] private SharedMapSystem _map = default!;
        [Dependency] protected SharedTransformSystem TransformSystem = default!;

        // Both hosts enforce the same limit, including at the edge of the occlusion ray.
        public bool InPlacementRange(EntityUid user, EntityCoordinates location)
        {
            var range = Math.Min(_config.GetCVar(ConstructionCVars.PlacementRange), ExamineSystemShared.MaxRaycastRange);
            return range > 0 && location.IsValid(EntityManager) &&
                   location.TryDistance(EntityManager, Transform(user).Coordinates, out var distance) && distance <= range;
        }

        /// <summary>
        ///     Get predicate for construction obstruction checks.
        /// </summary>
        public Ignored? GetPredicate(bool canBuildInImpassable, MapCoordinates coords)
        {
            if (!canBuildInImpassable)
                return null;

            if (!_map.TryFindGridAt(coords, out var gridUid, out var grid))
                return null;

            var ignored = _map.GetAnchoredEntities((gridUid, grid), coords).ToHashSet();
            return e => ignored.Contains(e);
        }

        public string GetExamineName(GenericPartInfo info)
        {
            if (info.ExamineName is not null)
                return Loc.GetString(info.ExamineName.Value);

            return ProtoMan.Index(info.DefaultPrototype).Name;
        }
    }
}
