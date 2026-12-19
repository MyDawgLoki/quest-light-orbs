# Light Orbs (Meta Quest 3S mixed reality)

You see your room in passthrough and control everything with your bare hands. Turn your palm up and a palette of colored light orbs appears.
Pinch one, throw it at a real lamp (saved as a spatial anchor), and a virtual light shows up on the room mesh using Meta Passthrough
Relighting (MRUK EffectMesh + HighlightsAndShadows). The same **LightDirector** also sends the action to real devices on your Wi-Fi:
**Govee** LEDs (UDP LAN API), the **Hisense Roku TV** (Roku ECP over HTTP), and **Deako** switches (local TCP API).
A "black hole" gesture with both fists blacks everything out.

This is the first deliverable: the project skeleton plus Phase 0–1, and the home-device code for later phases.
Start with **SETUP.md**.

## Package versions (checked 2026-12-13)

| Package | Version | Source |
|---|---|---|
| com.meta.xr.sdk.core (Meta XR Core SDK) | 210.0.0 | https://npm.developer.oculus.com/com.meta.xr.sdk.core (dist-tag latest, published 2026-12-02; requires Unity 6000.0.66f2+) |
| com.meta.xr.sdk.interaction.ovr (Interaction SDK) | 210.0.0 | https://npm.developer.oculus.com/com.meta.xr.sdk.interaction.ovr (pulls com.meta.xr.sdk.interaction 210.0.0) |
| com.meta.xr.mrutilitykit (MR Utility Kit) | 210.0.0 | https://npm.developer.oculus.com/com.meta.xr.mrutilitykit (requires Unity 6000.0.66f2+) |
| com.unity.xr.openxr | 1.18.1 | packages.unity.com dist-tag latest |
| com.unity.xr.management | 4.6.1 | packages.unity.com dist-tag latest |
| com.unity.render-pipelines.universal | 17.0.4 | Unity 6 core package. The editor's bundled URP is what actually gets used; use Option B in SETUP if it complains |

The scoped registry is `https://npm.developer.oculus.com` with scope `com.meta.xr`.
The Meta APIs used in the scripts were checked against the actual v210 package sources (OVRSpatialAnchor async API, OVRHand,
OVRSkeleton bone IDs, OVRPermissionsRequester, OVRPassthroughLayer, MRUK.RegisterSceneLoadedCallback / GetCurrentRoom,
MRUKRoom.Raycast, EffectMesh.MeshMaterial/Labels/CastShadow, shader `Meta/MRUK/Scene/HighlightsAndShadows` and its
`_ShadowIntensity` / `_HighLightAttenuation` properties). Anything that could not be confirmed is marked `// VERIFY`.

## File map

```
quest-light-orbs/
├─ README.md                      this file
├─ SETUP.md                       Windows install → build → sideload → device checklist → Phase 1 acceptance
├─ Packages/
│  ├─ manifest.json               Meta scoped registry + Meta XR Core / Interaction / MRUK 210.0.0, URP, OpenXR
│  └─ manifest.additions.json     the same Meta/XR entries for merging into a fresh URP project (Option B)
├─ Assets/
│  ├─ Plugins/Android/AndroidManifest.xml   INTERNET, Wi-Fi state, multicast, cleartext HTTP, hand tracking, passthrough, scene, anchors
│  └─ LightOrbs/Scripts/
│     ├─ PassthroughBootstrap.cs  turns on passthrough, transparent camera, asks for the Scene permission
│     ├─ RoomLoader.cs            MRUK scene loaded → EffectMesh with the HighlightsAndShadows relight material
│     ├─ LampTargetStore.cs       OVRSpatialAnchor save/load + lamp_targets.json (kind virtual|govee|roku|deako)
│     ├─ TrackedHand.cs           OVRHand/OVRSkeleton wrapper: pinch (with hysteresis), pinch point, palm pose, velocity, fist amount
│     ├─ PalmPalette.cs           palm-up arc of colored orbs
│     ├─ OrbInteractor.cs         pinch-grab from the palette, carry, flick to throw
│     ├─ LightOrb.cs              orb physics, hits on surfaces and anchored targets
│     ├─ AimAssist.cs             cone pick + ballistic correction toward a lamp target
│     ├─ LightDirector.cs         virtual point lights + sending actions to Govee / Roku / Deako; Blackout / Restore
│     ├─ VoidGesture.cs           two fists together = blackout, hands thrown wide = restore
│     ├─ TvRemotePanel.cs         palm TV panel (Power/Vol/Mute/Play/Home/D-pad/HDMI) for ISDK poke buttons
│     ├─ Feel.cs                  audio/visual feedback hooks (stub)
│     └─ Home/
│        ├─ GoveeBridge.cs        UDP scan (239.255.255.250:4001 → :4002) and commands (:4003), throttled per device
│        ├─ RokuBridge.cs         UnityWebRequest empty POST /keypress/{Key}, GET /query/device-info
│        ├─ DeakoBridge.cs        TCP :23, CRLF JSON, 800 ms throttle, auto-reconnect, device and state tracking
│        ├─ MulticastLock.cs      Android WifiManager.MulticastLock via AndroidJavaObject
│        └─ Core/                 plain C# with no UnityEngine (asmdef noEngineReferences); covered by unit tests
│           ├─ MiniJson.cs        small JSON reader/writer
│           ├─ GoveeProtocol.cs   scan/turn/brightness/colorwc/devStatus build + parse
│           ├─ RokuProtocol.cs    key whitelist, URLs, device-info XML parse
│           ├─ DeakoProtocol.cs   DEVICE_LIST/CONTROL/PING build, DEVICE_FOUND/EVENT/error parse, LineSplitter
│           ├─ CommandThrottle.cs time-gated queue with per-key coalescing (Deako 800 ms)
│           └─ LightOrbs.Home.Core.asmdef
├─ tests/HomeCore.Tests/          dotnet 8 xUnit project that compiles Core/*.cs (80 tests, including loopback UDP/TCP/HTTP fakes)
└─ tools/
   ├─ lan_smoke_test.py           PC-side LAN check (stdlib only, read-only by default, --self-test)
   └─ merge_manifest.py           merges Meta packages into an existing Unity manifest
```

## Running the tests (any OS with the .NET 8 SDK)

    cd tests/HomeCore.Tests
    dotnet test

    python3 tools/lan_smoke_test.py --self-test

## Phases

0. Project + passthrough. **(this deliverable)**
1. Room relighting with one virtual light on the EffectMesh. **(this deliverable; acceptance check in SETUP.md)**
2. Hands: palm palette, pinch-grab, throw (scripts ready).
3. Lamp targets: spatial anchors + JSON (script ready; placement UI still to build).
4. Aim assist + hit lights (scripts ready).
5. Govee + Roku integration (bridges ready; Core is unit-tested).
6. Feel / juice, void gesture polish.
7. Deako switches (bridge ready; on-device mDNS discovery still to do).
