using Content.Server.GameTicking;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockGrenadeSystem : EntitySystem
{
    [Dependency] private ServerGameTicker _ticker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CartridgeAmmoComponent, MapInitEvent>(OnCartridgeInit);
    }

    // Cover loose, printed and preloaded rounds for every launcher that takes grenade cartridges.
    private void OnCartridgeInit(Entity<CartridgeAmmoComponent> cartridge, ref MapInitEvent args)
    {
        var projectile = cartridge.Comp.Prototype.Id switch
        {
            "BulletGrenadeBlast" => "SpaceBlockGrenadeBlast",
            "BulletGrenadeFrag" => "SpaceBlockGrenadeFrag",
            "BulletGrenadeBaton" => "SpaceBlockGrenadeBaton",
            "BulletGrenadeFlash" => "SpaceBlockGrenadeFlash",
            "BulletGrenadeEMP" => "SpaceBlockGrenadeEMP",
            "BulletGrenadeCleanade" => "SpaceBlockGrenadeCleanade",
            _ => null,
        };
        if (projectile != null && _ticker.IsGameRuleActive<SpaceBlockRuleComponent>())
            cartridge.Comp.Prototype = projectile;
    }
}
