using System.Linq;
using System.Threading.Tasks;
using Content.Server.Construction.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Coordinates;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Storage;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Construction
{
    public sealed partial class ConstructionSystem
    {
        [Dependency] private InventorySystem _inventorySystem = default!;
        [Dependency] private SharedInteractionSystem _interactionSystem = default!;
        [Dependency] private ActionBlockerSystem _actionBlocker = default!;
        [Dependency] private SharedHandsSystem _handsSystem = default!;
        [Dependency] private EntityLookupSystem _lookupSystem = default!;
        [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;

        // --- WARNING! LEGACY CODE AHEAD! ---
        // This entire file contains the legacy code for initial construction.
        // This is bound to be replaced by a better alternative (probably using dummy entities)
        // but for now I've isolated them in their own little file. This code is largely unchanged.
        // --- YOU HAVE BEEN WARNED! AAAH! ---

        /// <summary>Range for gathering loose construction supplies around the builder.</summary>
        public const float SupplyRange = 2f;

        private readonly HashSet<(ICommonSession Session, int Ghost)> _beingBuilt = new();

        private void InitializeInitial()
        {
            SubscribeNetworkEvent<TryStartStructureConstructionMessage>(HandleStartStructureConstruction);
            SubscribeNetworkEvent<TryStartItemConstructionMessage>(HandleStartItemConstruction);
        }

        // LEGACY CODE. See warning at the top of the file!
        private IEnumerable<EntityUid> EnumerateNearby(EntityUid user)
        {
            foreach (var item in _handsSystem.EnumerateHeld(user))
            {
                if (TryComp(item, out StorageComponent? storage))
                {
                    foreach (var storedEntity in storage.Container.ContainedEntities!)
                    {
                        yield return storedEntity;
                    }
                }

                yield return item;
            }

            if (_inventorySystem.TryGetContainerSlotEnumerator(user, out var containerSlotEnumerator))
            {
                while (containerSlotEnumerator.MoveNext(out var containerSlot))
                {
                    if(!containerSlot.ContainedEntity.HasValue)
                        continue;

                    if (TryComp(containerSlot.ContainedEntity.Value, out StorageComponent? storage))
                    {
                        foreach (var storedEntity in storage.Container.ContainedEntities)
                        {
                            yield return storedEntity;
                        }
                    }

                    yield return containerSlot.ContainedEntity.Value;
                }
            }

            var pos = TransformSystem.GetMapCoordinates(user);

            foreach (var near in _lookupSystem.GetEntitiesInRange(pos, SupplyRange, LookupFlags.Contained | LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate))
            {
                if (near == user)
                    continue;
                if (_interactionSystem.InRangeUnobstructed(pos, near, SupplyRange) && _container.IsInSameOrParentContainer(user, near))
                    yield return near;
            }
        }

        // LEGACY CODE. See warning at the top of the file!
        private async Task<EntityUid?> Construct(
            EntityUid user,
            string materialContainer,
            ConstructionGraphPrototype graph,
            ConstructionGraphEdge edge,
            ConstructionPrototype recipe,
            ICommonSession? session,
            EntityCoordinates coords,
            Angle angle = default)
        {
            // We need a place to hold our construction items!
            var container = _container.EnsureContainer<Container>(user, materialContainer, out var existed);

            if (existed)
            {
                _popup.PopupEntity(Loc.GetString("construction-system-construct-cannot-start-another-construction"), user, user);
                return null;
            }

            var containers = new Dictionary<string, Container>();

            var doAfterTime = 0f;

            // HOLY SHIT THIS IS SOME HACKY CODE.
            // But I'd rather do this shit than risk having collisions with other containers.
            Container GetContainer(string name)
            {
                if (containers.TryGetValue(name, out var container1))
                    return container1;

                while (true)
                {
                    var random = _robustRandom.Next();
                    var c = _container.EnsureContainer<Container>(user, random.ToString(), out var exists);

                    if (exists)
                        continue;

                    containers[name] = c;
                    return c;
                }
            }

            void FailCleanup()
            {
                if (TerminatingOrDeleted(user))
                    return;

                foreach (var entity in container.ContainedEntities.ToArray())
                {
                    _container.Remove(entity, container, force: true);
                }

                foreach (var cont in containers.Values)
                {
                    foreach (var entity in cont.ContainedEntities.ToArray())
                    {
                        _container.Remove(entity, cont, force: true);
                    }
                }

                // If we don't do this, items are invisible for some fucking reason. Nice.
                Timer.Spawn(1, ShutdownContainers);
            }

            void ShutdownContainers()
            {
                if (TerminatingOrDeleted(user))
                    return;

                _container.ShutdownContainer(container);
                foreach (var c in containers.Values.ToArray())
                {
                    _container.ShutdownContainer(c);
                }
            }

            var failed = false;

            var steps = new List<ConstructionGraphStep>();
            var used = new HashSet<EntityUid>();

            foreach (var step in edge.Steps)
            {
                doAfterTime += step.DoAfter;

                var handled = false;

                switch (step)
                {
                    case MaterialConstructionGraphStep materialStep:
                        foreach (var entity in EnumerateNearby(user))
                        {
                            if (!materialStep.EntityValid(entity, out var stack))
                                continue;

                            if (used.Contains(entity))
                                continue;

                            // TODO allow taking from several stacks.
                            // Also update crafting steps to check if it works.
                            var splitStack = _stackSystem.Split((entity, stack), materialStep.Amount, user.ToCoordinates(0, 0));

                            if (splitStack == null)
                                continue;

                            if (string.IsNullOrEmpty(materialStep.Store))
                            {
                                if (!_container.Insert(splitStack.Value, container))
                                    continue;
                            }
                            else if (!_container.Insert(splitStack.Value, GetContainer(materialStep.Store)))
                                continue;

                            handled = true;
                            break;
                        }

                        break;

                    case ArbitraryInsertConstructionGraphStep arbitraryStep:
                        var toFind = arbitraryStep.Amount;
                        foreach (var entity in new HashSet<EntityUid>(EnumerateNearby(user)))
                        {
                            if (!arbitraryStep.EntityValid(entity, EntityManager, Factory))
                                continue;

                            if (used.Contains(entity))
                                continue;

                            // Dump out any stored entities in used entity
                            if (TryComp<StorageComponent>(entity, out var storage))
                            {
                                _container.EmptyContainer(storage.Container);
                            }

                            if (string.IsNullOrEmpty(arbitraryStep.Store))
                            {
                                if (!_container.Insert(entity, container))
                                    continue;
                            }
                            else if (!_container.Insert(entity, GetContainer(arbitraryStep.Store)))
                                continue;

                            used.Add(entity);
                            toFind--;
                            if (toFind > 0)
                                continue;

                            handled = true;
                            break;
                        }

                        break;
                }

                if (handled == false)
                {
                    failed = true;
                    break;
                }

                steps.Add(step);
            }

            if (failed)
            {
                _popup.PopupEntity(Loc.GetString("construction-system-construct-no-materials"), user, user);
                FailCleanup();
                return null;
            }

            var doAfterArgs = new DoAfterArgs(EntityManager, user, doAfterTime, new AwaitedDoAfterEvent(), null)
            {
                BreakOnDamage = true,
                BreakOnMove = true,
                NeedHand = false,
                // allow simultaneously starting several construction jobs using the same stack of materials.
                CancelDuplicate = false,
                BlockDuplicate = false,
            };

            DoAfterStatus status;
            try
            {
                status = await _doAfterSystem.WaitDoAfter(doAfterArgs);
            }
            catch (OperationCanceledException)
            {
                FailCleanup();
                return null;
            }

            // The input may now be in our temporary containers, not in the active hand.
            if (status != DoAfterStatus.Finished ||
                !CanStartConstruction(user, session, recipe, coords, angle) ||
                !ProtoMan.Resolve(recipe.Graph, out var currentGraph) || currentGraph != graph ||
                graph.Nodes[edge.Target].Entity.GetId(null, user, new(EntityManager)) is not { } newEntityProto ||
                !ProtoMan.HasIndex<EntityPrototype>(newEntityProto))
            {
                FailCleanup();
                return null;
            }

            var newEntity = SpawnAttachedTo(newEntityProto, coords, rotation: angle);

            if (!TryComp(newEntity, out ConstructionComponent? construction))
            {
                Log.Error($"Initial construction does not have a valid target entity! It is missing a ConstructionComponent.\nGraph: {graph.ID}, Initial Target: {edge.Target}, Ent. Prototype: {newEntityProto}\nCreated Entity {ToPrettyString(newEntity)} will be deleted.");
                Del(newEntity);
                FailCleanup();
                return null;
            }

            // Alternate terminal nodes can produce the same entity with a single canonical node.
            if (edge.Target != recipe.TargetNode && !SetPathfindingTarget(newEntity, recipe.TargetNode, construction))
            {
                Del(newEntity);
                FailCleanup();
                return null;
            }

            // We preserve the containers...
            foreach (var (name, cont) in containers)
            {
                var newCont = _container.EnsureContainer<Container>(newEntity, name);

                foreach (var entity in cont.ContainedEntities.ToArray())
                {
                    _container.Remove(entity, cont, reparent: false, force: true);
                    _container.Insert(entity, newCont);
                }
            }

            // We now get rid of all them.
            ShutdownContainers();

            // We have step completed steps!
            foreach (var step in steps)
            {
                foreach (var completed in step.Completed)
                {
                    completed.PerformAction(newEntity, user, EntityManager);
                }
            }

            // And we also have edge completed effects!
            foreach (var completed in edge.Completed)
            {
                completed.PerformAction(newEntity, user, EntityManager);
            }

            return newEntity;
        }

        /// <summary>Validate a requested ghost before reserving supplies or queuing distant work.</summary>
        public bool IsValidPlacement(EntityUid user, EntityCoordinates location)
        {
            var parent = location.EntityId;
            return (HasComp<MapGridComponent>(parent) || HasComp<MapComponent>(parent)) &&
                   !TerminatingOrDeleted(parent) && !EntityManager.IsQueuedForDeletion(parent) &&
                   InPlacementRange(user, location);
        }

        /// <summary>Check the actual worksite, both before starting and just before spawning.</summary>
        public bool CanPlaceConstruction(EntityUid user, ConstructionPrototype recipe, EntityCoordinates location,
            Direction direction, bool popup = false)
        {
            if (!ProtoMan.TryIndex<ConstructionPrototype>(recipe.ID, out var current) || current != recipe ||
                !location.IsValid(EntityManager) || recipe.Type == ConstructionType.Structure && !IsValidPlacement(user, location))
                return false;

            if (_whitelistSystem.IsWhitelistFail(recipe.EntityWhitelist, user))
            {
                if (popup)
                    _popup.PopupEntity(Loc.GetString("construction-system-cannot-start"), user, user);
                return false;
            }

            var mapPos = TransformSystem.ToMapCoordinates(location);
            return _interactionSystem.InRangeUnobstructed(user, mapPos,
                       predicate: GetPredicate(recipe.CanBuildInImpassable, mapPos)) &&
                   recipe.Conditions.All(condition => condition.Condition(user, location, direction));
        }

        private bool CanStartConstruction(EntityUid user, ICommonSession? session, ConstructionPrototype recipe,
            EntityCoordinates location, Angle angle, bool popup = false)
        {
            if (session != null && (session.Status != SessionStatus.InGame || session.AttachedEntity != user) ||
                TerminatingOrDeleted(user) || EntityManager.IsQueuedForDeletion(user) ||
                !HasComp<HandsComponent>(user) || !_actionBlocker.CanInteract(user, null))
                return false;

            if (recipe.Type == ConstructionType.Structure && _container.IsEntityInContainer(user))
            {
                if (popup)
                    _popup.PopupEntity(Loc.GetString("construction-system-inside-container"), user, user);
                return false;
            }

            return CanPlaceConstruction(user, recipe, location, angle.GetCardinalDir(), popup);
        }

        public ConstructionGraphEdge? GetInitialEdge(ConstructionPrototype recipe, ConstructionGraphPrototype graph)
        {
            // Conditions on an edge require an existing entity. Only recipe conditions apply to ghosts.
            if (!graph.Nodes.ContainsKey(recipe.StartNode) || !graph.Nodes.ContainsKey(recipe.TargetNode) ||
                graph.Path(recipe.StartNode, recipe.TargetNode) is not { Length: > 0 } path ||
                graph.Edge(recipe.StartNode, path[0].Name) is not { Steps.Count: > 0, Conditions.Count: 0 } edge ||
                edge.Steps.Any(step => step is not EntityInsertConstructionGraphStep))
                return null;

            return edge;
        }

        private async void HandleStartItemConstruction(TryStartItemConstructionMessage ev, EntitySessionEventArgs args)
        {
            if (args.SenderSession.AttachedEntity is {Valid: true} user &&
                await TryStartItemConstruction(ev.PrototypeName, user, args.SenderSession))
                RaiseNetworkEvent(new RecipeBuiltEvent(ev.PrototypeName), args.SenderSession.Channel);
        }

        public async Task<bool> TryStartItemConstruction(string prototype, EntityUid user, ICommonSession? session = null)
        {
            if (!ProtoMan.TryIndex(prototype, out ConstructionPrototype? recipe) || recipe.Type != ConstructionType.Item ||
                !ProtoMan.Resolve(recipe.Graph, out var graph) || GetInitialEdge(recipe, graph) is not { } edge ||
                !TryComp(user, out TransformComponent? xform) ||
                !CanStartConstruction(user, session, recipe, xform.Coordinates, Angle.Zero, popup: true))
                return false;

            if (await Construct(user, "item_construction", graph, edge, recipe, session, xform.Coordinates) is not { Valid: true } item)
                return false;

            _stackSystem.TryMergeToHands(item, user);
            return true;
        }

        private async void HandleStartStructureConstruction(TryStartStructureConstructionMessage ev, EntitySessionEventArgs args)
        {
            var session = args.SenderSession;
            if (session.AttachedEntity is not { Valid: true } user)
                return;

            if (!ProtoMan.TryIndex(ev.PrototypeName, out ConstructionPrototype? recipe) || recipe.Type != ConstructionType.Structure ||
                !ProtoMan.Resolve(recipe.Graph, out var graph) || GetInitialEdge(recipe, graph) is not { } edge)
            {
                RaiseNetworkEvent(new AckStructureConstructionMessage(ev.Ack), session.Channel);
                return;
            }

            if (!double.IsFinite(ev.Angle.Theta) || !TryGetEntity(ev.Location.NetEntity, out _))
                return;

            var location = GetCoordinates(ev.Location);
            var angle = recipe.CanRotate ? ev.Angle : Angle.Zero;
            if (!CanStartConstruction(user, session, recipe, location, angle, popup: true) ||
                !_handsSystem.TryGetActiveItem(user, out var holding) ||
                !edge.Steps.OfType<EntityInsertConstructionGraphStep>().Any(step => step.EntityValid(holding.Value, EntityManager, Factory)))
                return;

            if (!_beingBuilt.Add((session, ev.Ack)))
            {
                _popup.PopupEntity(Loc.GetString("construction-system-already-building"), user, user);
                return;
            }

            try
            {
                if (await Construct(user, (ev.Ack + recipe.GetHashCode()).ToString(), graph, edge, recipe, session,
                        location, angle) is not { Valid: true } structure)
                    return;

                RaiseNetworkEvent(new AckStructureConstructionMessage(ev.Ack, GetNetEntity(structure)), session.Channel);
                RaiseNetworkEvent(new RecipeBuiltEvent(ev.PrototypeName), session.Channel);
                _adminLogger.Add(LogType.Construction, LogImpact.Low, $"{ToPrettyString(user):player} has turned a {ev.PrototypeName} construction ghost into {ToPrettyString(structure)} at {Transform(structure).Coordinates}");
            }
            finally
            {
                _beingBuilt.Remove((session, ev.Ack));
            }
        }
    }
}
