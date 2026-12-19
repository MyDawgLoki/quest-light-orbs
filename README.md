<h1 align="center">Light Orbs (quest-light-orbs)</h1>

<p align="center">
  A mixed-reality experiment for Meta Quest 3 and Quest 3S: see your real room in passthrough, pull colored light orbs
  from a palm palette with your bare hands, and throw them at lamps to light up the room and control real Wi-Fi devices.
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/platform-Meta%20Quest%203%20%2F%203S-7c5cff">
  <img alt="Unity" src="https://img.shields.io/badge/Unity-6%20LTS-000000">
  <img alt="Meta XR SDK" src="https://img.shields.io/badge/Meta%20XR%20SDK-210-0a66c2">
</p>

---

## What it is

You see your room in passthrough and control everything with your bare hands. Turn your palm up and a palette of colored light orbs appears. Pinch one, throw it at a real lamp (saved as a spatial anchor), and a virtual light shows up on the room mesh using Meta Passthrough Relighting (MRUK EffectMesh + HighlightsAndShadows).

The same **LightDirector** can also send the action to real devices on your Wi-Fi: **Govee** LED lights (UDP LAN API), a **Roku TV** (Roku ECP over HTTP) and **Deako** light switches (local TCP API). A "black hole" gesture with both fists blacks everything out.

This repository contains the project skeleton and Phase 0 to 1 (passthrough and room relighting), plus the hand, orb and home-device code written for the later phases. Start with [SETUP.md](SETUP.md) for the full Windows setup, build and sideload walkthrough.

## How it works

- **Passthrough and room mesh.** `PassthroughBootstrap` turns on passthrough, makes the camera transparent and asks for the Scene permission. When MRUK reports the scene loaded, `RoomLoader` puts the relight material on the EffectMesh so virtual lights brighten the real walls and floor and cast soft shadows.
- **Hands.** `TrackedHand` wraps OVRHand and OVRSkeleton and reports pinch (with hysteresis), pinch point, palm pose, velocity and fist amount. `PalmPalette` shows the arc of orbs when the palm faces up, `OrbInteractor` handles grab, carry and flick-to-throw, and `LightOrb` handles orb physics and hits.
- **Lamp targets.** `LampTargetStore` saves and loads OVRSpatialAnchors plus `lamp_targets.json`, where each target has a kind: `virtual`, `govee`, `roku` or `deako`.
- **Devices.** The protocol code in `Assets/LightOrbs/Scripts/Home/Core` is plain C# with no UnityEngine dependency, so it is covered by ordinary .NET unit tests. The bridges add throttling, reconnects and Android multicast handling.

## Features

### Mixed reality
- Color passthrough of your real room, with hand tracking instead of controllers.
- Room relighting: virtual point lights brighten nearby real walls and floors with a soft falloff, and real furniture casts soft shadows.

### Hand interactions
- **Palm palette:** turn a palm up to show an arc of colored light orbs.
- **Pinch, carry and throw:** pinch an orb from the palette and flick to throw it.
- **Aim assist:** cone target pick plus ballistic correction toward a lamp target.
- **Void gesture:** two fists together triggers a blackout; hands thrown wide restores.
- **TV remote panel:** a palm panel with Power, Volume, Mute, Play, Home, D-pad and HDMI buttons for Interaction SDK poke buttons.
- `Feel.cs` provides audio and visual feedback hooks (currently a stub).

### Home devices
- **Govee:** UDP scan (multicast 239.255.255.250 port 4001, replies on 4002) and commands on port 4003, throttled per device. Supports scan, turn, brightness, color and status.
- **Roku:** keypresses as empty POST requests to `/keypress/{Key}` with a key whitelist, and `GET /query/device-info`.
- **Deako:** TCP port 23 with CRLF-delimited JSON, an 800 ms throttle, auto-reconnect, and device and state tracking.
- Android `WifiManager.MulticastLock` so multicast discovery works on the headset.

