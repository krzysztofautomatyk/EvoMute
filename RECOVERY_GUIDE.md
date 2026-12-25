# Recovery guide

## Sound stays muted or too quiet

1. Start EvoMute again. It undoes what its journal records.
2. Or run it with `--restore`, which only restores and exits:

   ```powershell
   & "$env:LOCALAPPDATA\EvoMuteApp\current\EvoMute.Wpf.exe" --restore
   ```

   Exit code 1 means that another EvoMute process was still restoring and nothing was done; run it again.

3. Or unmute in Windows: **Settings > System > Sound > Volume mixer**. Windows remembers a mute per program.

The emergency shortcut `Ctrl+Alt+Shift+R` restores while the program runs.

## A device or program was disconnected or closed while muted

Windows remembers its mute. EvoMute undoes it when the device or program is back, for up to 30 days. After that, or if EvoMute was
uninstalled in the meantime, unmute it yourself (3. above). **Before you uninstall**, connect such devices and start EvoMute once.

## The program does not start after an update

Start it twice more. After two failed starts it goes back to the previous version by itself. If it cannot, install the previous
`Setup.exe` from the releases page; settings are kept.

## Settings are wrong after an update

`%LOCALAPPDATA%\EvoMute\settings.before-update.json` holds the settings from before the last update. Close EvoMute, copy it over
`settings.json`, start again.

## Start from scratch

Close EvoMute and rename `%LOCALAPPDATA%\EvoMute`. Do this only when `recovery.json` is not in it; otherwise restore first.

## Remove everything

Uninstall in **Settings > Apps**, then delete `%LOCALAPPDATA%\EvoMute` if you do not want to keep settings and logs.
