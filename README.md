# StepSignal

A Windows stereo equalizer for PUBG PC. Make footsteps easier to pick out on ordinary headphones by reducing wind rumble, bringing out contact sounds and controlling loud peaks.

**[Download the Windows x64 installer](https://github.com/Ajhon10/StepSignal/releases/latest/download/StepSignal-Setup-x64.msi)** · [Portable EXE](https://github.com/Ajhon10/StepSignal/releases/latest/download/StepSignal.exe) · [Release notes and checksums](https://github.com/Ajhon10/StepSignal/releases/latest)

![StepSignal showing the Footsteps profile, EQ response and stereo playback controls](docs/stepsignal.png)

## Install on Windows

Use 64-bit Windows 10 or 11 with .NET Framework 4.7.1 or newer. Run the MSI to install for your Windows account and open StepSignal from Start. To uninstall, use Windows Settings → Apps → Installed apps. Your preferences remain available for a later installation. The portable EXE also works on its own.

The binaries are unsigned. Windows may show an unknown publisher warning. Compare the SHA-256 digest from `Get-FileHash .\StepSignal-Setup-x64.msi` with the file in the release before installing.

**Live audio needs a separate playback device.** The installer includes the app and listening test. It leaves drivers, game files and Windows routing unchanged.

## Try it with your headphones

1. Start with your Windows headphone volume low. Select your headphones under **Listen on**.
2. Choose **Footsteps** and press **Test audio**. The eight-second test moves simulated footsteps from left to right through wind. It requires no game or second device.
3. Use **Bypass** to hear the original at the same app volume. **Enable effects** restores processing. The output ceiling stays active in both modes.
4. Compare **Balanced** if the sound is too sharp, or **Wind cut** if low rumble is still distracting. Presets preserve your headphone level. **Reset mix** restores Footsteps and 65% app output.

## Route live game audio

The live path is **PUBG → separate Windows playback device → StepSignal → headphones**. Windows loopback copies the playback mix. Using headphones for both ends would feed the sound back into itself. Other apps on the game device will also be processed.

1. Keep headphones as the Windows default. For the game, use a separate silent stereo output. A spare output works if its physical speakers can be turned off independently. Muting the endpoint in Windows can also silence capture. Laptop speakers can play the original in the room.
2. If you need a silent device, the optional [VB-CABLE driver from VB-Audio](https://vb-audio.com/Cable/) provides one. Follow the vendor's installation and restart instructions. Restore headphones as the Windows default if the installation changed it. StepSignal does not install drivers.
3. With PUBG producing sound, click **Open volume mixer**. Expand **PUBG** or **TslGame** in Windows and set its output to **CABLE Input** or your spare device. Leave voice chat on your headphones if you want it unaffected. Restart the game if it keeps playing through the old device.
4. Click the refresh arrow in StepSignal. Under **PUBG output** pick that same playback device. With VB-CABLE, choose **CABLE Input**, since StepSignal reads its playback mix directly. Choose the real headphones under **Listen on**. Leave Windows “Listen to this device” off.
5. Click **Start live audio**. The bottom bar changes from **Waiting** to **Live** when audio arrives. Watch the L/R meters and adjust in training mode first. Minimize StepSignal while playing.

**To undo routing**, stop live audio and return PUBG's output to **Default** in Windows Volume mixer. Closing the app releases both devices. Windows remembers its own per-app route independently.

## Tune by ear

| Control | Effect |
| --- | --- |
| Footstep detail | Raises broad areas near 810 Hz and 2.35 kHz. Reduce it if impacts or voices sound harsh. |
| Wind reduction | Cuts bass rumble, some low mids and high hiss. Too much can thin out footsteps. |
| Loud sound control | Reduces strong peaks on both channels together. Lower it if quiet sounds dip too much after a shot. |
| Headphone level | Changes only StepSignal's output. It leaves Windows volume alone. |

The graph shows the static EQ curve. Peak control and output volume are separate. Wind, shots, voices and footsteps share frequencies. The app cannot identify an enemy, isolate every footstep, or remove every background sound. The extra audio route adds some delay. No in-game delay or detection improvement is guaranteed.

**If you hear silence or an echo**, verify the Volume mixer output and both device names. Check the game's volume, the source device volume, StepSignal's mixer volume and the headphone level. Stop any other live monitor for the same feed. Use two-channel stereo at 48 kHz on both devices if available. A Bluetooth hands-free mode or multichannel surround device can prevent startup. After changing devices, stop, refresh and select again.

## Option for a single playback device

If you already use [Equalizer APO](https://sourceforge.net/p/equalizerapo/wiki/Documentation/) on your headphones, the [three optional text profiles](Equalizer%20APO/) can apply static EQ directly. Back up your current configuration. In Configuration Editor, add **one** profile using an Include entry scoped to your headphones. Turn the entry off to revert. Leave PUBG routed directly to the headphones and StepSignal live processing off. This affects other sounds on the same output and includes preamp headroom. These files provide fixed filters only. They do not communicate with the app or provide its live peak control.

## Local behavior

StepSignal processes sound in memory. It only lists active playback devices. It never opens a microphone, records live audio to disk, reads game memory, modifies game files, or changes audio routing. The website and Windows settings links open only when clicked. Settings are stored in `%LOCALAPPDATA%\StepSignal\settings.txt`. Delete that file while the app is closed to reset saved preferences. Bypass and running state are temporary.

Press **F1** for the setup guide and **Esc** to close it. Use Tab and the arrow keys for tuning. This is an independent utility without affiliation with PUBG or KRAFTON.

## Build and verification

The project uses Visual Studio 2022 MSBuild, the .NET desktop workload and the .NET Framework 4.7.1 targeting pack. There are no NuGet dependencies. From a Visual Studio Developer PowerShell in this folder, run the following commands.

```powershell
MSBuild.exe tests\Checks.csproj /p:Configuration=Release
& '.\tests\bin\Checks.exe' --offline
& '.\tests\bin\Checks.exe' --devices
```

The optional `build.ps1` helper locates MSBuild for environments that allow local PowerShell scripts. Use `-Test` for offline checks or `-Devices` for the additional hardware checks. The device checks open two playback devices, generate silence and mute the app's output internally. No Windows volume settings are changed. Screenshots from test devices appear in `tests\bin`. See [engineering notes](docs/ENGINEERING_ACCEPTANCE.md) for results and limitations.

### Build the installer

Extract [WiX 3.14.1 portable binaries](https://github.com/wixtoolset/wix3/releases/tag/wix3141rtm) to `obj\wix-tools\bin` with `candle.exe` and `light.exe` directly inside. The SHA-256 for `wix314-binaries.zip` used here is `6AC824E1642D6F7277D0ED7EA09411A508F6116BA6FAE0AA5F2C7DAA2FF43D31`. The compiler tools are build-only.

Run `MSBuild.exe installer\Package.proj /p:Configuration=Release` with Windows Installer available. Pass `/p:WixBin=...` if using another WiX folder. This runs the offline checks, generates the wizard artwork and writes the MSI, standalone EXE and SHA256SUMS.txt to `bin\Release`. Each package build generates a new MSI identity. Publish the exact installer you tested.
