# Light Orbs: setup on Windows, build, and sideload to Quest 3S

This covers Phase 0 (project + passthrough) and Phase 1 (room relighting with one virtual light).
Package versions were checked against Meta's registry on 2026-12-13 (see README.md).

---

## 0. Before Unity: check the devices from your PC (5 minutes)

On the gaming PC, connected to the same Wi-Fi as the Quest:

    py tools\lan_smoke_test.py --roku 192.0.2.126
    py tools\lan_smoke_test.py --govee-scan
    py tools\lan_smoke_test.py --deako <deako-bridge-ip>

These checks are **read-only by default**; nothing changes unless you add an action flag such as
--roku-key VolumeMute, --govee-ip <ip> --color 255,80,0, or --deako-toggle <uuid>.
When Windows Firewall asks about Python, allow it on **Private** networks so the Govee replies on UDP 4002 can get in.
Don't have the Deako IP? Run `py -m pip install zeroconf` and then `py tools\lan_smoke_test.py --deako-discover`.
If something fails, go through the checklist in section 7.

---

## 1. Install Unity

1. Install **Unity Hub** from https://unity.com/download.
2. In Hub, go to **Installs > Install Editor** and pick a **Unity 6 LTS** editor, **6000.0.66f2 or newer**.
   Meta XR SDK v210 declares 6000.0.66f2 as its minimum.
   - VERIFY: If Hub only offers a newer Unity 6.x LTS (for example 6000.3), that should work too, since v210's minimum is 6000.0.
     If the Package Manager reports version conflicts, install the newest 6000.0.x LTS instead.
3. Under modules, tick **Android Build Support** along with both sub-items:
   **OpenJDK** and **Android SDK & NDK Tools**.