### Testing tools
- `tests/HomeCore.Tests`: a .NET 8 xUnit project that compiles the Core protocol code, including loopback UDP, TCP and HTTP fakes.
- `tools/lan_smoke_test.py`: a PC-side LAN check (standard library only) that is read-only unless you add an action flag.
- `tools/merge_manifest.py`: merges the Meta packages into an existing Unity manifest.

## Phases

| Phase | Status |
|---|---|
| 0. Project + passthrough | This deliverable |
| 1. Room relighting with one virtual light on the EffectMesh | This deliverable; acceptance check in SETUP.md |
| 2. Hands: palm palette, pinch-grab, throw | Scripts ready |
| 3. Lamp targets: spatial anchors + JSON | Script ready; placement UI still to build |
| 4. Aim assist + hit lights | Scripts ready |
| 5. Govee + Roku integration | Bridges ready; Core is unit-tested |
| 6. Feel / juice, void gesture polish | Planned |
| 7. Deako switches | Bridge ready; on-device mDNS discovery still to do |

## Requirements

- Meta Quest 3 or Quest 3S with Developer Mode turned on, and a USB-C data cable.
- Windows PC with Unity Hub and a **Unity 6 LTS** editor, **6000.0.66f2 or newer**, with **Android Build Support** (OpenJDK and Android SDK & NDK Tools).
- Meta XR Core SDK, Interaction SDK and MR Utility Kit 210.0.0 (downloaded by the Package Manager from `https://npm.developer.oculus.com`).
- Optional: Meta Quest Developer Hub for sideloading and logs.
- For the tests: the .NET 8 SDK and Python 3.
- For device control: the headset and devices on the same Wi-Fi with client isolation off; Govee **LAN Control** on; Roku **Control by mobile apps** enabled; a Deako switch acting as the bridge on TCP port 23.

## Build from source

1. Clone the repository to a short path, because long paths break Android builds:

   ```powershell
   git clone https://github.com/MyDawgLoki/quest-light-orbs.git C:\Unity\quest-light-orbs
   ```

2. In Unity Hub, choose **Add > Add project from disk**, pick the folder and open it with Unity 6. The first import downloads the Meta packages.
3. Follow [SETUP.md](SETUP.md) sections 3 and 4 to run the Meta Project Setup Tool, set the Android player options, and build the `Main` scene from Meta Building Blocks.
4. Switch to the **Android** platform, add `Main.unity`, and use **Build And Run** with the Quest connected (or sideload the APK with MQDH or `adb install -r`).
5. In the headset, open **Library > Unknown Sources > LightOrbs** and allow the spatial data permission.

## How to test

Check the devices from the PC first (read-only by default):

```powershell
py tools\lan_smoke_test.py --roku 192.0.2.126
py tools\lan_smoke_test.py --govee-scan
py tools\lan_smoke_test.py --deako <deako-bridge-ip>
```

Run the unit tests:

```powershell
cd tests\HomeCore.Tests
dotnet test
python tools\lan_smoke_test.py --self-test
```

## Project layout

| Path | Contents |
| --- | --- |
| `Assets/LightOrbs/Scripts/` | Passthrough, room loading, hands, palette, orbs, aim assist, light director, gestures, TV panel and lamp targets |
| `Assets/LightOrbs/Scripts/Home/` | Govee, Roku and Deako bridges, multicast lock, and the engine-free `Core/` protocol code |
| `Assets/Plugins/Android/AndroidManifest.xml` | Network, multicast, hand tracking, passthrough, scene and anchor permissions |
| `Packages/` | Unity package manifest with the Meta scoped registry, plus additions for merging into a fresh URP project |
| `tests/HomeCore.Tests/` | xUnit tests for the Core protocol code |
| `tools/` | LAN smoke test and manifest merge helper |
| `SETUP.md` | Windows install, build, sideload, connection checklist and Phase 1 acceptance check |

## Contributing

Light Orbs is open source, and you are welcome to fork it and create your own branches. Only the maintainer can commit to this repository directly. If you want a change included, open a pull request from your fork; nothing is merged without the maintainer's approval.
