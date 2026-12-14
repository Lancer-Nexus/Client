using System.IO;
using System.Numerics;

namespace LibreLancer.Media;

internal enum AudioEvent
{
    Play,
    Stop,
    Set3D,
    SetPosition,
    SetVelocity,
    SetAttenuation,
    SetPitch,
    SetDistance,
    SetCone,
    SetDirection,
    SetListenerPosition,
    SetListenerVelocity,
    SetListenerOrientation,
    StopAll,
    SetMasterGain,
    SetCategoryGain,
    MusicPlay,
    MusicStop,
    ReopenSDL3DeviceForSmoke,
    InspectSDLVoiceGainForSmoke,
    Quit
}

internal struct AudioEventMessage
{
    public System.Threading.Tasks.TaskCompletionSource<float>? GainCompletion;
    public AudioEvent Type;
    public SoundInstance Instance;
    public SoundData.SoundDataRef? DataRef;
    public Stream Stream;
    public Vector3 Data;
    public Vector3 Data2;
    public System.Threading.Tasks.TaskCompletionSource<bool>? Completion;
}
