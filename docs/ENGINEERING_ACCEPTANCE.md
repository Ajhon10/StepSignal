# StepSignal engineering record

## Architecture and operating assumptions

The user delegated stack selection and requested storage under PERSONAL. This is one portable x64 Windows desktop app for a single local player. C# 7.3, WPF/XAML, .NET Framework 4.7.1 target, Visual Studio 2022 MSBuild, and WASAPI shared mode use the machine's installed toolchain. The local runtime reported .NET Framework 4.8.1. No server, hosting, database, accounts, telemetry, game plugin, administrator privileges or third-party libraries are part of the executable. Network service, datastore and distributed capacity gates do not apply.

The UI uses a dark steel shell with amber emphasis, a custom waveform mark, condensed headings and an EQ plot. Colors and iconography are original. The two columns keep routing and gain controls in view while adjusting a profile. Status text accompanies the colored indicators. Short windows scroll, and the setup guide has a contained tab sequence.

### Audio and data path

- A user picks an enumerated playback endpoint and a different headphone endpoint. Input choices exclude microphones. Only live mode reads the selected endpoint's full shared mix. The same endpoint is rejected in both the UI and engine. Windows retains control of per-app device assignments.
- A dedicated worker opens the playback loopback and render clients, waits for device events, processes interleaved stereo floats and submits stereo audio for rendering. A bounded 40 ms queue drops old frames on overflow. Startup targets about 15 ms of input. The render target is capped at 30 ms of queued frames. These are buffering parameters, not a measurement of total delay. Devices have independent clocks. Under load or clock drift, gaps or skipped frames are possible.
- Five normalized filters share coefficients with the graph. Separate channel histories and linked dynamics retain stereo cues. Smooth EQ, bypass and output updates run without per-frame heap allocations. A linked peak ceiling of 0.84 precedes the app volume. This is a digital limit, never a guarantee of acoustic loudness. Stereo mix rates from 32 to 192 kHz are accepted. The source must expose 32-bit float mix samples. Windows handles render format conversion.
- The simulated test recording is an original fixed eight-second, 48 kHz, two-channel PCM16 WAV embedded in the executable. It bypasses capture. Both modes share the processor and render path. No live audio is saved.
- Settings contain the four validated slider values and endpoint identifiers, stored per user in a small UTF-8 file and replaced atomically. Unreadable or malformed settings fall back to defaults. Starting live audio always needs a user action. Audio errors close the streams and return control to the user. Manual refresh and re-selection recover from hardware changes.
- The two fixed links launch Windows settings and the VB-Audio website only on request. The app never installs a driver or touches game files, sessions, memory or process controls. No claims about game publisher approval are made.

## Local verification on 18 December 2026

| Item | Result |
| --- | --- |
| Release artifact | `bin/Release/StepSignal.exe`, x64 GUI, SHA-256 `3B01CFE7B802B114B619F7EFB88E40FCC5ED27B162D0923502E8026A5341B23C`. Matched the assembly in the test directory. |
| Build and startup | Visual Studio 2022 MSBuild compiled the app and checks. Windows startup was responsive. Window closed with exit code 0. No package restore required. |
| Test run | `MSBuild.exe tests\Checks.csproj /p:Configuration=Release`, then `tests\bin\Checks.exe --devices`. 39 checks passed, including 32 offline checks. |
| DSP | At 48 kHz the Footsteps mix gave −10.22 dB at 60 Hz and +5.32 dB at 2352 Hz with full app gain on low-level tones. Plot and signal matched across 32, 44.1, 48, 96 and 192 kHz. Stereo ratio, silence, bypass, saturation, 1,000 fast setting changes and queue wrap were checked. Processing the eight-second fixture took 14 ms in one offline run. This does not measure monitoring latency. |
| Windows audio | Two real playback devices enumerated. Silent hardware tests checked preview cancellation, a missing device, full preview completion and approximately ten seconds of loopback to a separate muted app output with 478,080 frames submitted. No Windows audio settings changed. |
| Interface | Off-screen WPF renders inspected at 805×530, 895×645, 944×620, 1010×708 and 1230×813 using fixture device names. Checked scroll access, guide visibility, presets, bypass, same-device rejection, no-device handling and recovery. Visual review caught an extra plot line and clipped actions at laptop height. Both were corrected and rechecked. |
| Optional EQ files | Parsed the three profiles and evaluated filter response and relative step-window energy against the simulated clip. Equalizer APO itself was not installed or tested. |
| Review | Local source keyword check found no secret markers. There are no bundled NuGet or driver dependencies. |

## Delivery and acceptance

The Windows x64 release contains the portable executable, a per-user MSI and a SHA-256 manifest. The binaries are unsigned. The installer registers a Start menu shortcut and an uninstall entry. It does not install an audio driver or change the mixer. The initial custom-path test found that uninstallation removed the registration but left the application file. The revised installer restores the recorded install path for maintenance. A repeat install to a custom folder, payload hash check, Start shortcut check, installed app startup and uninstall all passed. The verified MSI SHA-256 is `756A2140BC1804A5A520F78E67B2DE77A971368FC54109E2AF21ABBDBE5AB0FE`.

MSBuild ran the 32 offline checks as part of packaging. WiX 3.14.1 validation produced ICE91 for the intentional per-user installation directory. Machine-wide deployment is unsupported. The compiler archive checksum matches the [WiX hash pinned by Tauri](https://github.com/tauri-apps/tauri/blob/dev/crates/tauri-bundler/src/bundle/windows/msi/mod.rs). Wizard artwork is built in C# and requires no script policy changes.

Live game listening, perceived direction, long-session stability, device-specific latency, virtual cable routing, physical headphone loudness and assistive technology behavior still need evaluation on the player's setup. The remaining product decision is the user's preferred profile and gain. Compare profiles in training mode with a comfortable starting level. Confirm that the L/R cues match the game, voice chat stays on the intended output and the monitor introduces acceptable delay. Stop processing and restore PUBG output to Default in Windows to roll back.

Technical references include [WASAPI loopback](https://learn.microsoft.com/en-us/windows/win32/coreaudio/loopback-recording), [rendering](https://learn.microsoft.com/en-us/windows/win32/coreaudio/rendering-a-stream), [Windows audio stream flags](https://learn.microsoft.com/en-us/windows/win32/coreaudio/audclnt-streamflags-xxx-constants), [Volume mixer settings URI](https://learn.microsoft.com/en-us/windows/apps/develop/launch/launch-settings), [W3C Audio EQ Cookbook](https://www.w3.org/TR/audio-eq-cookbook/) and [Equalizer APO configuration](https://sourceforge.net/p/equalizerapo/wiki/Configuration%20reference/).
