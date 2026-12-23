# macOS feasibility

macOS is **not** supported and nothing here was tried. This is an assessment from knowledge of the platform; every point has to
be confirmed with current Apple documentation and a prototype before it is relied on.

## What could be kept

`EvoMute.Core` (state machine, rules, profiles, journal), `EvoMute.Vad` (ONNX Runtime has macOS builds) and `EvoMute.Updates`
have no user interface and no Windows calls of their own; Windows Core Audio is in `EvoMute.Audio.Windows`, WPF in the
application project and Velopack behind `IUpdateBackend`.

## What has to be written

| Area | Options and limits |
|---|---|
| Interface | Avalonia keeps C# and the view models; a native SwiftUI shell looks right but needs a bridge to the .NET core. |
| Microphone | Core Audio capture; needs the user's microphone permission and a usage text. |
| Output volume | The default device volume and mute can be controlled; some devices (HDMI, some USB) offer no volume control. |
| **Volume per application** | There is no public equivalent of Windows audio sessions. Newer macOS has Core Audio process taps, which may allow muting a process; otherwise a virtual audio driver is needed. This is the main risk: rules per application may not be possible in the same form. |
| Who uses the microphone | Telling which other program records is limited compared with Windows. |
| Global shortcuts, autostart | Available; may need Accessibility permission, and login items have their own API. |
| Distribution | Developer ID signing and notarization need a paid Apple developer account. |
| Updates | Velopack supports macOS; signing and notarization are part of its packing. |

## Suggested first experiments

1. Mute and restore the default output, and survive a killed process.
2. Mute one application with a process tap.
3. Detect that another program opened the microphone.

Only the results of these three justify a plan. Do not promise the same features.