4. Optional: install **Meta Quest Developer Hub (MQDH)** from https://developers.meta.com/horizon/downloads/package/oculus-developer-hub-win
   (it's the easiest way to sideload and read logs).

## 2. Open the project

**Option A: open this folder directly (try this first)**
1. Unzip `quest-light-orbs.zip` to a short path, for example `C:\Unity\quest-light-orbs`. Long paths break Android builds.
2. In Unity Hub, choose **Add > Add project from disk** and pick the folder. Open it with your Unity 6 editor.
   Unity creates `ProjectSettings/` and `Library/` on first open. That's expected, because those files were deliberately not hand-written.
3. The first import downloads the Meta packages from `npm.developer.oculus.com` and takes several minutes.

**Option B: if Option A shows package errors**
1. In Unity Hub, create **New project > Universal 3D** (URP) with Unity 6, named **LightOrbs**.
2. Close Unity. Copy this zip's `Assets/LightOrbs`, `Assets/Plugins`, `tools/`, and `tests/` into the new project.
3. Merge the Meta registry and packages:
   `py tools\merge_manifest.py C:\Unity\LightOrbs\Packages\manifest.json`
4. Reopen the project.

## 3. Meta project setup

1. Open **Edit > Project Settings > XR Plug-in Management**. On the **Android** tab, tick **OpenXR**,
   then enable the **Meta XR Feature Group** (exact wording may differ slightly).
   - VERIFY: the Project Setup Tool (next step) may recommend this exact setup. If it does, follow its recommendation.
2. Open **Meta > Tools > Project Setup Tool** (or click the Meta icon in the status bar). On the Android tab, click **Fix All**,
   then **Apply All**. Repeat until nothing red is left. It sets the color space, graphics API (Vulkan), ARM64, IL2CPP,
   min API level, and other required options.
3. Under **Edit > Project Settings > Player > Android**:
   - **Other Settings > Application Entry Point** = **Activity**. This matches our `Assets/Plugins/Android/AndroidManifest.xml`
     (Unity 6 defaults to GameActivity).
   - **Other Settings > Allow downloads over HTTP** = **Always allowed**. Without it, Unity blocks the Roku `http://` calls.
   - **Publishing Settings > Custom Main Manifest** = on. Unity should pick up our existing file; if it creates a new one,
     replace it with ours.
   - **Package Name**: `com.example.lightorbs` (any reverse-DNS name works).
4. Under **Edit > Project Settings > Meta XR** (OVRProjectConfig), set **Target Devices** to **Quest 3** and **Quest 3S**.

## 4. Build the scene (Phase 0–1)

Create `Assets/LightOrbs/Scenes/Main.unity`. The quickest way is the **Meta > Building Blocks** window:

1. Remove the default Main Camera. Add the **Camera Rig** block (OVRCameraRig).
2. Add the **Passthrough** block. Then select the rig's **OVRManager** and set:
   - Quest Features > General: **Hand Tracking Support = Hands Only**, **Passthrough Support = Required**,
     **Scene Support = Required**, **Anchor Support = Enabled**.
   - Insight Passthrough: **Enable Passthrough** on.
   - Permission Requests On Startup: tick **Scene** (the PassthroughBootstrap script also asks).
3. Add the **Hand Tracking** block, so each hand has an OVRHand and an OVRSkeleton.
4. Add the **MR Utility Kit** block, or drag `Packages/Meta MR Utility Kit/Core/Tools/MRUK.prefab` into the scene. On MRUK, set
   Scene Settings > **Data Source = Device With Prefab Fallback** and **Load Scene On Startup = on**.
5. Drag `Packages/Meta MR Utility Kit/Core/Tools/EffectMesh.prefab` into the scene and turn on its **Colliders** option.
6. Create an empty object **LightOrbs**. Add **PassthroughBootstrap** (assign the CenterEyeAnchor camera) and **RoomLoader**
   (assign the EffectMesh).
7. Create a material `Assets/LightOrbs/Materials/Relight.mat` with shader **Meta/MRUK/Scene/HighlightsAndShadows**
   and assign it to RoomLoader > Relight Material. This makes sure the shader is included in the build.
8. Phase 1 test light: add a **Point Light** about 1.5 m in front of where you'll stand, at chest height.
   Set color orange, range 3, intensity 2–3, **Shadow Type = Soft Shadows**.
   In the URP asset, make sure **Additional Lights = Per Pixel** and **Additional Lights > Cast Shadows** is on.
   - VERIFY: Meta's Passthrough Relighting sample may need a specific URP shadow/light setup. If the walls don't brighten,
     compare against the **PassthroughRelighting** scene in MRUK's samples (Package Manager > Meta MR Utility Kit > Samples).

Components used in later phases (already written, leave them disabled until those phases):
TrackedHand (one per hand), PalmPalette, OrbInteractor, AimAssist, LightDirector, VoidGesture, Feel, TvRemotePanel,
LampTargetStore, Home/GoveeBridge, Home/RokuBridge, Home/DeakoBridge.

## 5. Build settings

1. **File > Build Profiles** (Build Settings in older UIs): choose **Android**, then **Switch Platform**.
2. Add `Main.unity` to the scene list.
3. Set Texture Compression to **ASTC**. Leave Run Device empty for now.

## 6. Developer Mode, then sideload

1. On your phone, open the **Meta Horizon** app, then **Menu > Devices > (your Quest 3S) > Headset settings > Developer mode** and turn it **On**.
   The first time, it asks you to create or verify a developer organization at https://developers.meta.com/horizon/manage/ (free).
2. Connect the Quest to the PC with a USB-C data cable. In the headset, accept **Allow USB debugging** (tick "Always allow").
3. Install the app, choosing one of these:
   - **Unity:** File > Build Profiles > choose the Quest under Run Device > **Build And Run**.
   - **MQDH:** drag the built `.apk` onto the device in MQDH.
   - **adb:** `adb install -r LightOrbs.apk`. adb lives in `<Unity install>\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools`.
4. In the headset, open **Library > Unknown Sources > LightOrbs**.
5. The first launch asks for **spatial data** permission. Allow it. If you haven't scanned the room yet, the Quest runs Space Setup.
6. Read logs with `adb logcat -s Unity` or in MQDH > Logs. Look for `[LightOrbs]`.

## 7. Connection requirements checklist

| Device | What to set | How to check |
|---|---|---|
| **Quest 3S** | Same Wi-Fi as the devices. Developer Mode on. Spatial data permission allowed for LightOrbs. | Headset Wi-Fi settings show the same network name (SSID). |
| **Router** | **AP / client isolation OFF** on that SSID. Use the main network, not the guest network. If you have a mesh with separate 2.4 and 5 GHz names, multicast must be able to cross bands. | The smoke test reaches all the devices from the PC over Wi-Fi. |
| **ProtectIQ / CommandIQ** | Don't block local LAN traffic between devices. If something is blocked, check ProtectIQ's event list and allow it. | Smoke test passes. |
| **Reserved IPs** | In the router, reserve DHCP addresses for the Roku TV (192.0.2.126), each Govee light, the Deako bridge switch, and the Quest. | IPs stay the same after reboots. |
| **Hisense Roku TV** | Settings > System > Advanced system settings > **Control by mobile apps** > Network access = **Enabled** (Default or Permissive, not Disabled). Settings > System > Power > **Fast TV start = On**, so PowerOn works from standby. | `--roku 192.0.2.126` shows the model. `--roku-key Home` moves the TV to Home. |
| **Govee** | In the Govee Home app, open each light > Settings > **LAN Control = On**. The model must support the LAN API. If the toggle is missing, power-cycle the light and wait about 30 min. | `--govee-scan` lists each light with its IP. |
| **Deako** | Switches show **online** in the Deako app. At least one switch is on Wi-Fi and acts as the bridge (TCP port 23). Leave **at least 800 ms** between commands; the app already does this. | `--deako <ip>` lists your switches with UUIDs. |
| **Windows PC (testing only)** | Allow Python through the firewall on Private networks. | |

When the checks pass, write down the Govee IPs and Deako UUIDs. Later phases use them as `deviceId` on lamp targets.

## 8. Phase 1 acceptance check

Build, install, and launch, then confirm all of these:
- [ ] You see your real room in color passthrough, with no black void and no skybox.
- [ ] After a moment the log shows `[LightOrbs] Room loaded with N anchors`.
- [ ] The orange point light **brightens the nearby real wall and floor** in a soft falloff, and real furniture
      casts a **soft shadow** away from the light. The room mesh itself should be invisible apart from the light and shadow.
- [ ] The effect stays locked to the room as you walk around, with no swimming.
- [ ] Hands are tracked when you put the controllers down.

If the walls look flat or gray: check that the EffectMesh uses the HighlightsAndShadows material and that the project uses URP,
then compare with MRUK's PassthroughRelighting sample.
If passthrough is black: check that OVRManager has Passthrough Support = Required and Enable Passthrough on,
and that the camera background is (0,0,0,0).

## Things to check in Unity (VERIFY list)

1. The Application Entry Point is **Activity** (it has to match the manifest).
2. XR Plug-in Management uses OpenXR + Meta XR Feature Group, or whatever the Project Setup Tool recommends.
3. Palm direction: if the palm palette opens when your palm faces **down**, set TrackedHand > Palm Normal Sign = -1.
4. Turn on EffectMesh **Colliders** so thrown orbs hit walls.
5. Check Point Light **soft shadows** cost on the Quest 3S. If the frame rate drops, set LightDirector shadows to None.
6. Deako on-device discovery isn't built yet. For now, enter the bridge IP in DeakoBridge > Bridge Host.
7. Hand-tracking manifest entries are re-generated by OVRManifestPreprocessor. If the build log warns about manifest
   conflicts, use **Meta > Tools > Update AndroidManifest.xml** and keep our NETWORK block and `usesCleartextTraffic`.
