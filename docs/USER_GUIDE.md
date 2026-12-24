# EvoMute: user guide

[Polski](USER_GUIDE.pl.md)

## What happens and when

**Automation > Mute when** decides. The same page lists the steps for your current settings.

### "I speak (speech detection)"

1. EvoMute listens to the microphone: only while another program uses it (dictation, for example) or all the time, as set by
   "Listen only while another application uses a microphone". While the EvoMute window is open it always listens.
2. When you start speaking, the sound is muted or lowered.
3. When you are silent for the restore time (1200 ms by default), the sound comes back.

### "the headset microphone is in use"

1. EvoMute **does not listen** to the microphone, so Overview then shows no microphone level and no speech detection.
2. When another program opens the microphone of a **Bluetooth headset**, the sound is muted. A wired or built-in microphone does
   not trigger this.
3. When the program releases the microphone and the headset is back in good quality (usually about 5 s), the sound comes back.

With "Do nothing during calls" switched on, nothing is muted during a call in Teams, Zoom, Discord and similar programs, in either
mode. Discord used for game voice chat counts too.

## First start

EvoMute asks three things: which microphone, what happens with its sound (it stays in memory; nothing is recorded), and when to
mute: whenever you speak, or only while another program, such as dictation, uses the microphone. You can change all of it later.

## Calls in a browser

When a browser records, EvoMute cannot know whether it is a call or dictation, so it asks. Click the message (or *This is a
call: do not mute* in the tray menu) and it does not mute while the browser records. Turn the question off under
*Automation*.

## Fit to my voice

*Advanced settings*, then *Automation > Fit to my voice*: speak normally for 5 seconds. Sounds clearly quieter than your voice
are ignored from then on.

## Advanced settings

*Applications*, *Profiles*, *Keyboard shortcuts*, *Diagnostics* and the sliders appear after you turn on *Advanced settings* at the
bottom of the window.

## Loudspeakers

EvoMute is meant for headphones. If it mutes four times right after giving the sound back, it takes that for the loudspeakers
feeding the microphone, stops automatic muting for two minutes and says so.

## Keyboard shortcuts

Ctrl+Alt with A, C, E, L, N, O, S, X or Z cannot be a shortcut: on many keyboards these type letters with AltGr.

## The meters do not move

Below the microphone name, Overview gives the reason: EvoMute is off or paused, a call is going on, or the headset trigger is
selected.

## Muting modes (Audio and devices > Mode)

| Mode | What it does |
|---|---|
| Complete silence | mutes the whole audio output |
| Selected applications | mutes applications one by one, as the rules say |
| Lower the volume | lowers the volume to the chosen value |

Rules on the **Applications** page can, for example, never mute one program.

## Profiles

A profile remembers microphone, output, trigger, mode, sensitivity, times and application rules. Language, theme, shortcuts and
updates are shared by all profiles.

* Changing a setting always changes the **active** profile.
* The built-in profiles (Default, Gaming, Work, Meetings, Streaming) have no rules of their own. Until you use one, it has the
  settings of Default. They cannot be deleted or renamed.
* **Activate** switches now. **Use at start** chooses the profile after starting.
* **Programs that switch on this profile** takes program names separated by commas, such as `StarCraft*, obs64` (`*` stands for
  any text). While such a program runs the profile is switched on; when it closes, the previous one returns. A profile you choose
  by hand in the meantime stays. The field is saved when you click outside it.

You need profiles only for different settings, say for a game and for dictation. Otherwise keep Default.

## Problem notifications (Settings)

A balloon next to the clock says that something stops EvoMute from working: no microphone or no access to it, a disconnected
audio output, an internal error; it also announces a new version. The warning about muting longer than 10 minutes is always
shown, even with this option off.
