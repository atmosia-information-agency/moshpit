using Content.Shared.CCVar;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;

namespace Content.Client.Audio;

public sealed partial class ContentAudioSystem
{
    public void PlayMachineOpenSound()
    {
        var gain = _configManager.GetCVar(CCVars.InterfaceVolume);
        if (gain <= 0f)
            return;

        var parameters = AudioParams.Default.WithPitchScale(1.3f).WithVolume(SharedAudioSystem.GainToVolume(gain));
        _audio.PlayGlobal("/Audio/Machines/quickbeep.ogg", Filter.Local(), false, parameters);
    }
}
