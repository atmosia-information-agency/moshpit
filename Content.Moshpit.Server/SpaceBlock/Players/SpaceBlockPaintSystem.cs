using Content.Moshpit.Shared.Items;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockPaintSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SpaceBlockLoadoutSystem _loadouts = default!;
    [Dependency] private ItemTintSystem _tint = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPaintSprayerComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<SpaceBlockPaintSprayerComponent, BeforeRangedInteractEvent>(OnSpray);
    }

    private SpaceBlockTeam? HolderTeam(EntityUid user, EntityUid sprayer)
    {
        if (_hands.GetActiveItem(user) != sprayer || !TryComp<SpaceBlockPlayerComponent>(user, out var player) ||
            player.Watching || !_ticker.IsGameRuleActive<SpaceBlockRuleComponent>())
            return null;

        return player.Team;
    }

    private void OnVerbs(EntityUid uid, SpaceBlockPaintSprayerComponent sprayer, GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || HolderTeam(args.User, uid) is not { } team)
            return;

        var category = new VerbCategory("spaceblock-paint-menu", null);
        void AddMode(ProtoId<LoadoutPrototype>? shade, string label, int priority)
        {
            args.Verbs.Add(new Verb
            {
                Category = category,
                Text = label,
                Priority = priority,
                Disabled = sprayer.Shade == shade,
                Act = () =>
                {
                    sprayer.Shade = shade;
                    _popup.PopupEntity(label, args.User, args.User);
                },
            });
        }

        var shades = _loadouts.Catalog.Shades;
        var choices = ProtoMan.Index(_loadouts.Catalog.ShadeGroup).Loadouts;
        var priority = choices.Count;
        foreach (var id in choices)
            AddMode(id, shades[id].NameFor(team), priority--);
        AddMode(null, Loc.GetString("spaceblock-paint-strip"), 0);
    }

    private void OnSpray(EntityUid uid, SpaceBlockPaintSprayerComponent sprayer, BeforeRangedInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target ||
            HolderTeam(args.User, uid) is not { } team)
            return;

        // Consume the click before bags, crates or lathes can insert the sprayer.
        args.Handled = true;
        if (Paused(uid) || sprayer.NextSpray > _timing.CurTime)
            return;

        if (target == uid || !_whitelist.CheckBoth(target, sprayer.Blacklist, sprayer.Whitelist))
        {
            _popup.PopupEntity(Loc.GetString("spaceblock-paint-invalid"), args.User, args.User);
            return;
        }

        Color? paint = null;
        if (sprayer.Shade is { } shade)
        {
            // A prototype reload can retire the selected shade while the sprayer is in use.
            if (!_loadouts.Catalog.Shades.TryGetValue(shade, out var colors))
            {
                _popup.PopupEntity(Loc.GetString("spaceblock-paint-shade-unavailable"), args.User, args.User);
                return;
            }
            paint = colors.ColorFor(team);
        }

        if (!_tint.Paint(target, paint, sprayer.Shader))
            return;

        sprayer.NextSpray = _timing.CurTime + sprayer.Cooldown;
        var location = _transform.ToCoordinates(_transform.GetMapCoordinates(target));
        _audio.PlayPvs(sprayer.Sound, location);
        var mist = SpawnAtPosition(sprayer.Mist, location);
        if (paint is { } color)
            _tint.SetColor((mist, Comp<ItemTintComponent>(mist)), color);
    }
}
